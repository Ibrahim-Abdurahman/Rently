using System.Data;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public sealed record MemberBalances(decimal Pending, decimal Available, decimal Requested, decimal Paid, decimal OnHold, decimal LifetimeNet, decimal LifetimeCommission);

public interface IFinanceService
{
    Task RecordBookingPaidAsync(int bookingId, int paymentId, DbTx tx);
    Task RecordExtensionPaidAsync(int extensionId, DbTx tx);
    Task CancelFinancialsAsync(int bookingId, DbTx tx, decimal? refundedRentPortion = null);
    Task QueueFullRefundAsync(int bookingId, int? paymentId, string reason, Actor actor, DbTx tx);
    Task QueueCancellationRefundAsync(int bookingId, Pricing.RefundSplit split, string reason, Actor actor, DbTx tx);
    /// <summary>Queues a full refund of one payment. Set <paramref name="updateBookingStatus"/> to false for a stray or duplicate payment on a booking that is otherwise fine.</summary>
    Task QueuePaymentRefundAsync(int paymentId, string reason, DbTx tx, bool updateBookingStatus = true);
    Task<int> RequestManualRefundAsync(int bookingId, decimal amount, string reason, Actor actor);
    Task DecideRefundAsync(int refundId, bool approve, string? reason, Actor actor);
    Task OnReturnedAsync(int bookingId, decimal lateFee, DbTx tx);
    Task ReleaseDepositAsync(int bookingId, decimal deduct, string reason, Actor actor, int? disputeId, DbTx tx);
    Task<int> ProcessDueAsync(CancellationToken ct);
    Task<MemberBalances> BalancesAsync(int memberUserId);
    Task<int> RequestPayoutAsync(int memberUserId, string idempotencyKey, string? note);
    Task PayoutActionAsync(int payoutId, string action, string? reference, string? reason, Actor actor);
    Task AddCommissionRateAsync(decimal rate, DateTime effectiveFromUtc, string note, Actor actor);
    Task AdjustEarningAsync(int earningId, decimal amount, string reason, Actor actor);
}

