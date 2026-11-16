using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Member;

[Route("member")]
public sealed class CommunityController : MemberBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly ICommunityService _community;
    private readonly IAuditService _audit;
    public CommunityController(IDb db, ISettingsService s, ICommunityService community, IAuditService audit) { _db = db; _s = s; _community = community; _audit = audit; }

    // ---- Reviews ----
    [HttpGet("reviews")]
    public async Task<IActionResult> Reviews()
    {
        var uid = UserId;
        ViewData["About"] = await _db.QueryAsync(@"SELECT r.ReviewId, r.BookingId, r.ItemRating, r.ServiceRating, r.Headline, r.Body, r.Status, r.CreatedUtc, u.FullName AS AuthorName, l.Name AS ListingName, b.BookingRef,
            rr.Body AS Response, rr.CreatedUtc AS ResponseUtc FROM dbo.Reviews r JOIN dbo.Users u ON u.UserId = r.AuthorUserId JOIN dbo.Listings l ON l.ListingId = r.ListingId JOIN dbo.Bookings b ON b.BookingId = r.BookingId
            LEFT JOIN dbo.ReviewResponses rr ON rr.ReviewId = r.ReviewId WHERE r.SubjectUserId = @uid AND r.Direction = N'RenterToOwner' AND r.Status IN (N'Published', N'Reported') ORDER BY r.ReviewId DESC", new { uid });
        ViewData["Written"] = await _db.QueryAsync(@"SELECT r.ReviewId, r.BookingId, r.ItemRating, r.Headline, r.Body, r.Status, r.CreatedUtc, u.FullName AS SubjectName, b.BookingRef FROM dbo.Reviews r
            JOIN dbo.Users u ON u.UserId = r.SubjectUserId JOIN dbo.Bookings b ON b.BookingId = r.BookingId WHERE r.AuthorUserId = @uid AND r.Direction = N'OwnerToRenter' ORDER BY r.ReviewId DESC", new { uid });
        ViewData["Profile"] = await _db.QuerySingleAsync("SELECT Rating, RatingCount FROM dbo.MemberProfiles WHERE UserId = @uid", new { uid });
        ViewData["Title"] = "Reviews";
        return View();
    }

    [HttpPost("reviews/{id:int}/respond")]
    public Task<IActionResult> Respond(int id, string? body) => Try(() => _community.RespondToReviewAsync(id, UserId, body ?? ""), "Your response is published under the review.", "/member/reviews");

    // ---- Messages ----
    [HttpGet("messages")]
    public async Task<IActionResult> Messages()
    {
        var rows = await _db.QueryAsync(@"SELECT c.ConversationId, c.Status, c.LastMessageUtc, l.Name AS ListingName, b.BookingRef, u.FullName AS RenterName, u.ProfileFileId AS RenterPhoto,
            (SELECT COUNT(1) FROM dbo.Messages m WHERE m.ConversationId = c.ConversationId AND m.ReadUtc IS NULL AND m.IsRemoved = 0 AND (m.SenderUserId IS NULL OR m.SenderUserId <> @uid)) AS Unread,
            (SELECT TOP 1 m.Body FROM dbo.Messages m WHERE m.ConversationId = c.ConversationId AND m.IsRemoved = 0 ORDER BY m.MessageId DESC) AS LastBody
            FROM dbo.Conversations c JOIN dbo.Users u ON u.UserId = c.RenterUserId LEFT JOIN dbo.Listings l ON l.ListingId = c.ListingId LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId
            WHERE c.OwnerUserId = @uid ORDER BY c.LastMessageUtc DESC", new { uid = UserId });
        ViewData["Title"] = "Messages";
        return View(rows);
    }

    [HttpGet("messages/{id:int}")]
    public async Task<IActionResult> Conversation(int id)
    {
        var c = await _community.GetConversationForUserAsync(id, UserId);
        if (c is null || c.IntOrNull("OwnerUserId") != UserId) return NotFound();
        ViewData["Messages"] = await _community.MessagesAsync(id, UserId);
        ViewData["Title"] = "Conversation";
        return View(c);
    }

    [HttpPost("messages/{id:int}")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("write")]
    public async Task<IActionResult> Send(int id, string? body)
    {
        var c = await _community.GetConversationForUserAsync(id, UserId);
        if (c is null || c.IntOrNull("OwnerUserId") != UserId) return NotFound();
        try { await _community.SendMessageAsync(id, UserId, User.DisplayName(), body ?? ""); }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return Redirect($"/member/messages/{id}#end");
    }

    [HttpPost("messages/{id:int}/report/{messageId:long}")]
    public Task<IActionResult> Report(int id, long messageId, string? reason) =>
        Try(() => _community.ReportMessageAsync(messageId, UserId, reason ?? ""), "Thanks. Rently will review the message.", $"/member/messages/{id}");

    // ---- Notifications ----
    [HttpGet("notifications")]
    public async Task<IActionResult> Notifications(int page = 1)
    {
        if (page < 1) page = 1;
        var uid = UserId;
        ViewData["Total"] = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Notifications WHERE UserId = @uid AND IsDeleted = 0", new { uid });
        ViewData["Page"] = page;
        var rows = await _db.QueryAsync("SELECT NotificationId, Title, Body, Link, IsRead, CreatedUtc FROM dbo.Notifications WHERE UserId = @uid AND IsDeleted = 0 ORDER BY NotificationId DESC OFFSET @off ROWS FETCH NEXT 30 ROWS ONLY",
            new { uid, off = (page - 1) * 30 });
        ViewData["Title"] = "Notifications";
        return View(rows);
    }

    [HttpPost("notifications/read")]
    public async Task<IActionResult> MarkRead(long? id)
    {
        await _community.MarkNotificationsReadAsync(UserId, null, id);
        var link = id is { } nid ? await _db.ScalarAsync<string>("SELECT Link FROM dbo.Notifications WHERE NotificationId = @nid AND UserId = @uid", new { nid, uid = UserId }) : null;
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(link) ? link! : "/member/notifications");
    }

    // ---- Profile ----
    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        var p = await _db.QuerySingleAsync("SELECT * FROM dbo.MemberProfiles WHERE UserId = @uid", new { uid = UserId });
        if (p is null) return Redirect("/customer");
        ViewData["Profile"] = p;
        ViewData["Title"] = "Member profile";
        return View(new ProfileForm { DisplayName = p.Str("DisplayName"), Bio = p.StrOrNull("Bio"), PublicArea = p.Str("PublicArea"), Emirate = p.Str("Emirate") });
    }

    [HttpPost("profile")]
    public async Task<IActionResult> Profile(ProfileForm form)
    {
        var uid = UserId;
        var p = await _db.QuerySingleAsync("SELECT * FROM dbo.MemberProfiles WHERE UserId = @uid", new { uid });
        if (p is null) return Redirect("/customer");
        form.DisplayName = MemberSupport.Cut(form.DisplayName, 100); form.Bio = MemberSupport.Cut(form.Bio, 600); form.PublicArea = MemberSupport.Cut(form.PublicArea, 80);
        if (form.DisplayName is null || form.DisplayName.Length < 2 || form.DisplayName.Length > 60) ModelState.AddModelError(nameof(form.DisplayName), "Display name must be 2–60 characters.");
        else if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.MemberProfiles WHERE DisplayName = @n AND UserId <> @uid", new { n = form.DisplayName, uid }) > 0)
            ModelState.AddModelError(nameof(form.DisplayName), "Another member already uses this display name.");
        if (form.PublicArea is null) ModelState.AddModelError(nameof(form.PublicArea), "Enter the area shown on your profile.");
        if (!_s.GetList(SettingKeys.Emirates).Contains(form.Emirate)) ModelState.AddModelError(nameof(form.Emirate), "Choose an emirate.");
        if (!ModelState.IsValid) { ViewData["Profile"] = p; ViewData["Title"] = "Member profile"; return View(form); }
        await _db.ExecuteAsync("UPDATE dbo.MemberProfiles SET DisplayName = @DisplayName, Bio = @Bio, PublicArea = @PublicArea, Emirate = @Emirate, UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @uid",
            new { form.DisplayName, form.Bio, form.PublicArea, form.Emirate, uid });
        await _audit.LogAsync("Updated member profile", "Members", "U-" + uid, p.Str("DisplayName"), form.DisplayName);
        Flash("Profile updated.");
        return Redirect("/member/profile");
    }
}
