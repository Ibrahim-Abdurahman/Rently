using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Services;

namespace Rently.Areas.Customer;

[Route("customer")]
public sealed class DashboardController : CustomerBaseController
{
    private readonly IDb _db;
    public DashboardController(IDb db) { _db = db; }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var uid = UserId;
        var user = await _db.QuerySingleAsync("SELECT UserId, FullName, Email, EmailVerified, MobileVerified, IdentityVerified, IsMember, Status FROM dbo.Users WHERE UserId = @uid", new { uid });
        if (user is null) return NotFound();
        var k = await _db.QuerySingleAsync(@"SELECT
            (SELECT COUNT(1) FROM dbo.Bookings WHERE RenterUserId = @uid AND Status IN (N'Pending Owner Approval', N'Confirmed', N'Ready for Pickup')) AS Pickups,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE RenterUserId = @uid AND Status IN (N'Active Rental', N'Extension Requested', N'Return Due', N'Overdue')) AS Active,
            (SELECT COALESCE(SUM(d.Amount - d.ReleasedAmount - d.DeductedAmount), 0) FROM dbo.SecurityDeposits d JOIN dbo.Bookings b ON b.BookingId = d.BookingId
               WHERE b.RenterUserId = @uid AND d.Status IN (N'Held', N'Refundable', N'Disputed')) AS Deposits,
            (SELECT COUNT(1) FROM dbo.Messages m JOIN dbo.Conversations c ON c.ConversationId = m.ConversationId
               WHERE (c.RenterUserId = @uid OR c.OwnerUserId = @uid) AND m.ReadUtc IS NULL AND m.IsRemoved = 0 AND (m.SenderUserId IS NULL OR m.SenderUserId <> @uid)) AS Unread,
            (SELECT COUNT(1) FROM dbo.UserDocuments WHERE UserId = @uid AND Status = N'Under Review' AND IsDeleted = 0) AS PendingDocs", new { uid });
        var next = await _db.QuerySingleAsync(@"SELECT TOP 1 b.BookingId, b.BookingRef, b.Status, b.StartUtc, b.EndUtc, b.PickupPublicArea, l.Name AS Item, img.Img, img.ImgPath
            FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
            OUTER APPLY (SELECT TOP 1 i.FileId AS Img, i.StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY i.SortOrder) img
            WHERE b.RenterUserId = @uid AND b.Status IN (N'Pending Owner Approval', N'Confirmed', N'Ready for Pickup', N'Active Rental', N'Extension Requested', N'Return Due', N'Overdue')
            ORDER BY CASE WHEN b.Status IN (N'Overdue', N'Return Due') THEN 0 ELSE 1 END, b.StartUtc", new { uid });
        var notes = await _db.QueryAsync("SELECT TOP 5 NotificationId, Title, Body, Link, IsRead, CreatedUtc FROM dbo.Notifications WHERE UserId = @uid AND IsDeleted = 0 ORDER BY NotificationId DESC", new { uid });
        var app = await _db.QuerySingleAsync("SELECT TOP 1 Status, SubmittedUtc FROM dbo.MemberApplications WHERE UserId = @uid ORDER BY ApplicationId DESC", new { uid });
        ViewData["Title"] = "Dashboard";
        return View(new DashboardVm
        {
            User = user, UpcomingPickups = k?.Int("Pickups") ?? 0, ActiveRentals = k?.Int("Active") ?? 0, DepositsHeld = k?.Dec("Deposits") ?? 0,
            UnreadMessages = k?.Int("Unread") ?? 0, NextBooking = next, HasVerifiedId = user.Bool("IdentityVerified"), HasPendingDocument = (k?.Int("PendingDocs") ?? 0) > 0,
            Notifications = notes, Application = app,
        });
    }
}

[Route("customer")]
public sealed class BookingsController : CustomerBaseController
{
    private readonly IDb _db;
    private readonly IBookingService _bookings;
    private readonly IPaymentService _payments;
    private readonly IDisputeService _disputes;
    private readonly ICommunityService _community;
    private readonly IPdfService _pdf;
    private readonly IFileStorage _files;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly Fmt _fmt;

    public BookingsController(IDb db, IBookingService bookings, IPaymentService payments, IDisputeService disputes, ICommunityService community, IPdfService pdf,
        IFileStorage files, IAuditService audit, INotificationService notify, Fmt fmt)
    { _db = db; _bookings = bookings; _payments = payments; _disputes = disputes; _community = community; _pdf = pdf; _files = files; _audit = audit; _notify = notify; _fmt = fmt; }

