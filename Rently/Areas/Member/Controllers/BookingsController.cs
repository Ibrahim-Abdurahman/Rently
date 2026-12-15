using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Member;

public sealed class MemberBookingPage
{
    public required Row Booking { get; init; }
    public List<Row> History { get; init; } = new();
    public List<Row> Handovers { get; init; } = new();
    public List<Row> Conditions { get; init; } = new();
    public List<Row> Extensions { get; init; } = new();
    public List<Row> Disputes { get; init; } = new();
    public List<Row> Evidence { get; init; } = new();
    public Row? Deposit { get; init; }
    public Row? Earning { get; init; }
    public Row? MyReview { get; init; }
    public Row? RenterReview { get; init; }
    public int? ConversationId { get; init; }
    public bool Suspended { get; init; }
}

[Route("member")]
public sealed class BookingsController : MemberBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IBookingService _bookings;
    private readonly IDisputeService _disputes;
    private readonly ICommunityService _community;
    private readonly IPdfService _pdf;

    public BookingsController(IDb db, ISettingsService s, IBookingService bookings, IDisputeService disputes, ICommunityService community, IPdfService pdf)
    { _db = db; _s = s; _bookings = bookings; _disputes = disputes; _community = community; _pdf = pdf; }

    private const string Bucket = @"CASE
        WHEN b.Status = N'Pending Owner Approval' THEN N'Requests'
        WHEN b.Status IN (N'Confirmed', N'Ready for Pickup') AND b.StartUtc < DATEADD(HOUR, 24, SYSUTCDATETIME()) THEN N'PickupSoon'
        WHEN b.Status IN (N'Confirmed', N'Ready for Pickup', N'Cancellation Requested') THEN N'Upcoming'
        WHEN b.Status IN (N'Return Due', N'Overdue') THEN N'ReturnSoon'
        WHEN b.Status IN (N'Active Rental', N'Extension Requested', N'Collected') THEN N'Active'
        WHEN b.Status IN (N'Returned', N'Completed', N'Disputed') THEN N'Past'
        ELSE N'Cancelled' END";

    private ListDef Def() => new()
    {
        Name = "My bookings",
        Select = $@"SELECT b.BookingId, b.BookingRef, l.Name AS ListingName, LEFT(u.FullName, CHARINDEX(N' ', u.FullName + N' ') - 1) AS Renter, b.StartUtc, b.EndUtc, b.Days,
                    b.MemberEarningAmount, b.Status, b.CreatedUtc, {Bucket} AS Bucket, img.Img, img.ImgPath
                    FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                    OUTER APPLY (SELECT TOP 1 FileId AS Img, StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img",
        Where = "b.OwnerUserId = @uid AND b.Status <> N'Pending Payment'",
        BaseArgs = new() { ["uid"] = UserId },
        Columns = new[]
        {
            new Col("BookingRef", "Booking"),
            new Col("ListingName", "Item", ColKind.Item, ImageKey: "Img"),
            new Col("Renter", "Renter"),
            new Col("StartUtc", "Pickup", ColKind.DateTime),
            new Col("EndUtc", "Return", ColKind.DateTime),
            new Col("Days", "Days", ColKind.Number),
            new Col("MemberEarningAmount", "Your earning", ColKind.Money),
            new Col("Status", "Status", ColKind.Status),
        },
        SearchSql = new[] { "b.BookingRef", "l.Name", "u.FullName" },
        StatusSql = "Bucket",
        Tabs = new[]
        {
            new StatusTab("all", "All", Array.Empty<string>()),
            new StatusTab("requests", "Requests", new[] { "Requests" }),
            new StatusTab("handover", "Handovers", new[] { "PickupSoon", "ReturnSoon" }),
            new StatusTab("upcoming", "Upcoming", new[] { "Upcoming", "PickupSoon" }),
            new StatusTab("active", "Active", new[] { "Active", "ReturnSoon" }),
            new StatusTab("past", "Past", new[] { "Past" }),
            new StatusTab("cancelled", "Cancelled", new[] { "Cancelled" }),
        },
        DefaultSort = "x.StartUtc DESC",
        DateSql = "b.StartUtc",
    };

    [HttpGet("bookings")]
    public Task<IActionResult> Index() => ListPage(Def(), "Index", null, "My bookings");

    private async Task<Row?> Own(int id) =>
        await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName, l.PublicRef, u.FullName AS RenterName, u.IdentityVerified, u.ProfileFileId AS RenterPhoto, u.CreatedUtc AS RenterSince,
            (SELECT COUNT(1) FROM dbo.Bookings x WHERE x.RenterUserId = b.RenterUserId AND x.Status = N'Completed') AS RenterCompleted,
            img.Img, img.ImgPath FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
            OUTER APPLY (SELECT TOP 1 FileId AS Img, StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img
            WHERE b.BookingId = @id AND b.OwnerUserId = @uid", new { id, uid = UserId });

    [HttpGet("bookings/{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var b = await Own(id);
        if (b is null || b.Str("Status") == BookingStatus.PendingPayment) return NotFound();
        var uid = UserId;
        var model = new MemberBookingPage
        {
            Booking = b,
            History = await _db.QueryAsync("SELECT FromStatus, ToStatus, ActorType, ActorName, Reason, CreatedUtc FROM dbo.BookingStatusHistory WHERE BookingId = @id ORDER BY Id", new { id }),
            Handovers = await _db.QueryAsync("SELECT Stage, Party, ActorName, ConfirmedUtc, Condition, IdCheck, Accessories, Notes FROM dbo.BookingHandoverRecords WHERE BookingId = @id ORDER BY ConfirmedUtc", new { id }),
            Conditions = await _db.QueryAsync("SELECT Stage, Condition, Notes, ByType, CreatedUtc FROM dbo.BookingConditionReports WHERE BookingId = @id ORDER BY ReportId", new { id }),
            Extensions = await _db.QueryAsync("SELECT ExtensionId, RequestedEndUtc, ExtraDays, ExtraAmount, CommissionAmount, Status, Message, DecisionReason, RequestedUtc FROM dbo.BookingExtensions WHERE BookingId = @id ORDER BY ExtensionId DESC", new { id }),
            Disputes = await _db.QueryAsync(@"SELECT d.DisputeId, d.DisputeRef, d.DisputeType, d.ClaimAmount, d.Description, d.Status, d.RaisedByType, d.DecisionDueUtc, d.CreatedUtc, r.Decision, r.DeductAmount, r.Reason AS DecisionReason
                FROM dbo.Disputes d LEFT JOIN dbo.DisputeResolutions r ON r.DisputeId = d.DisputeId WHERE d.BookingId = @id ORDER BY d.DisputeId DESC", new { id }),
            Evidence = await _db.QueryAsync("SELECT e.DisputeId, e.FileId, e.Note, e.ByType, e.ByName, e.CreatedUtc FROM dbo.DisputeEvidence e JOIN dbo.Disputes d ON d.DisputeId = e.DisputeId WHERE d.BookingId = @id ORDER BY e.EvidenceId", new { id }),
            Deposit = await _db.QuerySingleAsync("SELECT Amount, Status, DeductedAmount, ReleasedAmount, ReleaseDueUtc FROM dbo.SecurityDeposits WHERE BookingId = @id", new { id }),
            Earning = await _db.QuerySingleAsync("SELECT RentalAmount, CommissionRate, CommissionAmount, Adjustments, NetAmount, Status, AvailableFromUtc FROM dbo.MemberEarnings WHERE BookingId = @id AND MemberUserId = @uid", new { id, uid }),
            MyReview = await _db.QuerySingleAsync("SELECT ItemRating, Headline, Body, CreatedUtc FROM dbo.Reviews WHERE BookingId = @id AND Direction = N'OwnerToRenter'", new { id }),
            RenterReview = await _db.QuerySingleAsync("SELECT ReviewId, ItemRating, ServiceRating, Headline, Body, CreatedUtc, Status FROM dbo.Reviews WHERE BookingId = @id AND Direction = N'RenterToOwner'", new { id }),
            ConversationId = await _db.ScalarAsync<int?>("SELECT TOP 1 ConversationId FROM dbo.Conversations WHERE BookingId = @id AND OwnerUserId = @uid ORDER BY ConversationId", new { id, uid }),
            Suspended = await MemberSupport.ProfileStatusAsync(_db, uid) != "Approved",
        };
        ViewData["Title"] = b.Str("BookingRef");
        return View(model);
    }

    private Task<IActionResult> Act(int id, Func<Task> work, string success) => Try(work, success, $"/member/bookings/{id}");

    private async Task EnsureActive()
    {
        if (await MemberSupport.ProfileStatusAsync(_db, UserId) != "Approved") throw new BusinessException("Your member account is suspended, so you can't accept or start new bookings.");
    }

    [HttpPost("bookings/{id:int}/approve")]
    public Task<IActionResult> Approve(int id) => Act(id, async () => { await EnsureActive(); await _bookings.OwnerDecisionAsync(id, true, null, CurrentActor, UserId); }, "Request accepted. The renter has been notified.");

    [HttpPost("bookings/{id:int}/decline")]
    public Task<IActionResult> Decline(int id, string? reason) => Act(id, () => _bookings.OwnerDecisionAsync(id, false, reason, CurrentActor, UserId), "Request declined. The renter gets a full refund.");

    [HttpPost("bookings/{id:int}/ready")]
    public Task<IActionResult> Ready(int id) => Act(id, () => _bookings.MarkReadyAsync(id, CurrentActor, UserId), "Marked as ready for pickup.");

    [HttpPost("bookings/{id:int}/pickup")]
    public async Task<IActionResult> Pickup(int id, string? idCheck, string? condition, string? accessories, string? notes)
    {
        if (await Own(id) is null) return NotFound();
        if (idCheck is not ("ID checked" or "Emirates ID checked" or "Passport checked")) { FlashError("Confirm that you checked the renter's ID."); return Redirect($"/member/bookings/{id}"); }
        return await Act(id, () => _bookings.ConfirmHandoverAsync(id, "Pickup", "Owner", CurrentActor, MemberSupport.Cut(condition, 60), notes, accessories, idCheck), "Handover confirmed.");
    }

    [HttpPost("bookings/{id:int}/return")]
    public async Task<IActionResult> Return(int id, string? condition, string? notes)
    {
        if (await Own(id) is null) return NotFound();
        if (!MemberSupport.ReturnConditions.Contains(condition)) { FlashError("Choose the condition the item came back in."); return Redirect($"/member/bookings/{id}"); }
        if (condition is "Damaged" or "Missing parts" && (notes?.Trim().Length ?? 0) < 10) { FlashError("Describe the damage or missing parts (at least 10 characters). You can then open a claim."); return Redirect($"/member/bookings/{id}"); }
        return await Act(id, () => _bookings.ConfirmHandoverAsync(id, "Return", "Owner", CurrentActor, condition, notes, null, null),
            condition is "Damaged" or "Missing parts" ? "Return recorded. Open a claim below within the claim window to request a deduction from the deposit." : "Return confirmed. Thanks!");
    }

    [HttpPost("bookings/{id:int}/cancel")]
    public Task<IActionResult> Cancel(int id, string? reason) =>
        Act(id, () => _bookings.CancelAsync(id, CurrentActor, reason ?? "", true, null, UserId), "Booking cancelled. The renter receives a full refund.");

    [HttpPost("bookings/{id:int}/claim")]
    public Task<IActionResult> Claim(int id, string? disputeType, decimal? claimAmount, string? description) =>
        Act(id, async () => { await _disputes.OpenAsync(id, "Owner", UserId, User.DisplayName(), disputeType ?? "", claimAmount ?? 0, description ?? "", Request.Form.Files); }, "Claim opened. Rently will review it and keep the deposit on hold meanwhile.");

    [HttpPost("bookings/{id:int}/claims/{disputeId:int}/evidence")]
    public async Task<IActionResult> Evidence(int id, int disputeId, string? note)
    {
        if (await Own(id) is null) return NotFound();
        var ok = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Disputes WHERE DisputeId = @disputeId AND BookingId = @id", new { disputeId, id });
        if (ok == 0) return NotFound();
        return await Act(id, () => _disputes.AddEvidenceAsync(disputeId, CurrentActor, "Owner", UserId, note, Request.Form.Files), "Evidence added.");
    }

    [HttpPost("bookings/{id:int}/review")]
    public Task<IActionResult> Review(int id, int rating, string? headline, string? body) =>
        Act(id, () => _community.CreateReviewAsync(id, UserId, "OwnerToRenter", rating, null, headline ?? "", body ?? ""), "Thanks for reviewing the renter.");

    [HttpPost("bookings/{id:int}/message")]
    public async Task<IActionResult> Message(int id)
    {
        var b = await Own(id);
        if (b is null || b.Str("Status") == BookingStatus.PendingPayment) return NotFound();
        var uid = UserId;
        var conv = await _db.ScalarAsync<int?>("SELECT TOP 1 ConversationId FROM dbo.Conversations WHERE BookingId = @id AND OwnerUserId = @uid ORDER BY ConversationId", new { id, uid })
            ?? await _db.ScalarAsync<int>(@"INSERT INTO dbo.Conversations (BookingId, ListingId, RenterUserId, OwnerUserId, IsRentlyOwner) OUTPUT INSERTED.ConversationId VALUES (@id, @lid, @renter, @uid, 0)",
                new { id, lid = b.Int("ListingId"), renter = b.Int("RenterUserId"), uid });
        return Redirect($"/member/messages/{conv}");
    }

    [HttpGet("bookings/{id:int}/receipt")]
    public async Task<IActionResult> Receipt(int id)
    {
        var pdf = await _pdf.BookingReceiptAsync(id, null, UserId);
        if (pdf is null) return NotFound();
        return File(pdf, "application/pdf", $"booking-{id}.pdf");
    }

    // ---- Extensions ----
    [HttpGet("extensions")]
    public async Task<IActionResult> Extensions()
    {
        var rows = await _db.QueryAsync(@"SELECT e.ExtensionId, e.BookingId, e.OldEndUtc, e.RequestedEndUtc, e.ExtraDays, e.ExtraAmount, e.CommissionAmount, e.Status, e.Message, e.DecisionReason, e.RequestedUtc,
            b.BookingRef, l.Name AS ListingName, u.FullName AS RenterName FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
            JOIN dbo.Users u ON u.UserId = b.RenterUserId WHERE b.OwnerUserId = @uid ORDER BY CASE WHEN e.Status = N'Pending' THEN 0 ELSE 1 END, e.RequestedUtc DESC", new { uid = UserId });
        ViewData["Title"] = "Extensions";
        return View(rows);
    }

    [HttpPost("extensions/{extId:int}/approve")]
    public Task<IActionResult> ApproveExtension(int extId) => Try(async () => { await EnsureActive(); await _bookings.DecideExtensionAsync(extId, true, null, CurrentActor, UserId); }, "Extension approved. The renter will pay to confirm it.", ExtensionReturnPath());

    [HttpPost("extensions/{extId:int}/decline")]
    public Task<IActionResult> DeclineExtension(int extId, string? reason) => Try(() => _bookings.DecideExtensionAsync(extId, false, reason, CurrentActor, UserId), "Extension declined.", ExtensionReturnPath());

    /// <summary>Extensions can be decided from the booking page or the extensions list; go back to whichever page the member used.</summary>
    private string ExtensionReturnPath()
    {
        var referer = Request.Headers.Referer.ToString();
        return Uri.TryCreate(referer, UriKind.Absolute, out var u) && u.Host == Request.Host.Host
               && System.Text.RegularExpressions.Regex.IsMatch(u.AbsolutePath, @"^/member/bookings/\d+$") ? u.AbsolutePath : "/member/extensions";
    }

    // ---- Claims ----
    [HttpGet("claims")]
    public async Task<IActionResult> Claims()
    {
        var rows = await _db.QueryAsync(@"SELECT d.DisputeId, d.DisputeRef, d.BookingId, d.DisputeType, d.ClaimAmount, d.Status, d.RaisedByType, d.DecisionDueUtc, d.CreatedUtc, b.BookingRef, l.Name AS ListingName,
            r.Decision, r.DeductAmount FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
            LEFT JOIN dbo.DisputeResolutions r ON r.DisputeId = d.DisputeId WHERE b.OwnerUserId = @uid ORDER BY d.DisputeId DESC", new { uid = UserId });
        ViewData["Title"] = "Claims";
        return View(rows);
    }
}
