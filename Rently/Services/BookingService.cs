using System.Data;
using System.Text.Json;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public sealed record Actor(string Type, int? Id, string Name)
{
    public static readonly Actor System = new("System", null, "System");
    public static Actor User(int id, string name) => new("User", id, name);
    public static Actor Staff(int id, string name) => new("Admin", id, name);
}

public sealed class BookingRequest
{
    public int ListingId { get; set; }
    // The item page posts a date picker plus a time list (StartDate + StartTime); other callers post StartLocal directly.
    private DateTime _start, _end;
    public DateTime StartLocal { get => _start != default ? _start : StartDate is { } d && StartTime is { } t ? d.Date + t : default; set => _start = value; }
    public DateTime EndLocal { get => _end != default ? _end : EndDate is { } d && EndTime is { } t ? d.Date + t : default; set => _end = value; }
    public DateTime? StartDate { get; set; }
    public TimeSpan? StartTime { get; set; }
    public DateTime? EndDate { get; set; }
    public TimeSpan? EndTime { get; set; }
    public string? PromoCode { get; set; }
    public int[] ChargeIds { get; set; } = Array.Empty<int>();
    public string IdempotencyKey { get; set; } = "";
    public bool AcceptTerms { get; set; }
}

public interface IBookingService
{
    /// <summary>Price a request. <paramref name="market"/> is the visitor's market (country): its tax rate is applied; null = operating country.</summary>
    Task<(Quote? Quote, string? Error, Row? Listing)> QuoteAsync(BookingRequest req, int? userId, Market? market = null);
    /// <summary>Create the checkout hold. The booking is priced with the market's tax rate and charged in the market's currency.</summary>
    Task<int> CreateReservationAsync(int userId, BookingRequest req, Market? market = null);
    Task<bool> IsAvailableAsync(int listingId, DateTime startUtc, DateTime endUtc, int? ignoreBookingId = null, DbTx? tx = null);
    Task TransitionAsync(int bookingId, string to, Actor actor, string? reason, DbTx tx);
    Task OnBookingPaidAsync(int bookingId, int paymentId, DbTx tx);
    Task OwnerDecisionAsync(int bookingId, bool approve, string? reason, Actor actor, int? ownerUserId);
    Task MarkReadyAsync(int bookingId, Actor actor, int? ownerUserId);
    Task<Pricing.RefundSplit> PreviewCancellationAsync(int bookingId, bool byOwnerOrAdmin);
    Task CancelAsync(int bookingId, Actor actor, string reason, bool byOwnerOrAdmin, int? restrictToRenter = null, int? restrictToOwner = null);
    Task RescheduleAsync(int bookingId, DateTime newStartLocal, Actor actor, int? restrictToRenter = null);
    Task OwnerNoShowAsync(int bookingId, Actor actor, string? reason);
    Task ConfirmHandoverAsync(int bookingId, string stage, string party, Actor actor, string? condition, string? notes, string? accessories, string? idCheck);
    Task<int> RequestExtensionAsync(int bookingId, int renterId, DateTime newEndLocal, string? message);
    Task DecideExtensionAsync(int extensionId, bool approve, string? reason, Actor actor, int? ownerUserId);
    Task OnExtensionPaidAsync(int extensionId, int paymentId, DbTx tx);
    Task<int> ExpireReservationsAsync(CancellationToken ct);
    Task<int> ExpireOwnerApprovalsAsync(CancellationToken ct);
    Task<int> UpdateReturnStatusesAsync(CancellationToken ct);
}