    [HttpGet("bookings")]
    public Task<IActionResult> Index()
    {
        ViewData["Title"] = "My bookings";
        return ListPage(CustomerLists.Bookings(UserId), "Index", null, "My bookings");
    }

    private Task<Row?> Own(int id) => _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName, l.PublicRef, l.ListingId AS LId, l.OwnerUserId AS ListingOwner, img.Img, img.ImgPath,
            COALESCE(mp.DisplayName, N'Rently') AS OwnerName, rl.Name AS RentlyLocationName, rl.Phone AS RentlyPhone
            FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
            OUTER APPLY (SELECT TOP 1 i.FileId AS Img, i.StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY i.SortOrder) img
            LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = b.RentlyLocationId
            WHERE b.BookingId = @id AND b.RenterUserId = @uid", new { id, uid = UserId });

    [HttpGet("bookings/{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var b = await Own(id);
        if (b is null) return NotFound();
        var args = new { id };
        var disputes = await _db.QueryAsync("SELECT DisputeId, DisputeRef, DisputeType, ClaimAmount, Description, Status, RaisedByType, CreatedUtc, DecisionDueUtc FROM dbo.Disputes WHERE BookingId = @id ORDER BY DisputeId DESC", args);
        var evidence = disputes.Count == 0 ? new List<Row>() : await _db.QueryAsync(@"SELECT e.DisputeId, e.FileId, e.Note, e.ByType, e.ByName, e.CreatedUtc, f.OriginalName, f.ContentType
            FROM dbo.DisputeEvidence e JOIN dbo.Disputes d ON d.DisputeId = e.DisputeId LEFT JOIN dbo.StoredFiles f ON f.FileId = e.FileId WHERE d.BookingId = @id ORDER BY e.EvidenceId", args);
        var resolutions = disputes.Count == 0 ? new List<Row>() : await _db.QueryAsync("SELECT r.DisputeId, r.Decision, r.DeductAmount, r.Reason FROM dbo.DisputeResolutions r JOIN dbo.Disputes d ON d.DisputeId = r.DisputeId WHERE d.BookingId = @id", args);
        foreach (var d in disputes)
        {
            var r = resolutions.FirstOrDefault(x => x.Int("DisputeId") == d.Int("DisputeId"));
            if (r is not null) { d["Decision"] = r.Str("Decision"); d["DecisionReason"] = r.Str("Reason"); d["DeductAmount"] = r.Dec("DeductAmount"); }
        }
        Rently.Services.Pricing.RefundSplit? preview = null;
        if (BookingStatus.IsCancellable(b.Str("Status"))) preview = await _bookings.PreviewCancellationAsync(id, false);
        var vm = new BookingDetailVm
        {
            Booking = b,
            History = await _db.QueryAsync("SELECT FromStatus, ToStatus, ActorType, ActorName, Reason, CreatedUtc FROM dbo.BookingStatusHistory WHERE BookingId = @id ORDER BY Id", args),
            Payments = await _db.QueryAsync("SELECT PaymentRef, Purpose, Provider, Mode, Amount, DepositPortion, Currency, ChargeCurrency, ChargeAmount, Status, Method, CardLast4, PaidUtc, CreatedUtc FROM dbo.Payments WHERE BookingId = @id ORDER BY PaymentId", args),
            Refunds = await _db.QueryAsync("SELECT RefundRef, Kind, Amount, Status, Reason, CreatedUtc, CompletedUtc FROM dbo.Refunds WHERE BookingId = @id ORDER BY RefundId", args),
            Deposit = await _db.QuerySingleAsync("SELECT * FROM dbo.SecurityDeposits WHERE BookingId = @id", args),
            Extensions = await _db.QueryAsync("SELECT ExtensionId, OldEndUtc, RequestedEndUtc, ExtraDays, ExtraAmount, VatAmount, Status, Message, DecisionReason, RequestedUtc FROM dbo.BookingExtensions WHERE BookingId = @id ORDER BY ExtensionId DESC", args),
            Disputes = disputes,
            Evidence = evidence,
            Handovers = await _db.QueryAsync("SELECT Stage, Party, ActorName, ConfirmedUtc, Condition, Notes FROM dbo.BookingHandoverRecords WHERE BookingId = @id ORDER BY RecordId", args),
            Cases = await _db.QueryAsync("SELECT CaseRef, IssueType, Status, CreatedUtc, Resolution FROM dbo.SupportCases WHERE BookingId = @id AND FromUserId = @uid ORDER BY CaseId DESC", new { id, uid = UserId }),
            MyReview = await _db.QuerySingleAsync("SELECT ReviewId, ItemRating, Headline, Status, CreatedUtc FROM dbo.Reviews WHERE BookingId = @id AND AuthorUserId = @uid AND Direction = N'RenterToOwner'", new { id, uid = UserId }),
            CancelPreview = preview,
            Charges = await _db.QueryAsync("SELECT TermsJson FROM dbo.BookingTermsSnapshots WHERE BookingId = @id", args),
        };
        ViewData["Title"] = "Booking " + b.Str("BookingRef");
        return View(vm);
    }

    [HttpGet("bookings/{id:int}/qr")]
    public async Task<IActionResult> Qr(int id)
    {
        var b = await Own(id);
        if (b is null) return NotFound();
        return File(_pdf.QrPng($"RENTLY|{b.Str("BookingRef")}|{id}"), "image/png");
    }

    [HttpGet("bookings/{id:int}/receipt")]
    public async Task<IActionResult> Receipt(int id)
    {
        var b = await Own(id);
        if (b is null) return NotFound(); // not this customer's booking: don't leak existence via a redirect loop
        var pdf = await _pdf.BookingReceiptAsync(id, renterId: UserId, ownerId: null);
        if (pdf is null) { FlashError("A receipt is available once the booking has been paid."); return LocalRedirect($"/customer/bookings/{id}"); }
        return File(pdf, "application/pdf", $"receipt-{b.Str("BookingRef")}.pdf");
    }

    [HttpPost("bookings/{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id, string? reason, string? details)
    {
        var text = string.IsNullOrWhiteSpace(details) ? reason : reason + ": " + details.Trim();
        return await Try(() => _bookings.CancelAsync(id, CurrentActor, Validation.Clean(text, 600), false, restrictToRenter: UserId),
            "Your booking has been cancelled. Any refund is on its way.", $"/customer/bookings/{id}");
    }

    [HttpPost("bookings/{id:int}/pickup")]
    public async Task<IActionResult> ConfirmPickup(int id, string? condition, string? notes)
    {
        if (await Own(id) is null) return NotFound();
        if (condition is not null && !CustomerLists.Conditions.Contains(condition)) condition = null;
        return await Try(() => _bookings.ConfirmHandoverAsync(id, "Pickup", "Renter", CurrentActor, condition, notes, null, null),
            "Pickup confirmed. The rental starts once the owner has confirmed too.", $"/customer/bookings/{id}");
    }

    [HttpPost("bookings/{id:int}/return")]
    public async Task<IActionResult> ConfirmReturn(int id, string? condition, string? notes)
    {
        if (await Own(id) is null) return NotFound();
        if (condition is not null && !CustomerLists.Conditions.Contains(condition)) condition = null;
        return await Try(() => _bookings.ConfirmHandoverAsync(id, "Return", "Renter", CurrentActor, condition, notes, null, null),
            "Thanks – we've recorded that you returned the item. The owner confirms receipt to complete the rental.", $"/customer/bookings/{id}");
    }

    [HttpPost("bookings/{id:int}/extend")]
    public async Task<IActionResult> Extend(int id, string? newEnd, string? message)
    {
        if (!DateTime.TryParseExact(newEnd, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
        {
            FlashError("Choose a new return date and time.");
            return LocalRedirect($"/customer/bookings/{id}");
        }
        return await Try(() => _bookings.RequestExtensionAsync(id, UserId, end, message),
            "Extension requested. You'll be asked to pay once it's approved.", $"/customer/bookings/{id}");
    }

    [HttpPost("bookings/{id:int}/reschedule")]
    public async Task<IActionResult> Reschedule(int id, string? newStart)
    {
        if (!DateTime.TryParseExact(newStart, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
        {
            FlashError("Choose a new pickup date and time.");
            return LocalRedirect($"/customer/bookings/{id}");
        }
        return await Try(() => _bookings.RescheduleAsync(id, start, CurrentActor, restrictToRenter: UserId),
            "Your booking has been moved. The owner has been notified of the new dates.", $"/customer/bookings/{id}");
    }

    [HttpPost("extensions/{extensionId:int}/pay")]
    public async Task<IActionResult> PayExtension(int extensionId)
    {
        var bookingId = await _db.ScalarAsync<int?>("SELECT e.BookingId FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId WHERE e.ExtensionId = @extensionId AND b.RenterUserId = @uid",
            new { extensionId, uid = UserId });
        if (bookingId is null) return NotFound();
        try
        {
            var start = await _payments.StartExtensionCheckoutAsync(extensionId, UserId);
            // Only our sandbox page or Stripe Checkout are valid destinations (same rule as CheckoutController.SafeRedirect).
            if (Rently.Security.HtmlSanitizer.IsLocalUrl(start.RedirectUrl)) return LocalRedirect(start.RedirectUrl);
            if (Uri.TryCreate(start.RedirectUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "checkout.stripe.com") return Redirect(start.RedirectUrl);
            FlashError("The payment page could not be opened. Please try again.");
            return LocalRedirect($"/customer/bookings/{bookingId}");
        }
        catch (BusinessException ex) { FlashError(ex.Message); return LocalRedirect($"/customer/bookings/{bookingId}"); }
    }

    [HttpPost("bookings/{id:int}/issue")]
    public async Task<IActionResult> ReportIssue(int id, string? issueType, string? urgency, string? description)
    {
        var b = await Own(id);
        if (b is null) return NotFound();
        var redirect = $"/customer/bookings/{id}";
        if (issueType is null || !CustomerLists.IssueTypes.Contains(issueType)) { FlashError("Choose what the issue is about."); return LocalRedirect(redirect); }
        if (!CustomerLists.IssueTypesFor(b).Contains(issueType)) { FlashError("Pickup and item problems can be reported from 12 hours before pickup."); return LocalRedirect(redirect); }
        var desc = Validation.Clean(description, 2000);
        if (desc.Length < 20) { FlashError("Describe the issue in at least 20 characters."); return LocalRedirect(redirect); }
        var urg = urgency is "Low" or "Normal" or "High" ? urgency : "Normal";
        var kind = b.Str("Status") is BookingStatus.Confirmed or BookingStatus.ReadyForPickup ? "Pickup issue" : "Issue";
        var files = Request.Form.Files.Where(f => f.Length > 0).Take(5).ToList();
        try
        {
            var caseId = await _db.InTransactionAsync(async tx =>
            {
                var cid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.SupportCases (BookingId, FromUserId, AgainstUserId, Kind, IssueType, Urgency, Description)
                    OUTPUT INSERTED.CaseId VALUES (@id, @uid, @against, @kind, @issueType, @urg, @desc)",
                    new { id, uid = UserId, against = b.IntOrNull("OwnerUserId"), kind, issueType, urg, desc }, tx);
                foreach (var f in files)
                {
                    var sf = await _files.SaveAsync(f, "case", true, UserId, null, allowPdf: true, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.SupportCaseFiles (CaseId, FileId) VALUES (@cid, @fid)", new { cid, fid = sf.FileId }, tx);
                }
                await _audit.LogAsync("Reported an issue", "Bookings", b.Str("BookingRef"), null, issueType, tx: tx);
                await _notify.NotifyAdminsAsync("case.opened", new Dictionary<string, string?> { ["booking_ref"] = b.Str("BookingRef"), ["case_ref"] = "CS-" + cid, ["type"] = issueType, ["urgency"] = urg }, $"/admin/cases/{cid}", tx);
                return cid;
            });
            Flash($"Thanks – case CS-{caseId} is open. Our team will get back to you.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return LocalRedirect(redirect);
    }

    [HttpPost("bookings/{id:int}/claim")]
    public async Task<IActionResult> OpenClaim(int id, string? disputeType, decimal claimAmount, string? description)
    {
        if (await Own(id) is null) return NotFound();
        return await Try(() => _disputes.OpenAsync(id, "Renter", UserId, User.Identity?.Name ?? "Renter", disputeType ?? "", claimAmount, description ?? "", Request.Form.Files),
            "Your claim is open. Rently will review it and both sides can add evidence.", $"/customer/bookings/{id}");
    }

    [HttpPost("claims/{disputeId:int}/evidence")]
    public async Task<IActionResult> AddEvidence(int disputeId, string? note)
    {
        var bookingId = await _db.ScalarAsync<int?>("SELECT d.BookingId FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId WHERE d.DisputeId = @disputeId AND b.RenterUserId = @uid",
            new { disputeId, uid = UserId });
        if (bookingId is null) return NotFound();
        return await Try(() => _disputes.AddEvidenceAsync(disputeId, CurrentActor, "Renter", UserId, note, Request.Form.Files),
            "Evidence added to the claim.", $"/customer/bookings/{bookingId}");
    }

    [HttpPost("bookings/{id:int}/review")]
    public async Task<IActionResult> Review(int id, int itemRating, int? serviceRating, string? headline, string? body)
    {
        if (await Own(id) is null) return NotFound();
        return await Try(() => _community.CreateReviewAsync(id, UserId, "RenterToOwner", itemRating, serviceRating, headline ?? "", body ?? ""),
            "Thanks for your review!", $"/customer/bookings/{id}");
    }
}