public sealed class FinanceService : IFinanceService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly Fmt _fmt;

    public FinanceService(IDb db, ISettingsService s, IAuditService audit, INotificationService notify, Fmt fmt)
    { _db = db; _s = s; _audit = audit; _notify = notify; _fmt = fmt; }

    private static Dictionary<string, string?> D(params (string K, string? V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);

    public async Task RecordBookingPaidAsync(int bookingId, int paymentId, DbTx tx)
    {
        var b = await _db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }, tx) ?? throw new InvalidOperationException("Booking missing.");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.CommissionTransactions WHERE BookingId = @bookingId AND Kind IN (N'Commission', N'Allocation')", new { bookingId }, tx) > 0) return;
        var memberOwned = b.Str("OwnerType") == "M";
        if (memberOwned)
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType)
                                     VALUES (@bookingId, 'M', N'Commission', @base, @rate, @amount, N'Commission on member-owned rental', N'System')",
                new { bookingId, @base = b.Dec("CommissionBase"), rate = b.Dec("CommissionRate"), amount = b.Dec("CommissionAmount") }, tx);
            await _db.ExecuteAsync(@"INSERT INTO dbo.MemberEarnings (BookingId, MemberUserId, RentalAmount, CommissionRate, CommissionAmount, GrossNet, Status)
                                     VALUES (@bookingId, @owner, @base, @rate, @commission, @net, N'Pending')",
                new { bookingId, owner = b.Int("OwnerUserId"), @base = b.Dec("CommissionBase"), rate = b.Dec("CommissionRate"), commission = b.Dec("CommissionAmount"), net = b.Dec("MemberEarningAmount") }, tx);
        }
        else
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType)
                                     VALUES (@bookingId, 'R', N'Allocation', @base, 100, @base, N'Rently-owned rental revenue (no member commission)', N'System')",
                new { bookingId, @base = b.Dec("CommissionBase") }, tx);
        }
        if (b.Dec("DepositAmount") > 0)
        {
            var depId = await _db.ScalarAsync<int>(@"INSERT INTO dbo.SecurityDeposits (BookingId, Amount, Status, HeldUtc, PaymentId) OUTPUT INSERTED.DepositId
                                                     VALUES (@bookingId, @amount, N'Held', SYSUTCDATETIME(), @paymentId)", new { bookingId, amount = b.Dec("DepositAmount"), paymentId }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.DepositTransactions (DepositId, Type, Amount, Reason, ActorType) VALUES (@depId, N'Hold', @amount, N'Collected with booking payment', N'System')",
                new { depId, amount = b.Dec("DepositAmount") }, tx);
        }
        var p = await _db.QuerySingleAsync("SELECT RentPortion FROM dbo.Payments WHERE PaymentId = @paymentId", new { paymentId }, tx);
        var gross = p?.Dec("RentPortion") ?? b.Dec("TotalAmount");
        await _db.ExecuteAsync("INSERT INTO dbo.InvoiceRecords (BookingId, PaymentId, NetAmount, VatAmount, TotalAmount) VALUES (@bookingId, @paymentId, @net, @vat, @gross)",
            new { bookingId, paymentId, net = gross - b.Dec("VatAmount"), vat = b.Dec("VatAmount"), gross }, tx);
    }

    public async Task RecordExtensionPaidAsync(int extensionId, DbTx tx)
    {
        var e = await _db.QuerySingleAsync("SELECT e.*, b.OwnerType, b.OwnerUserId, b.CommissionRate FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId WHERE e.ExtensionId = @extensionId", new { extensionId }, tx)
                ?? throw new InvalidOperationException("Extension missing.");
        var bookingId = e.Int("BookingId");
        if (e.Str("OwnerType") == "M")
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType)
                                     VALUES (@bookingId, 'M', N'Commission', @base, @rate, @amount, @reason, N'System')",
                new { bookingId, @base = e.Dec("ExtraAmount"), rate = e.Dec("CommissionRate"), amount = e.Dec("CommissionAmount"), reason = "Commission on extension EX-" + extensionId }, tx);
            await _db.ExecuteAsync(@"UPDATE dbo.MemberEarnings SET RentalAmount = RentalAmount + @base, CommissionAmount = CommissionAmount + @c, GrossNet = GrossNet + @net, UpdatedUtc = SYSUTCDATETIME()
                                     WHERE BookingId = @bookingId", new { bookingId, @base = e.Dec("ExtraAmount"), c = e.Dec("CommissionAmount"), net = e.Dec("ExtraAmount") - e.Dec("CommissionAmount") }, tx);
        }
        else
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType)
                                     VALUES (@bookingId, 'R', N'Allocation', @base, 100, @base, @reason, N'System')",
                new { bookingId, @base = e.Dec("ExtraAmount"), reason = "Rently-owned extension EX-" + extensionId }, tx);
        }
    }

    public async Task CancelFinancialsAsync(int bookingId, DbTx tx, decimal? refundedRentPortion = null)
    {
        var b = await _db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }, tx);
        if (b is null || b.Str("PaymentStatus") != "Paid") return;
        var refunded = refundedRentPortion ?? b.Dec("CommissionBase");
        var keptBase = Math.Max(0, b.Dec("CommissionBase") - refunded);
        if (b.Str("OwnerType") == "M")
        {
            var keptCommission = Pricing.R(keptBase * b.Dec("CommissionRate") / 100m);
            var reverse = b.Dec("CommissionAmount") - keptCommission;
            if (reverse != 0)
                await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType)
                                         VALUES (@bookingId, 'M', N'Adjustment', @base, @rate, @amount, N'Commission reversed on cancellation', N'System')",
                    new { bookingId, @base = -refunded, rate = b.Dec("CommissionRate"), amount = -reverse }, tx);
            if (keptBase <= 0)
                await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Status = N'Cancelled', UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId AND Status IN (N'Pending', N'On hold')", new { bookingId }, tx);
            else
                await _db.ExecuteAsync(@"UPDATE dbo.MemberEarnings SET RentalAmount = @kept, CommissionAmount = @kc, GrossNet = @net, AvailableFromUtc = DATEADD(HOUR, @h, SYSUTCDATETIME()), UpdatedUtc = SYSUTCDATETIME()
                                         WHERE BookingId = @bookingId AND Status IN (N'Pending', N'On hold')",
                    new { bookingId, kept = keptBase, kc = keptCommission, net = keptBase - keptCommission, h = _s.GetInt(SettingKeys.EarningAvailableAfterHours, 48) }, tx);
        }
        else if (refunded > 0)
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType)
                                     VALUES (@bookingId, 'R', N'Adjustment', @base, 100, @base, N'Rently revenue reversed on cancellation', N'System')", new { bookingId, @base = -refunded }, tx);
        }
        // Deposit is returned in full on any cancellation.
        var dep = await _db.QuerySingleAsync("SELECT * FROM dbo.SecurityDeposits WHERE BookingId = @bookingId AND Status = N'Held'", new { bookingId }, tx);
        if (dep is not null)
        {
            var amount = dep.Dec("Amount");
            await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET Status = N'Released', ReleasedAmount = @amount, ReleasedUtc = SYSUTCDATETIME() WHERE DepositId = @id", new { id = dep.Int("DepositId"), amount }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.DepositTransactions (DepositId, Type, Amount, Reason, ActorType) VALUES (@id, N'Release', @amount, N'Booking cancelled', N'System')", new { id = dep.Int("DepositId"), amount }, tx);
            if (amount > 0) await InsertRefund(bookingId, dep.IntOrNull("PaymentId"), "Deposit", amount, 0, 0, 0, "Security deposit returned (booking cancelled)", "Pending", Actor.System, tx);
        }
    }

    private async Task<int> InsertRefund(int bookingId, int? paymentId, string kind, decimal amount, decimal rent, decimal vat, decimal fee, string reason, string status, Actor actor, DbTx tx, bool updateBookingStatus = true)
    {
        paymentId ??= await _db.ScalarAsync<int?>("SELECT TOP 1 PaymentId FROM dbo.Payments WHERE BookingId = @bookingId AND Purpose = N'Booking' AND Status IN (N'Successful', N'Partially refunded') ORDER BY PaymentId", new { bookingId }, tx);
        var total = await _db.ScalarAsync<decimal?>("SELECT Amount - RefundedAmount FROM dbo.Payments WHERE PaymentId = @paymentId", new { paymentId }, tx) ?? 0m;
        var queued = await _db.ScalarAsync<decimal?>("SELECT SUM(Amount) FROM dbo.Refunds WHERE PaymentId = @paymentId AND Status IN (N'Requested', N'Pending')", new { paymentId }, tx) ?? 0m;
        if (amount > total - queued) amount = Math.Max(0, total - queued);
        if (amount <= 0) return 0;
        var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Refunds (BookingId, PaymentId, Kind, Amount, RentPortion, VatPortion, FeePortion, RefundType, Reason, Status, IdempotencyKey, RequestedByType, RequestedById)
                                             OUTPUT INSERTED.RefundId VALUES (@bookingId, @paymentId, @kind, @amount, @rent, @vat, @fee, @type, @reason, @status, @key, @t, @aid)",
            new { bookingId, paymentId, kind, amount, rent, vat, fee, type = amount >= total ? "Full" : "Partial", reason = reason.Length > 600 ? reason[..600] : reason, status, key = Guid.NewGuid().ToString("N"), t = actor.Type, aid = actor.Id }, tx);
        if (kind == "Rental" && updateBookingStatus) await _db.ExecuteAsync("UPDATE dbo.Bookings SET PaymentStatus = N'Refund pending' WHERE BookingId = @bookingId", new { bookingId }, tx);
        return id;
    }

    public async Task QueueFullRefundAsync(int bookingId, int? paymentId, string reason, Actor actor, DbTx tx)
    {
        var b = await _db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }, tx);
        if (b is null) return;
        await InsertRefund(bookingId, paymentId, "Rental", b.Dec("TotalAmount"), b.Dec("RentalAmount") - b.Dec("DiscountAmount") + b.Dec("AdditionalFees"), b.Dec("VatAmount"), b.Dec("ServiceFee"), reason, "Pending", actor, tx);
        var dep = await _db.QuerySingleAsync("SELECT DepositId, Amount, PaymentId FROM dbo.SecurityDeposits WHERE BookingId = @bookingId AND Status = N'Held'", new { bookingId }, tx);
        if (dep is not null)
        {
            await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET Status = N'Released', ReleasedAmount = Amount, ReleasedUtc = SYSUTCDATETIME() WHERE DepositId = @id", new { id = dep.Int("DepositId") }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.DepositTransactions (DepositId, Type, Amount, Reason, ActorType) VALUES (@id, N'Release', @a, @r, N'System')", new { id = dep.Int("DepositId"), a = dep.Dec("Amount"), r = reason }, tx);
            await InsertRefund(bookingId, dep.IntOrNull("PaymentId") ?? paymentId, "Deposit", dep.Dec("Amount"), 0, 0, 0, "Security deposit returned", "Pending", actor, tx);
        }
        else if (b.Dec("DepositAmount") > 0 && paymentId is not null)
        {
            // Payment arrived for a booking that was never confirmed: return the deposit portion too.
            await InsertRefund(bookingId, paymentId, "Deposit", b.Dec("DepositAmount"), 0, 0, 0, "Security deposit returned", "Pending", actor, tx);
        }
    }

    public async Task QueueCancellationRefundAsync(int bookingId, Pricing.RefundSplit split, string reason, Actor actor, DbTx tx)
    {
        if (split.Total > 0) await InsertRefund(bookingId, null, "Rental", split.Total, split.Rent, split.Vat, split.Fee, $"{split.Rule}. Reason: {reason}", "Pending", actor, tx);
    }

    public async Task QueuePaymentRefundAsync(int paymentId, string reason, DbTx tx, bool updateBookingStatus = true)
    {
        var p = await _db.QuerySingleAsync("SELECT BookingId, Amount, Purpose FROM dbo.Payments WHERE PaymentId = @paymentId", new { paymentId }, tx);
        if (p is null) return;
        await InsertRefund(p.Int("BookingId"), paymentId, p.Str("Purpose") == "Extension" ? "Extension" : "Rental", p.Dec("Amount"), p.Dec("Amount"), 0, 0, reason, "Pending", Actor.System, tx, updateBookingStatus);
    }

    public async Task<int> RequestManualRefundAsync(int bookingId, decimal amount, string reason, Actor actor)
    {
        if (amount <= 0) throw new BusinessException("Enter a refund amount above zero.");
        if ((reason?.Trim().Length ?? 0) < 10) throw new BusinessException("Explain the refund in at least 10 characters.");
        var b = await _db.QuerySingleAsync("SELECT BookingRef, TotalAmount, VatRate, PaymentStatus FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }) ?? throw new BusinessException("Booking not found.");
        if (b.Str("PaymentStatus") is not ("Paid" or "Refund pending" or "Partially refunded")) throw new BusinessException("Only paid bookings can be refunded.");
        var refundedRental = await _db.ScalarAsync<decimal?>("SELECT SUM(Amount) FROM dbo.Refunds WHERE BookingId = @bookingId AND Kind = N'Rental' AND Status IN (N'Requested', N'Pending', N'Completed')", new { bookingId }) ?? 0m;
        if (amount > b.Dec("TotalAmount") - refundedRental) throw new BusinessException($"The most that can still be refunded is {_fmt.Money(b.Dec("TotalAmount") - refundedRental)}. Deposits are released from the deposit screen.");
        var needsApproval = amount > _s.GetDec(SettingKeys.RefundApprovalAbove, 1000);
        var vat = Pricing.R(amount - amount / (1 + b.Dec("VatRate") / 100m));
        return await _db.InTransactionAsync(async tx =>
        {
            var id = await InsertRefund(bookingId, null, "Rental", amount, amount - vat, vat, 0, reason!.Trim(), needsApproval ? "Requested" : "Pending", actor, tx);
            if (id == 0) throw new BusinessException("Nothing left to refund on this payment.");
            await _db.ExecuteAsync(@"INSERT INTO dbo.FinancialAdjustments (Kind, BookingId, Amount, Reason, ActorType, ActorId) VALUES (N'Manual refund', @bookingId, @amount, @reason, @t, @aid)",
                new { bookingId, amount = -amount, reason = reason!.Trim(), t = actor.Type, aid = actor.Id }, tx);
            await _audit.LogAsync(needsApproval ? "Requested refund (needs second approval)" : "Issued refund", "Refunds", "RF-" + id, null, _fmt.Money(amount) + " on " + b.Str("BookingRef"), tx: tx);
            return id;
        });
    }

    public async Task DecideRefundAsync(int refundId, bool approve, string? reason, Actor actor)
    {
        var r = await _db.QuerySingleAsync("SELECT * FROM dbo.Refunds WHERE RefundId = @refundId", new { refundId }) ?? throw new BusinessException("Refund not found.");
        if (r.Str("Status") != "Requested") throw new BusinessException("This refund is not waiting for approval.");
        if (r.Str("RequestedByType") == "Admin" && r.IntOrNull("RequestedById") == actor.Id) throw new BusinessException("A different staff member must approve a refund you requested.");
        if (!approve && (reason?.Trim().Length ?? 0) < 5) throw new BusinessException("Enter a reason.");
        await _db.ExecuteAsync("UPDATE dbo.Refunds SET Status = @st, DecidedBy = @by, DecisionReason = @reason WHERE RefundId = @refundId AND Status = N'Requested'",
            new { refundId, st = approve ? "Pending" : "Rejected", by = actor.Id, reason });
        await _audit.LogAsync(approve ? "Approved refund" : "Rejected refund", "Refunds", "RF-" + refundId, "Requested", approve ? "Pending" : "Rejected");
    }

    public async Task OnReturnedAsync(int bookingId, decimal lateFee, DbTx tx)
    {
        var b = await _db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }, tx) ?? throw new InvalidOperationException("Booking missing.");
        var claimHours = _s.GetInt(SettingKeys.DepositClaimWindowHours, 48);
        await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET Status = N'Refundable', ReleaseDueUtc = DATEADD(HOUR, @h, SYSUTCDATETIME()) WHERE BookingId = @bookingId AND Status = N'Held'", new { bookingId, h = claimHours }, tx);
        await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET AvailableFromUtc = DATEADD(HOUR, @h, SYSUTCDATETIME()), UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId AND Status = N'Pending'",
            new { bookingId, h = _s.GetInt(SettingKeys.EarningAvailableAfterHours, 48) }, tx);
        if (lateFee <= 0) return;
        var dep = await _db.QuerySingleAsync("SELECT DepositId, Amount, DeductedAmount, ReleasedAmount FROM dbo.SecurityDeposits WHERE BookingId = @bookingId", new { bookingId }, tx);
        var fromDeposit = dep is null ? 0 : Math.Min(lateFee, dep.Dec("Amount") - dep.Dec("DeductedAmount") - dep.Dec("ReleasedAmount"));
        if (dep is not null && fromDeposit > 0)
        {
            await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET DeductedAmount = DeductedAmount + @a WHERE DepositId = @id", new { id = dep.Int("DepositId"), a = fromDeposit }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.DepositTransactions (DepositId, Type, Amount, Reason, ActorType) VALUES (@id, N'Deduction', @a, N'Late return fee', N'System')", new { id = dep.Int("DepositId"), a = fromDeposit }, tx);
        }
        if (lateFee > fromDeposit)
            await _db.ExecuteAsync("INSERT INTO dbo.FinancialAdjustments (Kind, BookingId, Amount, Reason, ActorType) VALUES (N'Late fee outstanding', @bookingId, @a, N'Late fee above the deposit; collect from renter', N'System')",
                new { bookingId, a = lateFee - fromDeposit }, tx);
        if (fromDeposit > 0) await CreditOwner(b, fromDeposit, "Late return fee", true, tx);
    }

    /// <summary>Credits money taken from a deposit (late fee or damage) to the owner. Late fees carry commission; damage compensation does not.</summary>
    private async Task CreditOwner(Row b, decimal amount, string reason, bool commissionable, DbTx tx)
    {
        var bookingId = b.Int("BookingId");
        if (b.Str("OwnerType") == "M")
        {
            var commission = commissionable ? Pricing.R(amount * b.Dec("CommissionRate") / 100m) : 0m;
            if (commission > 0)
                await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType) VALUES (@bookingId, 'M', N'Commission', @base, @rate, @c, @reason, N'System')",
                    new { bookingId, @base = amount, rate = b.Dec("CommissionRate"), c = commission, reason = "Commission on " + reason.ToLowerInvariant() }, tx);
            await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Adjustments = Adjustments + @net, UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @bookingId AND Status IN (N'Pending', N'On hold', N'Available')",
                new { bookingId, net = amount - commission }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.FinancialAdjustments (Kind, BookingId, MemberUserId, Amount, Reason, ActorType) VALUES (N'Owner credit', @bookingId, @m, @a, @reason, N'System')",
                new { bookingId, m = b.IntOrNull("OwnerUserId"), a = amount - commission, reason }, tx);
        }
        else
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CommissionTransactions (BookingId, OwnerType, Kind, BaseAmount, Rate, Amount, Reason, ActorType) VALUES (@bookingId, 'R', N'Allocation', @a, 100, @a, @reason, N'System')",
                new { bookingId, a = amount, reason = reason + " (Rently-owned)" }, tx);
        }
    }

    public async Task ReleaseDepositAsync(int bookingId, decimal deduct, string reason, Actor actor, int? disputeId, DbTx tx)
    {
        var dep = await _db.QuerySingleAsync("SELECT * FROM dbo.SecurityDeposits WITH (UPDLOCK) WHERE BookingId = @bookingId", new { bookingId }, tx) ?? throw new BusinessException("This booking has no deposit.");
        if (dep.Str("Status") is "Released" or "Deducted" or "Partially deducted" or "Cancelled") throw new BusinessException("The deposit has already been settled.");
        var remaining = dep.Dec("Amount") - dep.Dec("DeductedAmount") - dep.Dec("ReleasedAmount");
        if (deduct < 0 || deduct > remaining) throw new BusinessException($"The deduction must be between 0 and {_fmt.Money(remaining)}.");
        var b = await _db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @bookingId", new { bookingId }, tx) ?? throw new InvalidOperationException();
        var id = dep.Int("DepositId");
        if (deduct > 0)
        {
            await _db.ExecuteAsync("INSERT INTO dbo.DepositTransactions (DepositId, Type, Amount, Reason, DisputeId, ActorType, ActorId) VALUES (@id, N'Deduction', @deduct, @reason, @disputeId, @t, @aid)",
                new { id, deduct, reason, disputeId, t = actor.Type, aid = actor.Id }, tx);
            await CreditOwner(b, deduct, "Deposit deduction: " + reason, false, tx);
        }
        var release = remaining - deduct;
        if (release > 0)
        {
            await _db.ExecuteAsync("INSERT INTO dbo.DepositTransactions (DepositId, Type, Amount, Reason, DisputeId, ActorType, ActorId) VALUES (@id, N'Release', @release, @reason, @disputeId, @t, @aid)",
                new { id, release, reason = deduct > 0 ? "Balance released after deduction" : "Released – no claim", disputeId, t = actor.Type, aid = actor.Id }, tx);
            await InsertRefund(bookingId, dep.IntOrNull("PaymentId"), "Deposit", release, 0, 0, 0, "Security deposit returned", "Pending", actor, tx);
        }
        var totalDeducted = dep.Dec("DeductedAmount") + deduct;
        var status = totalDeducted == 0 ? "Released" : totalDeducted >= dep.Dec("Amount") ? "Deducted" : "Partially deducted";
        await _db.ExecuteAsync("UPDATE dbo.SecurityDeposits SET Status = @status, DeductedAmount = @totalDeducted, ReleasedAmount = ReleasedAmount + @release, ReleasedUtc = SYSUTCDATETIME() WHERE DepositId = @id",
            new { id, status, totalDeducted, release }, tx);
        await _audit.LogAsync("Settled security deposit", "Deposits", b.Str("BookingRef"), dep.Str("Status"), $"{status}: deducted {_fmt.Money(deduct)}, released {_fmt.Money(release)}", tx: tx);
        await _notify.NotifyUserAsync(b.Int("RenterUserId"), "deposit.released", "Customer",
            D(("booking_ref", b.Str("BookingRef")), ("released", _fmt.Money(release)), ("deducted", _fmt.Money(totalDeducted))), $"/customer/bookings/{bookingId}", tx);
    }

    public async Task<int> ProcessDueAsync(CancellationToken ct)
    {
        var done = 0;
        if (_s.GetBool(SettingKeys.DepositAutoRelease, true))
        {
            var due = await _db.QueryAsync(@"SELECT d.BookingId FROM dbo.SecurityDeposits d JOIN dbo.Bookings b ON b.BookingId = d.BookingId
                                             WHERE d.Status = N'Refundable' AND d.ReleaseDueUtc <= SYSUTCDATETIME() AND b.Status = N'Returned'
                                             AND NOT EXISTS (SELECT 1 FROM dbo.Disputes x WHERE x.BookingId = d.BookingId AND x.Status IN (N'Open', N'Under Review'))", null, null, ct);
            foreach (var r in due)
            {
                await _db.InTransactionAsync(tx => ReleaseDepositAsync(r.Int("BookingId"), 0, "Claim window ended without a claim", Actor.System, null, tx), IsolationLevel.ReadCommitted, ct);
                done++;
            }
        }
        // Complete returned bookings once their deposit is settled (or there was none) and the claim window has passed.
        var claimHours = _s.GetInt(SettingKeys.DepositClaimWindowHours, 48);
        var completable = await _db.QueryAsync(@"SELECT b.BookingId FROM dbo.Bookings b WHERE b.Status = N'Returned' AND DATEADD(HOUR, @h, b.ReturnedUtc) <= SYSUTCDATETIME()
                                                 AND NOT EXISTS (SELECT 1 FROM dbo.SecurityDeposits d WHERE d.BookingId = b.BookingId AND d.Status IN (N'Held', N'Refundable', N'Disputed'))
                                                 AND NOT EXISTS (SELECT 1 FROM dbo.Disputes x WHERE x.BookingId = b.BookingId AND x.Status IN (N'Open', N'Under Review'))", new { h = claimHours }, null, ct);
        foreach (var r in completable)
        {
            var id = r.Int("BookingId");
            await _db.InTransactionAsync(async tx =>
            {
                var n = await _db.ExecuteAsync("UPDATE dbo.Bookings SET Status = N'Completed', CompletedUtc = SYSUTCDATETIME(), UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @id AND Status = N'Returned'", new { id }, tx);
                if (n == 1)
                {
                    await _db.ExecuteAsync("INSERT INTO dbo.BookingStatusHistory (BookingId, FromStatus, ToStatus, ActorType, ActorName, Reason) VALUES (@id, N'Returned', N'Completed', N'System', N'System', N'Claim window ended')", new { id }, tx);
                    await _db.ExecuteAsync(@"UPDATE p SET CompletedRentals = CompletedRentals + 1 FROM dbo.MemberProfiles p JOIN dbo.Bookings b ON b.OwnerUserId = p.UserId WHERE b.BookingId = @id", new { id }, tx);
                }
            }, IsolationLevel.ReadCommitted, ct);
            done++;
        }
        done += await _db.ExecuteAsync(@"UPDATE e SET Status = N'Available', UpdatedUtc = SYSUTCDATETIME() FROM dbo.MemberEarnings e JOIN dbo.Bookings b ON b.BookingId = e.BookingId
                                         WHERE e.Status = N'Pending' AND e.AvailableFromUtc <= SYSUTCDATETIME() AND b.Status IN (N'Completed', N'Cancelled', N'Refunded', N'Returned')
                                         AND NOT EXISTS (SELECT 1 FROM dbo.Disputes x WHERE x.BookingId = e.BookingId AND x.Status IN (N'Open', N'Under Review'))", null, null, ct);
        // Move fully refunded cancellations to Refunded.
        var refunded = await _db.QueryAsync(@"SELECT b.BookingId, b.Status FROM dbo.Bookings b WHERE b.Status IN (N'Cancelled', N'Rejected', N'Expired', N'Refund Pending') AND b.PaymentStatus IN (N'Refund pending', N'Refunded', N'Paid')
                                              AND EXISTS (SELECT 1 FROM dbo.Refunds r WHERE r.BookingId = b.BookingId AND r.Status = N'Completed')
                                              AND NOT EXISTS (SELECT 1 FROM dbo.Refunds r WHERE r.BookingId = b.BookingId AND r.Status IN (N'Requested', N'Pending'))", null, null, ct);
        foreach (var r in refunded)
        {
            await _db.ExecuteAsync(@"UPDATE dbo.Bookings SET Status = N'Refunded', PaymentStatus = N'Refunded', UpdatedUtc = SYSUTCDATETIME() WHERE BookingId = @id;
                                     INSERT INTO dbo.BookingStatusHistory (BookingId, FromStatus, ToStatus, ActorType, ActorName, Reason) VALUES (@id, @from, N'Refunded', N'System', N'System', N'Refund completed by gateway')",
                new { id = r.Int("BookingId"), from = r.Str("Status") }, null, ct);
            done++;
        }
        return done;
    }

    public async Task<MemberBalances> BalancesAsync(int memberUserId)
    {
        var r = await _db.QuerySingleAsync(@"SELECT
            SUM(CASE WHEN Status = N'Pending' THEN NetAmount ELSE 0 END) AS Pending,
            SUM(CASE WHEN Status = N'Available' THEN NetAmount ELSE 0 END) AS Available,
            SUM(CASE WHEN Status IN (N'Requested', N'Approved') THEN NetAmount ELSE 0 END) AS Requested,
            SUM(CASE WHEN Status = N'Paid' THEN NetAmount ELSE 0 END) AS Paid,
            SUM(CASE WHEN Status = N'On hold' THEN NetAmount ELSE 0 END) AS OnHold,
            SUM(CASE WHEN Status <> N'Cancelled' THEN NetAmount ELSE 0 END) AS Lifetime,
            SUM(CASE WHEN Status <> N'Cancelled' THEN CommissionAmount ELSE 0 END) AS Commission
            FROM dbo.MemberEarnings WHERE MemberUserId = @memberUserId", new { memberUserId });
        return r is null ? new MemberBalances(0, 0, 0, 0, 0, 0, 0) : new MemberBalances(r.Dec("Pending"), r.Dec("Available"), r.Dec("Requested"), r.Dec("Paid"), r.Dec("OnHold"), r.Dec("Lifetime"), r.Dec("Commission"));
    }

    public async Task<int> RequestPayoutAsync(int memberUserId, string idempotencyKey, string? note)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 64) throw new BusinessException("Refresh the page and try again.");
        var existing = await _db.ScalarAsync<int?>("SELECT PayoutId FROM dbo.MemberPayouts WHERE IdempotencyKey = @k AND MemberUserId = @memberUserId", new { k = idempotencyKey, memberUserId });
        if (existing is { } e) return e;
        var acct = await _db.QuerySingleAsync("SELECT TOP 1 AccountId, ActiveFromUtc FROM dbo.MemberPayoutAccounts WHERE UserId = @memberUserId AND IsDeleted = 0 AND IsDefault = 1 ORDER BY AccountId DESC", new { memberUserId })
                   ?? throw new BusinessException("Add your bank account (IBAN) before requesting a payout.");
        var hold = _s.GetInt(SettingKeys.PayoutHoldDaysAfterIbanChange, 7);
        if (acct.Date("ActiveFromUtc").AddDays(hold) > DateTime.UtcNow) throw new BusinessException($"For your security, payouts are paused for {hold} days after a bank account change (until {_fmt.Date(acct.Date("ActiveFromUtc").AddDays(hold))}).");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.MemberPayouts WHERE MemberUserId = @memberUserId AND Status IN (N'Requested', N'Approved', N'Processing')", new { memberUserId }) > 0)
            throw new BusinessException("You already have a payout in progress.");
        return await _db.InTransactionAsync(async tx =>
        {
            var rows = await _db.QueryAsync("SELECT EarningId, NetAmount FROM dbo.MemberEarnings WITH (UPDLOCK) WHERE MemberUserId = @memberUserId AND Status = N'Available' AND NetAmount > 0", new { memberUserId }, tx);
            var amount = rows.Sum(r => r.Dec("NetAmount"));
            if (amount < _s.GetDec(SettingKeys.PayoutMin, 100)) throw new BusinessException($"The minimum payout is {_fmt.Money(_s.GetDec(SettingKeys.PayoutMin, 100))}. Your available balance is {_fmt.Money(amount)}.");
            if (amount > _s.GetDec(SettingKeys.PayoutMax, 20000)) throw new BusinessException($"Payouts above {_fmt.Money(_s.GetDec(SettingKeys.PayoutMax, 20000))} need to be arranged with Rently finance. Contact support.");
            var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.MemberPayouts (MemberUserId, AccountId, Amount, Status, Note, IdempotencyKey) OUTPUT INSERTED.PayoutId
                                                 VALUES (@memberUserId, @acc, @amount, N'Requested', @note, @k)", new { memberUserId, acc = acct.Int("AccountId"), amount, note = Validation.Clean(note, 300), k = idempotencyKey }, tx);
            var args = new Dictionary<string, object?> { ["pid"] = id };
            await _db.ExecuteAsync($"UPDATE dbo.MemberEarnings SET Status = N'Requested', PayoutId = @pid, UpdatedUtc = SYSUTCDATETIME() WHERE EarningId IN ({Db.InList(rows.Select(r => r.Int("EarningId")), args, "e")})", args, tx);
            await _audit.LogAsync("Requested payout", "Payouts", "PO-" + id, null, _fmt.Money(amount), tx: tx);
            await _notify.NotifyAdminsAsync("payout.requested", D(("amount", _fmt.Money(amount)), ("payout_ref", "PO-" + id)), $"/admin/payouts/{id}", tx);
            return id;
        }, IsolationLevel.Serializable);
    }

    public async Task PayoutActionAsync(int payoutId, string action, string? reference, string? reason, Actor actor)
    {
        var p = await _db.QuerySingleAsync("SELECT * FROM dbo.MemberPayouts WHERE PayoutId = @payoutId", new { payoutId }) ?? throw new BusinessException("Payout not found.");
        var from = p.Str("Status");
        string to; string? earningStatus = null;
        switch (action)
        {
            case "approve" when from == "Requested": to = "Approved"; break;
            case "processing" when from == "Approved": to = "Processing"; break;
            case "complete" when from is "Approved" or "Processing":
                if (string.IsNullOrWhiteSpace(reference) || reference.Trim().Length < 4) throw new BusinessException("Enter the bank transfer reference.");
                to = "Completed"; earningStatus = "Paid"; break;
            case "reject" when from is "Requested" or "Approved":
            case "fail" when from is "Approved" or "Processing":
                if ((reason?.Trim().Length ?? 0) < 5) throw new BusinessException("Enter a reason.");
                to = action == "reject" ? "Rejected" : "Failed"; earningStatus = "Available"; break;
            default: throw new BusinessException($"A {from.ToLowerInvariant()} payout can't be changed this way.");
        }
        await _db.InTransactionAsync(async tx =>
        {
            var n = await _db.ExecuteAsync(@"UPDATE dbo.MemberPayouts SET Status = @to, BankReference = COALESCE(@reference, BankReference), DecisionReason = COALESCE(@reason, DecisionReason),
                                             ApprovedUtc = CASE WHEN @to = N'Approved' THEN SYSUTCDATETIME() ELSE ApprovedUtc END, ApprovedBy = CASE WHEN @to = N'Approved' THEN @by ELSE ApprovedBy END,
                                             CompletedUtc = CASE WHEN @to = N'Completed' THEN SYSUTCDATETIME() ELSE CompletedUtc END WHERE PayoutId = @payoutId AND Status = @from",
                new { payoutId, to, from, reference = Validation.Clean(reference, 60) is { Length: > 0 } rf ? rf : null, reason = Validation.Clean(reason, 600) is { Length: > 0 } rs ? rs : null, by = actor.Id }, tx);
            if (n != 1) throw new BusinessException("The payout was changed by someone else. Refresh and try again.");
            if (earningStatus == "Paid") await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Status = N'Paid', UpdatedUtc = SYSUTCDATETIME() WHERE PayoutId = @payoutId", new { payoutId }, tx);
            if (earningStatus == "Available") await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Status = N'Available', PayoutId = NULL, UpdatedUtc = SYSUTCDATETIME() WHERE PayoutId = @payoutId", new { payoutId }, tx);
            await _audit.LogAsync("Payout " + to.ToLowerInvariant(), "Payouts", "PO-" + payoutId, from, to + (reference is null ? "" : " ref " + reference), tx: tx);
            var ev = to switch { "Completed" => "payout.completed", "Rejected" or "Failed" => "payout.failed", _ => "payout.updated" };
            await _notify.NotifyUserAsync(p.Int("MemberUserId"), ev, "Member", D(("payout_ref", "PO-" + payoutId), ("amount", _fmt.Money(p.Dec("Amount"))), ("status", to), ("reason", reason), ("reference", reference)), $"/member/payouts", tx);
        });
    }

    public async Task AddCommissionRateAsync(decimal rate, DateTime effectiveFromUtc, string note, Actor actor)
    {
        if (rate < 0 || rate > 50) throw new BusinessException("Commission must be between 0% and 50%.");
        if (effectiveFromUtc < DateTime.UtcNow.AddMinutes(-5)) throw new BusinessException("The new rate can't start in the past. Existing bookings keep their stored rate.");
        if ((note?.Trim().Length ?? 0) < 5) throw new BusinessException("Add a short note explaining the change.");
        var old = _s.CurrentCommissionRate();
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.CommissionRates SET EffectiveToUtc = @from WHERE EffectiveToUtc IS NULL OR EffectiveToUtc > @from", new { from = effectiveFromUtc }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.CommissionRates (Rate, EffectiveFromUtc, Note, CreatedBy) VALUES (@rate, @from, @note, @by)", new { rate, from = effectiveFromUtc, note = note!.Trim(), by = actor.Name }, tx);
            await _audit.LogAsync("Changed commission rate", "Commissions", "Commission", _fmt.Percent(old), $"{_fmt.Percent(rate)} from {_fmt.DateTime(effectiveFromUtc)}", tx: tx);
        });
        await _s.LoadAsync();
    }

    public async Task AdjustEarningAsync(int earningId, decimal amount, string reason, Actor actor)
    {
        if (amount == 0) throw new BusinessException("Enter an amount.");
        if ((reason?.Trim().Length ?? 0) < 10) throw new BusinessException("Explain the adjustment in at least 10 characters.");
        var e = await _db.QuerySingleAsync("SELECT * FROM dbo.MemberEarnings WHERE EarningId = @earningId", new { earningId }) ?? throw new BusinessException("Earning not found.");
        if (e.Str("Status") is "Paid" or "Requested" or "Cancelled") throw new BusinessException("Only pending, on-hold or available earnings can be adjusted.");
        if (e.Dec("NetAmount") + amount < 0) throw new BusinessException("The adjustment would make the earning negative.");
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.MemberEarnings SET Adjustments = Adjustments + @amount, UpdatedUtc = SYSUTCDATETIME() WHERE EarningId = @earningId", new { earningId, amount }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.FinancialAdjustments (Kind, BookingId, MemberUserId, Amount, Reason, ActorType, ActorId) VALUES (N'Earning adjustment', @b, @m, @amount, @reason, @t, @id)",
                new { b = e.Int("BookingId"), m = e.Int("MemberUserId"), amount, reason = reason!.Trim(), t = actor.Type, id = actor.Id }, tx);
            await _audit.LogAsync("Adjusted member earning", "Earnings", "E-" + earningId, _fmt.Money(e.Dec("NetAmount")), _fmt.Money(e.Dec("NetAmount") + amount) + " – " + reason, tx: tx);
        });
    }
}
