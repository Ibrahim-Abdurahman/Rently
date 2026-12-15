using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Customer;

[Route("customer")]
public sealed class InboxController : CustomerBaseController
{
    private readonly IDb _db;
    private readonly ICommunityService _community;
    public InboxController(IDb db, ICommunityService community) { _db = db; _community = community; }

    // ---------------- Notifications ----------------
    [HttpGet("notifications")]
    public Task<IActionResult> Notifications()
    {
        ViewData["Title"] = "Notifications";
        return ListPage(CustomerLists.Notifications(UserId), "Notifications", null, "Notifications");
    }

    [HttpPost("notifications/{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id)
    {
        var link = await _db.ScalarAsync<string>("SELECT Link FROM dbo.Notifications WHERE NotificationId = @id AND UserId = @uid", new { id, uid = UserId });
        await _community.MarkNotificationsReadAsync(UserId, null, id);
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(link) ? link! : "/customer/notifications");
    }

    [HttpPost("notifications/read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        await _community.MarkNotificationsReadAsync(UserId, null, null);
        Flash("All notifications marked as read.");
        return LocalRedirect("/customer/notifications");
    }

    // ---------------- Messages ----------------
    private Task<List<Row>> ConversationsAsync() => _db.QueryAsync(@"SELECT TOP 200 c.ConversationId, c.Status, c.LastMessageUtc, c.RenterUserId, c.OwnerUserId, l.Name AS ListingName, b.BookingRef,
            CASE WHEN c.RenterUserId = @uid THEN COALESCE(mp.DisplayName, N'Rently') ELSE ru.FullName END AS OtherName,
            CASE WHEN c.RenterUserId = @uid THEN ou.ProfileFileId ELSE ru.ProfileFileId END AS OtherPhoto,
            CASE WHEN c.RenterUserId = @uid THEN N'Owner' ELSE N'Renter' END AS OtherRole,
            lm.Body AS LastBody, lm.IsRemoved AS LastRemoved,
            (SELECT COUNT(1) FROM dbo.Messages m WHERE m.ConversationId = c.ConversationId AND m.ReadUtc IS NULL AND m.IsRemoved = 0 AND (m.SenderUserId IS NULL OR m.SenderUserId <> @uid)) AS Unread
            FROM dbo.Conversations c JOIN dbo.Users ru ON ru.UserId = c.RenterUserId
            LEFT JOIN dbo.Users ou ON ou.UserId = c.OwnerUserId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = c.OwnerUserId
            LEFT JOIN dbo.Listings l ON l.ListingId = c.ListingId LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId
            OUTER APPLY (SELECT TOP 1 m.Body, m.IsRemoved FROM dbo.Messages m WHERE m.ConversationId = c.ConversationId ORDER BY m.MessageId DESC) lm
            WHERE c.RenterUserId = @uid OR c.OwnerUserId = @uid ORDER BY c.LastMessageUtc DESC", new { uid = UserId });

    [HttpGet("messages")]
    public async Task<IActionResult> Messages()
    {
        ViewData["Title"] = "Messages";
        return View("Messages", new MessagesVm { Conversations = await ConversationsAsync() });
    }

    [HttpGet("messages/{id:int}")]
    public async Task<IActionResult> Thread(int id)
    {
        var c = await _community.GetConversationForUserAsync(id, UserId);
        if (c is null) return NotFound();
        ViewData["Title"] = "Messages";
        return View("Messages", new MessagesVm { Conversations = await ConversationsAsync(), Conversation = c, Messages = await _community.MessagesAsync(id, UserId) });
    }

    [HttpPost("messages/{id:int}/send")]
    public Task<IActionResult> Send(int id, string? body) =>
        Try(() => _community.SendMessageAsync(id, UserId, User.DisplayName(), body ?? ""), "Message sent.", $"/customer/messages/{id}");

    [HttpPost("messages/{id:int}/report/{messageId:long}")]
    public Task<IActionResult> Report(int id, long messageId, string? reason) =>
        Try(() => _community.ReportMessageAsync(messageId, UserId, reason ?? ""), "Thanks – the message has been reported to Rently.", $"/customer/messages/{id}");

    [HttpPost("messages/start")]
    public async Task<IActionResult> Start(int listingId, int? bookingId)
    {
        try
        {
            var id = await _community.StartConversationAsync(UserId, listingId, bookingId);
            return LocalRedirect($"/customer/messages/{id}");
        }
        catch (BusinessException ex)
        {
            FlashError(ex.Message);
            return LocalRedirect(bookingId is { } b ? $"/customer/bookings/{b}" : "/customer/messages");
        }
    }

    // ---------------- Reviews and issues ----------------
    [HttpGet("reviews")]
    public async Task<IActionResult> Reviews()
    {
        var uid = UserId;
        ViewData["Written"] = await _db.QueryAsync(@"SELECT r.ReviewId, r.BookingId, b.BookingRef, l.Name AS ListingName, r.ItemRating, r.ServiceRating, r.Headline, r.Body, r.Status, r.CreatedUtc, rr.Body AS Response
            FROM dbo.Reviews r JOIN dbo.Bookings b ON b.BookingId = r.BookingId JOIN dbo.Listings l ON l.ListingId = r.ListingId LEFT JOIN dbo.ReviewResponses rr ON rr.ReviewId = r.ReviewId
            WHERE r.AuthorUserId = @uid AND r.Direction = N'RenterToOwner' ORDER BY r.ReviewId DESC", new { uid });
        ViewData["About"] = await _db.QueryAsync(@"SELECT r.ReviewId, b.BookingRef, l.Name AS ListingName, r.ItemRating, r.Headline, r.Body, r.CreatedUtc, COALESCE(mp.DisplayName, N'Owner') AS AuthorName
            FROM dbo.Reviews r JOIN dbo.Bookings b ON b.BookingId = r.BookingId JOIN dbo.Listings l ON l.ListingId = r.ListingId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = r.AuthorUserId
            WHERE r.SubjectUserId = @uid AND r.Direction = N'OwnerToRenter' AND r.Status = N'Published' ORDER BY r.ReviewId DESC", new { uid });
        ViewData["ToReview"] = await _db.QueryAsync(@"SELECT TOP 10 b.BookingId, b.BookingRef, l.Name AS ListingName, b.ReturnedUtc FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
            WHERE b.RenterUserId = @uid AND b.Status IN (N'Returned', N'Completed')
            AND NOT EXISTS (SELECT 1 FROM dbo.Reviews r WHERE r.BookingId = b.BookingId AND r.Direction = N'RenterToOwner') ORDER BY b.ReturnedUtc DESC", new { uid });
        ViewData["Title"] = "Reviews";
        return View();
    }

    [HttpGet("issues")]
    public async Task<IActionResult> Issues()
    {
        var uid = UserId;
        ViewData["Cases"] = await _db.QueryAsync(@"SELECT c.CaseId, c.CaseRef, c.BookingId, b.BookingRef, c.Kind, c.IssueType, c.Urgency, c.Status, c.Resolution, c.CreatedUtc, c.ResolvedUtc
            FROM dbo.SupportCases c LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId WHERE c.FromUserId = @uid ORDER BY c.CaseId DESC", new { uid });
        ViewData["Replies"] = await _db.QueryAsync(@"SELECT n.TargetId AS CaseId, n.Body, n.CreatedUtc FROM dbo.CaseNotes n JOIN dbo.SupportCases c ON c.CaseId = n.TargetId
            WHERE n.TargetType = N'CaseReply' AND c.FromUserId = @uid ORDER BY n.NoteId", new { uid });
        ViewData["Disputes"] = await _db.QueryAsync(@"SELECT d.DisputeId, d.DisputeRef, d.BookingId, b.BookingRef, d.DisputeType, d.ClaimAmount, d.Status, d.RaisedByType, d.CreatedUtc, d.DecisionDueUtc
            FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId WHERE b.RenterUserId = @uid ORDER BY d.DisputeId DESC", new { uid });
        ViewData["Title"] = "Claims and issues";
        return View();
    }

    [HttpGet("claims")]
    public async Task<IActionResult> Claims()
    {
        var rows = await _db.QueryAsync(@"SELECT d.DisputeId, d.DisputeRef, d.BookingId, b.BookingRef, l.Name AS ListingName, d.DisputeType, d.ClaimAmount, b.Currency,
                d.Status, d.RaisedByType, d.Description, d.CreatedUtc, d.DecisionDueUtc, r.Decision, r.DeductAmount, r.Reason AS DecisionReason
            FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
            LEFT JOIN dbo.DisputeResolutions r ON r.DisputeId = d.DisputeId
            WHERE b.RenterUserId = @uid ORDER BY d.DisputeId DESC", new { uid = UserId });
        ViewData["Title"] = "My claims";
        return View(rows);
    }

    // ---------------- Favourites and money ----------------
    [HttpGet("favourites")]
    public async Task<IActionResult> Favourites()
    {
        var rows = await _db.QueryAsync(@"SELECT l.ListingId, l.Name, l.DailyPrice, l.Rating, l.ReviewCount, l.PublicArea, l.Emirate, l.OwnerType, l.Status, c.Name AS CategoryName, c.NameAr AS CategoryNameAr, img.Img, img.ImgPath, f.CreatedUtc
            FROM dbo.Favourites f JOIN dbo.Listings l ON l.ListingId = f.ListingId JOIN dbo.Categories c ON c.CategoryId = l.CategoryId
            OUTER APPLY (SELECT TOP 1 i.FileId AS Img, i.StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY i.SortOrder) img
            WHERE f.UserId = @uid AND l.IsDeleted = 0 ORDER BY f.CreatedUtc DESC", new { uid = UserId });
        ViewData["Title"] = "Favourites";
        return View(rows);
    }

    [HttpPost("favourites/{listingId:int}/remove")]
    public async Task<IActionResult> RemoveFavourite(int listingId)
    {
        await _db.ExecuteAsync("DELETE FROM dbo.Favourites WHERE UserId = @uid AND ListingId = @listingId", new { uid = UserId, listingId });
        if (IsAjax) return Json(new { removed = true });
        Flash("Removed from favourites.");
        return LocalRedirect("/customer/favourites");
    }

    [HttpGet("payments")]
    public Task<IActionResult> Payments()
    {
        ViewData["Title"] = "Payments";
        return ListPage(CustomerLists.Payments(UserId), "Payments", null, "My payments");
    }

    [HttpGet("refunds")]
    public async Task<IActionResult> Refunds([FromServices] ISettingsService settings)
    {
        var uid = UserId;
        ViewData["Refunds"] = await _db.QueryAsync(@"SELECT r.RefundRef, r.BookingId, b.BookingRef, l.Name AS ListingName, r.Kind, r.Amount, r.RefundType, r.Reason, r.Status, r.CreatedUtc, r.CompletedUtc
            FROM dbo.Refunds r JOIN dbo.Bookings b ON b.BookingId = r.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
            WHERE b.RenterUserId = @uid ORDER BY r.RefundId DESC", new { uid });
        ViewData["Deposits"] = await _db.QueryAsync(@"SELECT d.BookingId, b.BookingRef, l.Name AS ListingName, d.Amount, d.Status, d.HeldUtc, d.ReleaseDueUtc, d.ReleasedUtc, d.ReleasedAmount, d.DeductedAmount
            FROM dbo.SecurityDeposits d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
            WHERE b.RenterUserId = @uid ORDER BY d.DepositId DESC", new { uid });
        ViewData["ProcessingText"] = settings.Get(SettingKeys.RefundProcessingText);
        ViewData["Title"] = "Refunds and deposits";
        return View();
    }
}