public sealed class BookingService : IBookingService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly IFinanceService _finance;
    private readonly IServiceProvider _sp;
    private readonly Fmt _fmt;

    // A booking may be rescheduled once, free of charge, no later than this many hours before the current pickup time.
    private const int RescheduleMinHours = 24;

    public BookingService(IDb db, ISettingsService s, IAuditService audit, INotificationService notify, IFinanceService finance, IServiceProvider sp)
    { _db = db; _s = s; _audit = audit; _notify = notify; _finance = finance; _sp = sp; _fmt = sp.GetRequiredService<Fmt>(); }

    // VAT follows the visitor's market (country); without one, the operating country's rate mirrored into pricing.vatRate.
    private PriceRules Rules(Market? market) => new(_s.GetDec(SettingKeys.ServiceFee, 15), market?.VatRate ?? _s.GetDec(SettingKeys.VatRate, 5), _s.GetBool(SettingKeys.AllowDiscounts, true), _s.GetDec(SettingKeys.MaxDiscount, 40), _s.CurrentCommissionRate());

    private static Dictionary<string, string?> D(params (string K, string? V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);

    public async Task<bool> IsAvailableAsync(int listingId, DateTime startUtc, DateTime endUtc, int? ignoreBookingId = null, DbTx? tx = null)
    {
        var buffer = await _db.ScalarAsync<int>("SELECT BufferHours FROM dbo.Listings WHERE ListingId = @listingId", new { listingId }, tx);
        var n = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.AvailabilityBlocks
            WHERE ListingId = @listingId AND (BookingId IS NULL OR @ignore IS NULL OR BookingId <> @ignore)
              AND (BlockType <> N'Reservation' OR ExpiresUtc > SYSUTCDATETIME())
              AND StartUtc < DATEADD(HOUR, @buffer, @endUtc) AND DATEADD(HOUR, @buffer, EndUtc) > @startUtc",
            new { listingId, ignore = ignoreBookingId, buffer, startUtc, endUtc }, tx);
        return n == 0;
    }

    public async Task<(Quote? Quote, string? Error, Row? Listing)> QuoteAsync(BookingRequest req, int? userId, Market? market = null)
    {
        var l = await _db.QuerySingleAsync(@"SELECT l.*, c.Name AS CategoryName FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId
                                             WHERE l.ListingId = @id AND l.IsDeleted = 0", new { id = req.ListingId });
        if (l is null || l.Str("Status") != "Published") return (null, "This item is not available for booking.", l);
        if (userId is { } uid && l.IntOrNull("OwnerUserId") == uid) return (null, "You can't book your own listing.", l);

        DateTime startUtc, endUtc;
        try { startUtc = _fmt.ToUtc(req.StartLocal); endUtc = _fmt.ToUtc(req.EndLocal); }
        catch (ArgumentException) { return (null, "Choose valid dates.", l); }
        if (endUtc <= startUtc) return (null, "The return time must be after the pickup time.", l);
        var now = DateTime.UtcNow;
        var notice = Math.Max(l.Int("MinNoticeHours"), _s.GetInt(SettingKeys.BookingMinNoticeHours, 2));
        if (startUtc < now.AddHours(notice)) return (null, $"Pickup must be at least {notice} hours from now.", l);
        if (startUtc > now.AddDays(_s.GetInt(SettingKeys.BookingAdvanceDays, 180))) return (null, "That date is too far ahead to book.", l);
        var days = Pricing.Days(startUtc, endUtc);
        var maxDays = Math.Min(l.Int("MaxDays"), _s.GetInt(SettingKeys.BookingMaxDays, 90));
        if (days < l.Int("MinDays")) return (null, $"The minimum rental for this item is {l.Int("MinDays")} day(s).", l);
        if (days > maxDays) return (null, $"The maximum rental for this item is {maxDays} days.", l);
        var pickupLocal = req.StartLocal.TimeOfDay; var returnLocal = req.EndLocal.TimeOfDay;
        if (pickupLocal < l.Str("PickupFrom").ToTime() || pickupLocal > l.Str("PickupTo").ToTime()) return (null, $"Pickup is possible between {l.Str("PickupFrom")[..5]} and {l.Str("PickupTo")[..5]}.", l);
        if (returnLocal < l.Str("ReturnFrom").ToTime() || returnLocal > l.Str("ReturnTo").ToTime()) return (null, $"Return is possible between {l.Str("ReturnFrom")[..5]} and {l.Str("ReturnTo")[..5]}.", l);
        if (!await IsAvailableAsync(req.ListingId, startUtc, endUtc)) return (null, "Those dates are no longer available. Choose other dates.", l);

        var charges = new List<(string, decimal, bool)>();
        if (req.ChargeIds.Length > 0)
        {
            var args = new Dictionary<string, object?> { ["lid"] = req.ListingId };
            var rows = await _db.QueryAsync($"SELECT Name, Amount, Basis FROM dbo.ListingAdditionalCharges WHERE ListingId = @lid AND ChargeId IN ({Db.InList(req.ChargeIds.Distinct().Take(10), args, "c")})", args);
            charges.AddRange(rows.Select(r => (r.Str("Name"), r.Dec("Amount"), r.Str("Basis") == "Per day")));
        }
        Promo? promo = null;
        if (!string.IsNullOrWhiteSpace(req.PromoCode))
        {
            var code = req.PromoCode.Trim().ToUpperInvariant();
            var p = await _db.QuerySingleAsync(@"SELECT * FROM dbo.Promotions WHERE Code = @code AND Status = N'Active'
                                                 AND StartDate <= CAST(SYSUTCDATETIME() AS date) AND EndDate >= CAST(SYSUTCDATETIME() AS date)", new { code });
            if (p is null) return (null, "That promo code isn't valid.", l);
            var applies = p.Str("AppliesTo") switch
            {
                "Rently-owned items" => l.Str("OwnerType") == "R",
                "Category" => p.IntOrNull("CategoryId") == l.Int("CategoryId"),
                _ => true
            };
            if (!applies) return (null, "That promo code doesn't apply to this item.", l);
            promo = new Promo(code, p.Str("DiscountType") == "Percent", p.Dec("DiscountValue"), p.Has("MinAmount") ? p.Dec("MinAmount") : null, p.IntOrNull("MinDays"));
        }
        var input = new PriceInput(l.Dec("DailyPrice"), l.Has("WeeklyPrice") ? l.Dec("WeeklyPrice") : null, l.Has("MonthlyPrice") ? l.Dec("MonthlyPrice") : null,
            l.Has("Discount3Days") ? l.Dec("Discount3Days") : null, l.Has("Discount7Days") ? l.Dec("Discount7Days") : null, l.Has("Discount28Days") ? l.Dec("Discount28Days") : null,
            l.Dec("Deposit"), charges);
        var quote = Pricing.Calculate(startUtc, endUtc, input, Rules(market), promo, l.Str("OwnerType") == "M");
        // A valid, applicable promo that wasn't applied because the rental is below its minimum: tell the
        // customer instead of silently dropping it (otherwise the entered code just disappears with no reason).
        if (promo is not null)
        {
            if (promo.MinAmount is { } min && quote.Rental < min)
                quote = quote with { PromoNote = $"Code {promo.Code} applies once the rental reaches {_s.Get(SettingKeys.Currency)} {min:0.##}." };
            else if (promo.MinDays is { } md && days < md)
                quote = quote with { PromoNote = $"Code {promo.Code} applies to rentals of {md} day(s) or more." };
        }
        return (quote, null, l);
    }

    public async Task<int> CreateReservationAsync(int userId, BookingRequest req, Market? market = null)
    {
        if (string.IsNullOrWhiteSpace(req.IdempotencyKey) || req.IdempotencyKey.Length > 64) throw new BusinessException("Refresh the page and try again.");
        var existing = await _db.ScalarAsync<int?>("SELECT BookingId FROM dbo.Bookings WHERE RenterUserId = @userId AND IdempotencyKey = @k", new { userId, k = req.IdempotencyKey });
        if (existing is { } eid) return eid;
        if (!req.AcceptTerms) throw new BusinessException("Accept the rental terms to continue.");

        var u = await _db.QuerySingleAsync("SELECT Status, EmailVerified, MobileVerified, IdentityVerified FROM dbo.Users WHERE UserId = @userId", new { userId })
                ?? throw new BusinessException("Account not found.");
        if (u.Str("Status") != "Active") throw new BusinessException("Your account can't make bookings right now. Contact support.");
        if (_s.GetBool(SettingKeys.RequireEmailVerification, true) && !u.Bool("EmailVerified")) throw new BusinessException("Verify your email address before booking. We've sent you a link.");
        if (_s.GetBool(SettingKeys.RequireMobileVerification) && !u.Bool("MobileVerified")) throw new BusinessException("Verify your mobile number before booking.");
        if (_s.GetBool(SettingKeys.RequireIdForBooking, true) && !u.Bool("IdentityVerified")) throw new BusinessException($"Upload your {CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry)).IdDocument} or passport and wait for verification before booking.");

        var (q, error, l) = await QuoteAsync(req, userId, market);
        if (q is null || l is null) throw new BusinessException(error ?? "This item can't be booked.");
        var startUtc = _fmt.ToUtc(req.StartLocal); var endUtc = _fmt.ToUtc(req.EndLocal);
        // Charge terms frozen on the booking: the market's currency and today's rate (AED per unit), plus the tax country.
        var currencies = _sp.GetRequiredService<ICurrencyService>();
        var chargeCur = market is null ? currencies.Base : currencies.Find(market.CurrencyCode) ?? currencies.Base;
        if (!chargeCur.IsActive) chargeCur = currencies.Base;
        var chargeRate = chargeCur.IsBase ? 1m : chargeCur.RateToBase;
        var taxCountry = market?.Country ?? (_s.Get(SettingKeys.OperatingCountry) is { Length: > 0 } oc ? oc : null);
        var holdMinutes = _s.GetInt(SettingKeys.ReservationMinutes, 10);
        var memberOwned = l.Str("OwnerType") == "M";

        // Pickup details are snapshotted so later listing edits don't change an existing booking.
        Row? loc = memberOwned
            ? await _db.QuerySingleAsync("SELECT Address, PublicArea, Emirate, Instructions FROM dbo.MemberLocations WHERE MemberLocationId = @id", new { id = l.IntOrNull("MemberLocationId") })
            : await _db.QuerySingleAsync("SELECT Address, Emirate, Name AS PublicArea, PickupInstructions AS Instructions FROM dbo.RentlyLocations WHERE LocationId = @id", new { id = l.IntOrNull("RentlyLocationId") });
        var pickupText = loc is null ? l.Str("PublicArea") + ", " + l.Str("Emirate") : loc.Str("Address") + ", " + loc.Str("Emirate");
        var publicArea = (loc?.Str("PublicArea") is { Length: > 0 } pa ? pa : l.Str("PublicArea")) + ", " + l.Str("Emirate");
        var returnText = pickupText;
        if (!memberOwned && l.IntOrNull("ReturnRentlyLocationId") is { } rl)
        {
            var r = await _db.QuerySingleAsync("SELECT Address, Emirate FROM dbo.RentlyLocations WHERE LocationId = @rl", new { rl });
            if (r is not null) returnText = r.Str("Address") + ", " + r.Str("Emirate");
        }
        var lateHourly = l.Has("LateFeeHourly") ? l.Dec("LateFeeHourly") : _s.GetDec(SettingKeys.LateHourlyFee, 20);
        var lateCap = l.Has("LateFeeDailyMax") ? l.Dec("LateFeeDailyMax") : _s.GetDec(SettingKeys.LateDailyMax, 150);
        if (!_s.GetBool(SettingKeys.LateEnabled, true)) { lateHourly = 0; lateCap = 0; }

        return await _db.InTransactionAsync(async tx =>
        {
            // Serialise bookings per listing: only one checkout can check and claim dates at a time.
            var lockResult = await _db.ScalarAsync<int>("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; SELECT @r;",
                new { res = "listing:" + req.ListingId }, tx);
            if (lockResult < 0) throw new BusinessException("The item is busy. Try again in a moment.");
            await _db.ExecuteAsync("DELETE FROM dbo.AvailabilityBlocks WHERE ListingId = @id AND BlockType = N'Reservation' AND ExpiresUtc <= SYSUTCDATETIME()", new { id = req.ListingId }, tx);
            if (!await IsAvailableAsync(req.ListingId, startUtc, endUtc, null, tx)) throw new BusinessException("Someone has just booked those dates. Choose other dates.");

            var bookingId = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Bookings
                (ListingId, RenterUserId, OwnerType, OwnerUserId, RentlyLocationId, StartUtc, EndUtc, Days, PriceBasis, RentalAmount, DiscountAmount, AdditionalFees, ServiceFee, VatRate, VatAmount,
                 TotalAmount, DepositAmount, CommissionRate, CommissionBase, CommissionAmount, MemberEarningAmount, Currency, PromotionCode, Status, PaymentStatus, IdempotencyKey, ReservationExpiresUtc,
                 PickupLocationText, PickupPublicArea, PickupInstructions, ReturnLocationText, ReturnInstructions, GraceMinutes, LateFeeHourly, LateFeeDailyMax, CancellationPolicy, TermsAcceptedUtc,
                 ChargeCurrency, ChargeFxRate, TaxCountry)
                OUTPUT INSERTED.BookingId VALUES
                (@ListingId, @userId, @otype, @owner, @rloc, @startUtc, @endUtc, @Days, @Basis, @Rental, @Discount, @Fees, @ServiceFee, @VatRate, @Vat,
                 @Total, @Deposit, @CommissionRate, @CommissionBase, @Commission, @OwnerEarning, @cur, @promo, N'Pending Payment', N'Pending', @key, DATEADD(MINUTE, @hold, SYSUTCDATETIME()),
                 @pickup, @publicArea, @pinstr, @ret, @rinstr, @grace, @lateHourly, @lateCap, @policy, SYSUTCDATETIME(),
                 @chargeCur, @chargeRate, @taxCountry)",
                new
                {
                    req.ListingId, userId, otype = l.Str("OwnerType"), owner = l.IntOrNull("OwnerUserId"), rloc = l.IntOrNull("RentlyLocationId"), startUtc, endUtc,
                    q.Days, q.Basis, q.Rental, q.Discount, q.Fees, q.ServiceFee, q.VatRate, q.Vat, q.Total, q.Deposit, q.CommissionRate, q.CommissionBase, q.Commission, q.OwnerEarning,
                    cur = _s.Get(SettingKeys.Currency), promo = string.IsNullOrWhiteSpace(req.PromoCode) ? null : req.PromoCode.Trim().ToUpperInvariant(), key = req.IdempotencyKey, hold = holdMinutes,
                    chargeCur = chargeCur.Code, chargeRate, taxCountry,
                    pickup = pickupText, publicArea, pinstr = l.StrOrNull("PickupInstructions") ?? loc?.StrOrNull("Instructions"), ret = returnText, rinstr = l.StrOrNull("ReturnInstructions"),
                    grace = l.Int("GraceMinutes") > 0 ? l.Int("GraceMinutes") : _s.GetInt(SettingKeys.LateGraceMinutes, 60), lateHourly, lateCap, policy = l.Str("CancellationPolicy")
                }, tx);
            await _db.ExecuteAsync(@"INSERT INTO dbo.AvailabilityBlocks (ListingId, StartUtc, EndUtc, BlockType, BookingId, ExpiresUtc, Reason)
                                     VALUES (@lid, @startUtc, @endUtc, N'Reservation', @bookingId, DATEADD(MINUTE, @hold, SYSUTCDATETIME()), N'Checkout hold')",
                new { lid = req.ListingId, startUtc, endUtc, bookingId, hold = holdMinutes }, tx);
            await History(bookingId, null, BookingStatus.PendingPayment, Actor.User(userId, "Renter"), "Checkout started", tx);
            var terms = JsonSerializer.Serialize(new
            {
                rentalTerms = l.StrOrNull("RentalTerms"), damageTerms = l.StrOrNull("DamageTerms"), lateTerms = l.StrOrNull("LateTerms"), cancellationPolicy = l.Str("CancellationPolicy"),
                cancelFreeHours = _s.GetInt(SettingKeys.CancelFreeHours, 48), cancelPartialPercent = _s.GetDec(SettingKeys.CancelPartialPercent, 50), refundServiceFee = _s.GetBool(SettingKeys.CancelRefundServiceFee, true),
                graceMinutes = l.Int("GraceMinutes"), lateHourly, lateCap, deposit = q.Deposit, depositClaimHours = _s.GetInt(SettingKeys.DepositClaimWindowHours, 48)
            });
            await _db.ExecuteAsync("INSERT INTO dbo.BookingTermsSnapshots (BookingId, TermsJson, PriceJson) VALUES (@bookingId, @terms, @price)",
                new { bookingId, terms, price = JsonSerializer.Serialize(q) }, tx);
            if (q.Discount > 0 && !string.IsNullOrWhiteSpace(req.PromoCode))
                await _db.ExecuteAsync("UPDATE dbo.Promotions SET Uses = Uses + 1 WHERE Code = @c", new { c = req.PromoCode.Trim().ToUpperInvariant() }, tx);
            return bookingId;
        }, IsolationLevel.ReadCommitted);
    }

    private Task History(int bookingId, string? from, string to, Actor a, string? reason, DbTx tx) =>
        _db.ExecuteAsync(@"INSERT INTO dbo.BookingStatusHistory (BookingId, FromStatus, ToStatus, ActorType, ActorId, ActorName, Reason) VALUES (@bookingId, @from, @to, @t, @id, @name, @reason)",
            new { bookingId, from, to, t = a.Type, id = a.Id, name = a.Name, reason }, tx);

    public async Task TransitionAsync(int bookingId, string to, Actor actor, string? reason, DbTx tx)
    {
        var b = await _db.QuerySingleAsync("SELECT Status FROM dbo.Bookings WITH (UPDLOCK, ROWLOCK) WHERE BookingId = @bookingId", new { bookingId }, tx)
                ?? throw new BusinessException("Booking not found.");
        var from = b.Str("Status");
        if (from == to) return;
        if (!BookingStatus.CanMove(from, to)) throw new BusinessException($"A booking can't move from {from} to {to}.");
        var stamp = to switch
        {
            BookingStatus.Confirmed => ", ConfirmedUtc = COALESCE(ConfirmedUtc, SYSUTCDATETIME())",
            BookingStatus.ReadyForPickup => ", ReadyUtc = SYSUTCDATETIME()",
            BookingStatus.Collected or BookingStatus.ActiveRental => ", CollectedUtc = COALESCE(CollectedUtc, SYSUTCDATETIME())",
            BookingStatus.Returned => ", ReturnedUtc = COALESCE(ReturnedUtc, SYSUTCDATETIME())",
            BookingStatus.Completed => ", CompletedUtc = SYSUTCDATETIME()",
            BookingStatus.Cancelled or BookingStatus.Rejected or BookingStatus.Expired => ", CancelledUtc = SYSUTCDATETIME(), CancelReason = @reason",
            _ => ""
        };
        await _db.ExecuteAsync($"UPDATE dbo.Bookings SET Status = @to, UpdatedUtc = SYSUTCDATETIME(){stamp} WHERE BookingId = @bookingId", new { bookingId, to, reason }, tx);
        await History(bookingId, from, to, actor, reason, tx);
        if (to is BookingStatus.Cancelled or BookingStatus.Rejected or BookingStatus.Expired)
        {
            await _db.ExecuteAsync("DELETE FROM dbo.AvailabilityBlocks WHERE BookingId = @bookingId", new { bookingId }, tx);
            // Open extension requests die with the booking, so the owner can't approve (and the renter can't pay for) them later.
            await _db.ExecuteAsync(@"UPDATE dbo.BookingExtensions SET Status = N'Cancelled', DecisionReason = @why, DecidedUtc = SYSUTCDATETIME(), DecidedByType = N'System'
                                     WHERE BookingId = @bookingId AND Status IN (N'Pending', N'Approved')", new { bookingId, why = "Booking " + to.ToLowerInvariant() }, tx);
        }
    }

    public async Task OnBookingPaidAsync(int bookingId, int paymentId, DbTx tx)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.InstantBooking, l.Name AS ListingName FROM dbo.Bookings b WITH (UPDLOCK) JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId", new { bookingId }, tx)
                ?? throw new InvalidOperationException("Booking not found for payment.");
        var currentStatus = b.Str("Status");
        if (currentStatus != BookingStatus.PendingPayment)
        {
            // PaymentService.MarkPaidAsync calls this only once per payment (the first time it becomes Successful), so reaching here means
            // money arrived for a booking that is no longer waiting for it: cancelled by the renter while the gateway page was open, expired
            // before a delayed payment landed, or a second payment for an already-paid booking. Never keep that money: refund it in full.
            var bookingNeverPaid = (currentStatus is BookingStatus.Cancelled or BookingStatus.Expired or BookingStatus.Rejected) && b.Str("PaymentStatus") == "Pending";
            if (bookingNeverPaid)
                await _db.ExecuteAsync("UPDATE dbo.Bookings SET PaymentStatus = N'Paid' WHERE BookingId = @bookingId", new { bookingId }, tx);
            await _finance.QueuePaymentRefundAsync(paymentId, $"Payment received after the booking was {currentStatus.ToLowerInvariant()}", tx, updateBookingStatus: bookingNeverPaid);
            await _audit.LogAsync("Refunded unexpected payment", "Payments", b.Str("BookingRef"), currentStatus, "Payment received while booking was " + currentStatus + "; full refund queued", tx: tx);
            if (bookingNeverPaid)
                await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.expired_refunded", "Customer", D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName"))), $"/customer/bookings/{bookingId}", tx);
            return;
        }

        await _db.ScalarAsync<int>("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; SELECT @r;",
            new { res = "listing:" + b.Int("ListingId") }, tx);
        var ours = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.AvailabilityBlocks WHERE BookingId = @bookingId", new { bookingId }, tx);
        var free = ours > 0 || await IsAvailableAsync(b.Int("ListingId"), b.Date("StartUtc"), b.Date("EndUtc"), bookingId, tx);
        if (!free)
        {
            // The hold expired and someone else booked the dates before payment arrived. Never double-book: cancel and refund in full.
            await _db.ExecuteAsync("UPDATE dbo.Bookings SET PaymentStatus = N'Paid' WHERE BookingId = @bookingId", new { bookingId }, tx);
            await TransitionAsync(bookingId, BookingStatus.Expired, Actor.System, "Payment arrived after the checkout hold expired and the dates were taken.", tx);
            await _finance.QueueFullRefundAsync(bookingId, paymentId, "Dates no longer available when payment completed", Actor.System, tx);
            await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.expired_refunded", "Customer", D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName"))), $"/customer/bookings/{bookingId}", tx);
            return;
        }
        if (ours > 0)
            await _db.ExecuteAsync("UPDATE dbo.AvailabilityBlocks SET BlockType = N'Booking', ExpiresUtc = NULL, Reason = NULL WHERE BookingId = @bookingId", new { bookingId }, tx);
        else
            await _db.ExecuteAsync("INSERT INTO dbo.AvailabilityBlocks (ListingId, StartUtc, EndUtc, BlockType, BookingId) VALUES (@lid, @s, @e, N'Booking', @bookingId)",
                new { lid = b.Int("ListingId"), s = b.Date("StartUtc"), e = b.Date("EndUtc"), bookingId }, tx);

        var memberOwned = b.Str("OwnerType") == "M";
        var needsApproval = memberOwned && (!_s.GetBool(SettingKeys.BookingAllowInstant, true) || !b.Bool("InstantBooking"));
        await _db.ExecuteAsync("UPDATE dbo.Bookings SET PaymentStatus = N'Paid', ReservationExpiresUtc = NULL, OwnerResponseDueUtc = @due WHERE BookingId = @bookingId",
            new { bookingId, due = needsApproval ? DateTime.UtcNow.AddHours(_s.GetInt(SettingKeys.OwnerResponseHours, 12)) : (DateTime?)null }, tx);
        await TransitionAsync(bookingId, needsApproval ? BookingStatus.PendingOwnerApproval : BookingStatus.Confirmed, Actor.System, "Payment confirmed by gateway", tx);
        await _finance.RecordBookingPaidAsync(bookingId, paymentId, tx);
        await _db.ExecuteAsync("UPDATE dbo.Listings SET BookingCount = BookingCount + 1 WHERE ListingId = @lid", new { lid = b.Int("ListingId") }, tx);

        var data = D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("pickup", _fmt.DateTime(b.Date("StartUtc"))), ("return", _fmt.DateTime(b.Date("EndUtc"))), ("total", _fmt.Money(b.Dec("TotalAmount") + b.Dec("DepositAmount"))));
        await _notify.NotifyUserAsync(b.Int("RenterUserId"), needsApproval ? "booking.requested" : "booking.confirmed", "Customer", data, $"/customer/bookings/{bookingId}", tx);
        if (memberOwned && b.IntOrNull("OwnerUserId") is { } owner)
            await _notify.NotifyUserAsync(owner, needsApproval ? "booking.request_received" : "booking.new_for_owner", "Member", data, $"/member/bookings/{bookingId}", tx);
        if (!memberOwned) await _notify.NotifyAdminsAsync("booking.new_rently", data, $"/admin/bookings/{bookingId}", tx);
    }

    private async Task<Row> LoadForOwner(int bookingId, int? ownerUserId, DbTx? tx = null)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId", new { bookingId }, tx)
                ?? throw new BusinessException("Booking not found.");
        if (ownerUserId is { } o && b.IntOrNull("OwnerUserId") != o) throw new BusinessException("Booking not found.");
        return b;
    }

    public async Task OwnerDecisionAsync(int bookingId, bool approve, string? reason, Actor actor, int? ownerUserId)
    {
        var b = await LoadForOwner(bookingId, ownerUserId);
        if (b.Str("Status") != BookingStatus.PendingOwnerApproval) throw new BusinessException("This request has already been answered.");
        if (!approve && (reason?.Trim().Length ?? 0) < 5) throw new BusinessException("Give the renter a short reason.");
        await _db.InTransactionAsync(async tx =>
        {
            if (approve)
            {
                await TransitionAsync(bookingId, BookingStatus.Confirmed, actor, "Owner approved", tx);
                await _db.ExecuteAsync("UPDATE dbo.Bookings SET OwnerResponseDueUtc = NULL WHERE BookingId = @bookingId", new { bookingId }, tx);
            }
            else
            {
                await TransitionAsync(bookingId, BookingStatus.Rejected, actor, reason, tx);
                await _finance.CancelFinancialsAsync(bookingId, tx);
                await _finance.QueueFullRefundAsync(bookingId, null, "Owner declined the request: " + reason, actor, tx);
            }
            await _audit.LogAsync(approve ? "Approved booking request" : "Declined booking request", "Bookings", b.Str("BookingRef"), BookingStatus.PendingOwnerApproval, approve ? BookingStatus.Confirmed : BookingStatus.Rejected, tx: tx);
            await _notify.NotifyUserAsync(b.Int("RenterUserId"), approve ? "booking.confirmed" : "booking.rejected", "Customer",
                D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("reason", reason), ("pickup", _fmt.DateTime(b.Date("StartUtc")))), $"/customer/bookings/{bookingId}", tx);
        });
    }

    public async Task MarkReadyAsync(int bookingId, Actor actor, int? ownerUserId)
    {
        var b = await LoadForOwner(bookingId, ownerUserId);
        await _db.InTransactionAsync(async tx =>
        {
            await TransitionAsync(bookingId, BookingStatus.ReadyForPickup, actor, null, tx);
            await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.ready", "Customer", D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("pickup", _fmt.DateTime(b.Date("StartUtc")))), $"/customer/bookings/{bookingId}", tx);
        });
    }

    public async Task<Pricing.RefundSplit> PreviewCancellationAsync(int bookingId, bool byOwnerOrAdmin)
    {
        var b = await _db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }) ?? throw new BusinessException("Booking not found.");
        return await SplitAsync(b, byOwnerOrAdmin);
    }

    private async Task<Pricing.RefundSplit> SplitAsync(Row b, bool byOwnerOrAdmin)
    {
        if (b.Str("PaymentStatus") != "Paid") return new Pricing.RefundSplit(0, 0, 0, 0, "No payment was taken");
        var terms = JsonDocument.Parse(await _db.ScalarAsync<string>("SELECT TermsJson FROM dbo.BookingTermsSnapshots WHERE BookingId = @id", new { id = b.Int("BookingId") }) ?? "{}").RootElement;
        int free = terms.TryGetProperty("cancelFreeHours", out var f) ? f.GetInt32() : _s.GetInt(SettingKeys.CancelFreeHours, 48);
        decimal partial = terms.TryGetProperty("cancelPartialPercent", out var p) ? p.GetDecimal() : _s.GetDec(SettingKeys.CancelPartialPercent, 50);
        bool refundFee = terms.TryGetProperty("refundServiceFee", out var r) ? r.GetBoolean() : _s.GetBool(SettingKeys.CancelRefundServiceFee, true);
        var hours = (b.Date("StartUtc") - DateTime.UtcNow).TotalHours;
        return Pricing.CancellationRefund(b.Dec("RentalAmount") - b.Dec("DiscountAmount"), b.Dec("AdditionalFees"), b.Dec("ServiceFee"), b.Dec("VatRate"), hours, free, partial, refundFee, byOwnerOrAdmin);
    }

    public async Task CancelAsync(int bookingId, Actor actor, string reason, bool byOwnerOrAdmin, int? restrictToRenter = null, int? restrictToOwner = null)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3) throw new BusinessException("Choose a reason for cancelling.");
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId", new { bookingId })
                ?? throw new BusinessException("Booking not found.");
        if (restrictToRenter is { } rr && b.Int("RenterUserId") != rr) throw new BusinessException("Booking not found.");
        if (restrictToOwner is { } ro && b.IntOrNull("OwnerUserId") != ro) throw new BusinessException("Booking not found.");
        var status = b.Str("Status");
        if (status == BookingStatus.PendingPayment)
        {
            await _db.InTransactionAsync(tx => TransitionAsync(bookingId, BookingStatus.Cancelled, actor, reason, tx));
            return;
        }
        if (!BookingStatus.IsCancellable(status)) throw new BusinessException("This booking can no longer be cancelled online. Contact support.");
        if (restrictToOwner is not null && (b.Date("StartUtc") - DateTime.UtcNow).TotalHours < _s.GetInt(SettingKeys.CancelMemberCutoffHours, 24))
            throw new BusinessException("It's too close to pickup to cancel. Contact Rently support.");
        var split = await SplitAsync(b, byOwnerOrAdmin);
        await _db.InTransactionAsync(async tx =>
        {
            await TransitionAsync(bookingId, BookingStatus.Cancelled, actor, reason, tx);
            await _finance.CancelFinancialsAsync(bookingId, tx, split.Rent);
            await _finance.QueueCancellationRefundAsync(bookingId, split, reason, actor, tx);
            await _audit.LogAsync("Cancelled booking", "Bookings", b.Str("BookingRef"), status, $"Cancelled – refund {_fmt.Money(split.Total)} + deposit {_fmt.Money(b.Dec("DepositAmount"))}", tx: tx);
            var data = D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("refund", _fmt.Money(split.Total + b.Dec("DepositAmount"))), ("reason", reason));
            await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.cancelled", "Customer", data, $"/customer/bookings/{bookingId}", tx);
            if (b.IntOrNull("OwnerUserId") is { } owner) await _notify.NotifyUserAsync(owner, "booking.cancelled_owner", "Member", data, $"/member/bookings/{bookingId}", tx);
        });
    }

    /// <summary>Free one-time move of a confirmed, not-yet-collected booking to a new pickup date, at least 24h before the current pickup.
    /// Duration is kept; the new window must be free. The owner is notified.</summary>
    public async Task RescheduleAsync(int bookingId, DateTime newStartLocal, Actor actor, int? restrictToRenter = null)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId", new { bookingId })
                ?? throw new BusinessException("Booking not found.");
        if (restrictToRenter is { } rr && b.Int("RenterUserId") != rr) throw new BusinessException("Booking not found.");
        var status = b.Str("Status");
        if (status is not (BookingStatus.Confirmed or BookingStatus.ReadyForPickup))
            throw new BusinessException("Only a confirmed booking that hasn't been collected can be rescheduled.");
        if (b.Int("RescheduleCount") >= 1)
            throw new BusinessException("This booking has already been rescheduled once. Contact Rently support for any further change.");
        var oldStart = b.Date("StartUtc");
        var oldEnd = b.Date("EndUtc");
        if ((oldStart - DateTime.UtcNow).TotalHours < RescheduleMinHours)
            throw new BusinessException($"A booking can be rescheduled free up to {RescheduleMinHours} hours before pickup. It's now too close – cancel or contact support instead.");
        var newStart = _fmt.ToUtc(newStartLocal);
        if (newStart <= DateTime.UtcNow.AddHours(RescheduleMinHours))
            throw new BusinessException($"Choose a new pickup at least {RescheduleMinHours} hours from now.");
        var newEnd = newStart + (oldEnd - oldStart);
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ScalarAsync<int>("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; SELECT @r;", new { res = "listing:" + b.Int("ListingId") }, tx);
            if (!await IsAvailableAsync(b.Int("ListingId"), newStart, newEnd, bookingId, tx))
                throw new BusinessException("The item isn't free for those dates. Please pick another time.");
            await _db.ExecuteAsync(@"UPDATE dbo.Bookings SET StartUtc = @newStart, EndUtc = @newEnd, RescheduleCount = RescheduleCount + 1, RescheduledUtc = SYSUTCDATETIME(), UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId",
                new { bookingId, newStart, newEnd }, tx);
            await _db.ExecuteAsync("UPDATE dbo.AvailabilityBlocks SET StartUtc = @newStart, EndUtc = @newEnd WHERE BookingId = @bookingId AND BlockType = N'Booking'", new { bookingId, newStart, newEnd }, tx);
            await History(bookingId, status, status, actor, $"Rescheduled pickup to {_fmt.DateTime(newStart)}", tx);
            await _audit.LogAsync("Rescheduled booking", "Bookings", b.Str("BookingRef"), _fmt.DateTime(oldStart), _fmt.DateTime(newStart), tx: tx);
            var data = D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("pickup", _fmt.DateTime(newStart)), ("return", _fmt.DateTime(newEnd)));
            await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.rescheduled", "Customer", data, $"/customer/bookings/{bookingId}", tx);
            if (b.IntOrNull("OwnerUserId") is { } owner) await _notify.NotifyUserAsync(owner, "booking.rescheduled_owner", "Member", data, $"/member/bookings/{bookingId}", tx);
        });
    }

    /// <summary>Owner failed to hand the item over at pickup: the rental is cancelled and the renter is refunded in full, deposit included,
    /// with no penalty. Recorded by Rently staff once the pickup time has passed.</summary>
    public async Task OwnerNoShowAsync(int bookingId, Actor actor, string? reason)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId", new { bookingId })
                ?? throw new BusinessException("Booking not found.");
        var status = b.Str("Status");
        if (status is not (BookingStatus.Confirmed or BookingStatus.ReadyForPickup))
            throw new BusinessException("An owner no-show can only be recorded for a confirmed booking that hasn't been collected.");
        if (DateTime.UtcNow < b.Date("StartUtc"))
            throw new BusinessException("Wait until the pickup time has passed before recording a no-show.");
        var why = "Owner no-show. " + (Cut(reason, 500) ?? "Rental forfeited; full refund including deposit.");
        await _db.InTransactionAsync(async tx =>
        {
            await TransitionAsync(bookingId, BookingStatus.Cancelled, actor, why, tx);
            await _finance.CancelFinancialsAsync(bookingId, tx);
            await _finance.QueueFullRefundAsync(bookingId, null, why, actor, tx);
            await _audit.LogAsync("Recorded owner no-show", "Bookings", b.Str("BookingRef"), status, "Rental forfeited; full refund including deposit", tx: tx);
            var data = D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("refund", _fmt.Money(b.Dec("TotalAmount") + b.Dec("DepositAmount"))), ("reason", Cut(reason, 500)));
            await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.owner_noshow", "Customer", data, $"/customer/bookings/{bookingId}", tx);
            if (b.IntOrNull("OwnerUserId") is { } owner) await _notify.NotifyUserAsync(owner, "booking.noshow_owner", "Member", data, $"/member/bookings/{bookingId}", tx);
        });
    }

    public async Task ConfirmHandoverAsync(int bookingId, string stage, string party, Actor actor, string? condition, string? notes, string? accessories, string? idCheck)
    {
        if (stage is not ("Pickup" or "Return") || party is not ("Renter" or "Owner" or "Staff")) throw new BusinessException("Invalid handover.");
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId", new { bookingId })
                ?? throw new BusinessException("Booking not found.");
        var status = b.Str("Status");
        if (stage == "Pickup" && status is not (BookingStatus.Confirmed or BookingStatus.ReadyForPickup)) throw new BusinessException("Pickup can only be confirmed for a confirmed booking.");
        if (stage == "Pickup" && DateTime.UtcNow < b.Date("StartUtc").AddHours(-12)) throw new BusinessException("Pickup can be confirmed from 12 hours before the pickup time.");
        if (stage == "Return" && !BookingStatus.IsInProgress(status)) throw new BusinessException("Return can only be confirmed for an active rental.");
        var ownerSide = b.Str("OwnerType") == "M" ? "Owner" : "Staff";

        await _db.InTransactionAsync(async tx =>
        {
            try
            {
                await _db.ExecuteAsync(@"INSERT INTO dbo.BookingHandoverRecords (BookingId, Stage, Party, ActorId, ActorName, Condition, IdCheck, Accessories, Notes)
                                         VALUES (@bookingId, @stage, @party, @id, @name, @condition, @idCheck, @accessories, @notes)",
                    new { bookingId, stage, party, id = actor.Id, name = actor.Name, condition = Cut(condition, 60), idCheck = Cut(idCheck, 60), accessories = Cut(accessories, 600), notes = Cut(notes, 1000) }, tx);
            }
            catch (Exception ex) when (SqlErrors.IsDuplicate(ex)) { throw new BusinessException("You've already confirmed this step."); }

            var parties = (await _db.QueryAsync("SELECT Party FROM dbo.BookingHandoverRecords WHERE BookingId = @bookingId AND Stage = @stage", new { bookingId, stage }, tx)).Select(r => r.Str("Party")).ToHashSet();
            if (stage == "Pickup" && parties.Contains("Renter") && parties.Contains(ownerSide))
            {
                await TransitionAsync(bookingId, BookingStatus.ActiveRental, actor, "Pickup confirmed by both sides", tx);
                if (!string.IsNullOrEmpty(condition))
                    await _db.ExecuteAsync("INSERT INTO dbo.BookingConditionReports (BookingId, Stage, Condition, Notes, ByType, ById) VALUES (@bookingId, N'Pickup', @condition, @notes, @t, @id)",
                        new { bookingId, condition = Cut(condition, 60), notes = Cut(notes, 2000), t = actor.Type, id = actor.Id }, tx);
            }
            if (stage == "Return" && party == ownerSide)
            {
                // The owner (or Rently staff) receiving the item is what ends the rental; the renter's confirmation is recorded as evidence.
                var now = DateTime.UtcNow;
                var fee = Pricing.LateFee(b.Date("EndUtc"), now, b.Int("GraceMinutes"), b.Dec("LateFeeHourly"), b.Dec("LateFeeDailyMax"));
                await _db.ExecuteAsync("UPDATE dbo.Bookings SET LateFeeAmount = @fee WHERE BookingId = @bookingId", new { bookingId, fee }, tx);
                await TransitionAsync(bookingId, BookingStatus.Returned, actor, fee > 0 ? $"Returned late; late fee {_fmt.Money(fee)}" : "Returned", tx);
                await _db.ExecuteAsync("UPDATE dbo.AvailabilityBlocks SET EndUtc = CASE WHEN @now > StartUtc THEN @now ELSE EndUtc END WHERE BookingId = @bookingId AND BlockType = N'Booking'", new { bookingId, now }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.BookingConditionReports (BookingId, Stage, Condition, Notes, ByType, ById) VALUES (@bookingId, N'Return', @condition, @notes, @t, @id)",
                    new { bookingId, condition = Cut(condition, 60) ?? "Not recorded", notes = Cut(notes, 2000), t = actor.Type, id = actor.Id }, tx);
                if (b.Str("OwnerType") == "R")
                    await _db.ExecuteAsync("INSERT INTO dbo.InventoryConditionHistory (ListingId, Condition, Note, BookingId, ByStaffId) VALUES (@lid, @c, @n, @bookingId, @sid)",
                        new { lid = b.Int("ListingId"), c = Cut(condition, 40) ?? "Returned", n = Cut(notes, 600), bookingId, sid = actor.Type == "Admin" ? actor.Id : null }, tx);
                await _finance.OnReturnedAsync(bookingId, fee, tx);
                await _notify.NotifyUserAsync(b.Int("RenterUserId"), "booking.returned", "Customer",
                    D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("late_fee", fee > 0 ? _fmt.Money(fee) : null)), $"/customer/bookings/{bookingId}", tx);
            }
            await _audit.LogAsync($"{stage} confirmed by {party.ToLowerInvariant()}", "Bookings", b.Str("BookingRef"), status, condition, tx: tx);
        });
    }

    public async Task<int> RequestExtensionAsync(int bookingId, int renterId, DateTime newEndLocal, string? message)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.DailyPrice, l.MaxDays, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
                                             WHERE b.BookingId = @bookingId AND b.RenterUserId = @renterId", new { bookingId, renterId }) ?? throw new BusinessException("Booking not found.");
        if (b.Str("Status") is not (BookingStatus.Confirmed or BookingStatus.ReadyForPickup or BookingStatus.ActiveRental or BookingStatus.ReturnDue))
            throw new BusinessException("Extensions can be requested for confirmed or active rentals only.");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.BookingExtensions WHERE BookingId = @bookingId AND Status IN (N'Pending', N'Approved')", new { bookingId }) > 0)
            throw new BusinessException("There is already an open extension request for this booking.");
        var newEnd = _fmt.ToUtc(newEndLocal);
        var oldEnd = b.Date("EndUtc");
        if (newEnd <= oldEnd) throw new BusinessException("Choose a return time after the current one.");
        var extraDays = Pricing.Days(oldEnd, newEnd);
        if (Pricing.Days(b.Date("StartUtc"), newEnd) > Math.Min(b.Int("MaxDays"), _s.GetInt(SettingKeys.BookingMaxDays, 90))) throw new BusinessException("That would exceed the maximum rental length.");
        if (!await IsAvailableAsync(b.Int("ListingId"), oldEnd, newEnd, bookingId)) throw new BusinessException("The item is booked by someone else for part of that time.");
        var extra = Pricing.R(extraDays * b.Dec("DailyPrice"));
        var vat = Pricing.R(extra * b.Dec("VatRate") / 100m);
        var commission = b.Str("OwnerType") == "M" ? Pricing.R(extra * b.Dec("CommissionRate") / 100m) : 0m;
        var autoApprove = b.Str("OwnerType") == "R";
        return await _db.InTransactionAsync(async tx =>
        {
            var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.BookingExtensions (BookingId, OldEndUtc, RequestedEndUtc, ExtraDays, ExtraAmount, VatAmount, CommissionAmount, Status, Message, DecidedUtc, DecidedByType)
                                                 OUTPUT INSERTED.ExtensionId VALUES (@bookingId, @oldEnd, @newEnd, @extraDays, @extra, @vat, @commission, @st, @msg, @dec, @decType)",
                new { bookingId, oldEnd, newEnd, extraDays, extra, vat, commission, st = autoApprove ? "Approved" : "Pending", msg = Cut(message, 600), dec = autoApprove ? DateTime.UtcNow : (DateTime?)null, decType = autoApprove ? "System" : null }, tx);
            if (b.Str("Status") is BookingStatus.ActiveRental or BookingStatus.ReturnDue) await TransitionAsync(bookingId, BookingStatus.ExtensionRequested, Actor.User(renterId, "Renter"), $"Requested until {_fmt.DateTime(newEnd)}", tx);
            if (b.IntOrNull("OwnerUserId") is { } owner)
                await _notify.NotifyUserAsync(owner, "extension.requested", "Member", D(("booking_ref", b.Str("BookingRef")), ("item", b.Str("ListingName")), ("new_return", _fmt.DateTime(newEnd))), $"/member/bookings/{bookingId}", tx);
            return id;
        });
    }

    public async Task DecideExtensionAsync(int extensionId, bool approve, string? reason, Actor actor, int? ownerUserId)
    {
        var e = await _db.QuerySingleAsync(@"SELECT e.*, b.OwnerUserId, b.RenterUserId, b.BookingRef, b.Status AS BookingStatus FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId
                                             WHERE e.ExtensionId = @extensionId", new { extensionId }) ?? throw new BusinessException("Extension not found.");
        if (ownerUserId is { } o && e.IntOrNull("OwnerUserId") != o) throw new BusinessException("Extension not found.");
        if (e.Str("Status") != "Pending") throw new BusinessException("This request has already been answered.");
        if (approve && e.Str("BookingStatus") is BookingStatus.Cancelled or BookingStatus.Rejected or BookingStatus.Expired or BookingStatus.Completed)
            throw new BusinessException("This booking has ended, so the extension can't be approved.");
        if (!approve && (reason?.Trim().Length ?? 0) < 5) throw new BusinessException("Give the renter a short reason.");
        if (approve && !await IsAvailableAsync(await _db.ScalarAsync<int>("SELECT ListingId FROM dbo.Bookings WHERE BookingId = @b", new { b = e.Int("BookingId") }), e.Date("OldEndUtc"), e.Date("RequestedEndUtc"), e.Int("BookingId")))
            throw new BusinessException("Those dates have since been booked. Decline the request.");
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.BookingExtensions SET Status = @st, DecisionReason = @reason, DecidedUtc = SYSUTCDATETIME(), DecidedByType = @t, DecidedById = @id WHERE ExtensionId = @extensionId",
                new { extensionId, st = approve ? "Approved" : "Rejected", reason = Cut(reason, 600), t = actor.Type, id = actor.Id }, tx);
            if (!approve && e.Str("BookingStatus") == BookingStatus.ExtensionRequested)
                await TransitionAsync(e.Int("BookingId"), DateTime.UtcNow > e.Date("OldEndUtc") ? BookingStatus.Overdue : BookingStatus.ActiveRental, actor, "Extension declined", tx);
            await _notify.NotifyUserAsync(e.Int("RenterUserId"), approve ? "extension.approved" : "extension.rejected", "Customer",
                D(("booking_ref", e.Str("BookingRef")), ("amount", _fmt.Money(e.Dec("ExtraAmount") + e.Dec("VatAmount"))), ("reason", reason)), $"/customer/bookings/{e.Int("BookingId")}", tx);
            await _audit.LogAsync(approve ? "Approved extension" : "Declined extension", "Extensions", "EX-" + extensionId, "Pending", approve ? "Approved" : "Rejected", tx: tx);
        });
    }

    public async Task OnExtensionPaidAsync(int extensionId, int paymentId, DbTx tx)
    {
        var e = await _db.QuerySingleAsync("SELECT e.*, b.ListingId, b.Status AS BookingStatus, b.RenterUserId, b.OwnerUserId, b.BookingRef FROM dbo.BookingExtensions e WITH (UPDLOCK) JOIN dbo.Bookings b ON b.BookingId = e.BookingId WHERE e.ExtensionId = @extensionId", new { extensionId }, tx)
                ?? throw new InvalidOperationException("Extension not found.");
        var bookingId = e.Int("BookingId");
        if (e.Str("Status") != "Approved")
        {
            // Called once per newly successful payment, so a paid, cancelled or rejected extension here means a second or unwanted payment.
            await _finance.QueuePaymentRefundAsync(paymentId, "Payment received for an extension that was " + e.Str("Status").ToLowerInvariant(), tx, updateBookingStatus: false);
            return;
        }
        await _db.ScalarAsync<int>("DECLARE @r int; EXEC @r = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; SELECT @r;", new { res = "listing:" + e.Int("ListingId") }, tx);
        if (!await IsAvailableAsync(e.Int("ListingId"), e.Date("OldEndUtc"), e.Date("RequestedEndUtc"), bookingId, tx))
        {
            await _db.ExecuteAsync("UPDATE dbo.BookingExtensions SET Status = N'Cancelled', DecisionReason = N'Dates taken before payment completed' WHERE ExtensionId = @extensionId", new { extensionId }, tx);
            await _finance.QueuePaymentRefundAsync(paymentId, "Extension dates no longer available", tx);
            return;
        }
        await _db.ExecuteAsync("UPDATE dbo.BookingExtensions SET Status = N'Paid' WHERE ExtensionId = @extensionId", new { extensionId }, tx);
        await _db.ExecuteAsync("UPDATE dbo.Bookings SET EndUtc = @end, Days = Days + @extra, UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId", new { end = e.Date("RequestedEndUtc"), extra = e.Int("ExtraDays"), bookingId }, tx);
        await _db.ExecuteAsync("UPDATE dbo.AvailabilityBlocks SET EndUtc = @end WHERE BookingId = @bookingId AND BlockType = N'Booking'", new { end = e.Date("RequestedEndUtc"), bookingId }, tx);
        if (e.Str("BookingStatus") is BookingStatus.ExtensionRequested or BookingStatus.ReturnDue or BookingStatus.Overdue)
            await TransitionAsync(bookingId, BookingStatus.ActiveRental, Actor.System, "Extension paid", tx);
        await _finance.RecordExtensionPaidAsync(extensionId, tx);
        if (e.IntOrNull("OwnerUserId") is { } owner)
            await _notify.NotifyUserAsync(owner, "extension.paid", "Member", D(("booking_ref", e.Str("BookingRef")), ("new_return", _fmt.DateTime(e.Date("RequestedEndUtc")))), $"/member/bookings/{bookingId}", tx);
    }

    public async Task<int> ExpireReservationsAsync(CancellationToken ct)
    {
        // A Stripe Checkout session stays payable for 31 minutes after it is created (Stripe's minimum is 30), which can outlast the hold.
        // Wait until the newest gateway session for the booking can no longer be paid before expiring it. Payments that still land later
        // (e.g. delayed payment methods) are refunded automatically by OnBookingPaidAsync.
        var rows = await _db.QueryAsync(@"SELECT b.BookingId FROM dbo.Bookings b WHERE b.Status = N'Pending Payment' AND b.ReservationExpiresUtc < SYSUTCDATETIME()
            AND NOT EXISTS (SELECT 1 FROM dbo.Payments p WHERE p.BookingId = b.BookingId AND p.Purpose = N'Booking' AND p.Status = N'Pending'
                            AND p.CreatedUtc > DATEADD(MINUTE, -32, SYSUTCDATETIME()))", null, null, ct);
        foreach (var r in rows)
            await _db.InTransactionAsync(tx => TransitionAsync(r.Int("BookingId"), BookingStatus.Expired, Actor.System, "Checkout not completed in time", tx), IsolationLevel.ReadCommitted, ct);
        await _db.ExecuteAsync("DELETE FROM dbo.AvailabilityBlocks WHERE BlockType = N'Reservation' AND ExpiresUtc < SYSUTCDATETIME()", null, null, ct);
        return rows.Count;
    }

    public async Task<int> ExpireOwnerApprovalsAsync(CancellationToken ct)
    {
        var rows = await _db.QueryAsync("SELECT BookingId, RenterUserId, BookingRef FROM dbo.Bookings WHERE Status = N'Pending Owner Approval' AND OwnerResponseDueUtc < SYSUTCDATETIME()", null, null, ct);
        foreach (var r in rows)
        {
            var id = r.Int("BookingId");
            await _db.InTransactionAsync(async tx =>
            {
                await TransitionAsync(id, BookingStatus.Expired, Actor.System, "Owner did not respond in time", tx);
                await _finance.CancelFinancialsAsync(id, tx);
                await _finance.QueueFullRefundAsync(id, null, "Owner did not respond in time", Actor.System, tx);
                await _notify.NotifyUserAsync(r.Int("RenterUserId"), "booking.expired_refunded", "Customer", D(("booking_ref", r.Str("BookingRef"))), $"/customer/bookings/{id}", tx);
            }, IsolationLevel.ReadCommitted, ct);
        }
        return rows.Count;
    }

    public async Task<int> UpdateReturnStatusesAsync(CancellationToken ct)
    {
        var changed = 0;
        var due = await _db.QueryAsync("SELECT BookingId FROM dbo.Bookings WHERE Status = N'Active Rental' AND EndUtc <= DATEADD(HOUR, 12, SYSUTCDATETIME()) AND EndUtc > SYSUTCDATETIME()", null, null, ct);
        foreach (var r in due) { await _db.InTransactionAsync(tx => TransitionAsync(r.Int("BookingId"), BookingStatus.ReturnDue, Actor.System, null, tx), IsolationLevel.ReadCommitted, ct); changed++; }
        var overdue = await _db.QueryAsync(@"SELECT b.BookingId, b.RenterUserId, b.OwnerUserId, b.BookingRef, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
                                             WHERE b.Status IN (N'Active Rental', N'Return Due', N'Extension Requested') AND DATEADD(MINUTE, b.GraceMinutes, b.EndUtc) < SYSUTCDATETIME()", null, null, ct);
        foreach (var r in overdue)
        {
            var id = r.Int("BookingId");
            await _db.InTransactionAsync(async tx =>
            {
                await TransitionAsync(id, BookingStatus.Overdue, Actor.System, "Not returned after the grace period", tx);
                var data = D(("booking_ref", r.Str("BookingRef")), ("item", r.Str("ListingName")));
                await _notify.NotifyUserAsync(r.Int("RenterUserId"), "booking.overdue", "Customer", data, $"/customer/bookings/{id}", tx);
                if (r.IntOrNull("OwnerUserId") is { } owner) await _notify.NotifyUserAsync(owner, "booking.overdue_owner", "Member", data, $"/member/bookings/{id}", tx);
                await _notify.NotifyAdminsAsync("booking.overdue_admin", data, $"/admin/bookings/{id}", tx);
            }, IsolationLevel.ReadCommitted, ct);
            changed++;
        }
        // Running late fee shown on overdue bookings (final amount is fixed when the return is confirmed).
        await _db.ExecuteAsync(@"UPDATE dbo.Bookings SET LateFeeAmount = CASE WHEN LateFeeHourly <= 0 THEN 0 ELSE
                 (DATEDIFF(MINUTE, EndUtc, SYSUTCDATETIME()) / 1440) * CASE WHEN 24 * LateFeeHourly > LateFeeDailyMax AND LateFeeDailyMax > 0 THEN LateFeeDailyMax ELSE 24 * LateFeeHourly END
                 + CASE WHEN ((DATEDIFF(MINUTE, EndUtc, SYSUTCDATETIME()) % 1440) + 59) / 60 * LateFeeHourly > LateFeeDailyMax AND LateFeeDailyMax > 0 THEN LateFeeDailyMax
                        ELSE ((DATEDIFF(MINUTE, EndUtc, SYSUTCDATETIME()) % 1440) + 59) / 60 * LateFeeHourly END END
                 WHERE Status = N'Overdue'", null, null, ct);
        // Escalate long overdue rentals to a support case once.
        var hours = _s.GetInt(SettingKeys.LateEscalateHours, 24);
        await _db.ExecuteAsync(@"INSERT INTO dbo.SupportCases (BookingId, FromUserId, AgainstUserId, Kind, IssueType, Urgency, Description)
                                 SELECT b.BookingId, b.OwnerUserId, b.RenterUserId, N'Issue', N'Item not returned', N'High', N'Automatically opened: rental overdue by more than ' + CAST(@hours AS nvarchar(10)) + N' hours.'
                                 FROM dbo.Bookings b WHERE b.Status = N'Overdue' AND DATEADD(HOUR, @hours, b.EndUtc) < SYSUTCDATETIME()
                                 AND NOT EXISTS (SELECT 1 FROM dbo.SupportCases c WHERE c.BookingId = b.BookingId AND c.IssueType = N'Item not returned')", new { hours }, null, ct);
        return changed;
    }

    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();
}

internal static class TimeParse
{
    public static TimeSpan ToTime(this string s) => TimeSpan.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : TimeSpan.Zero;
}
