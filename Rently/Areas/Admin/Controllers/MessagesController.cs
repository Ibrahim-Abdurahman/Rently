using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class ThreadModel
{
    public required Row Conversation { get; init; }
    public List<Row> Messages { get; init; } = new();
}

[Route("admin/messages")]
public sealed class MessagesController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly ICommunityService _community;
    public MessagesController(IDb db, IAuditService audit, ICommunityService community) { _db = db; _audit = audit; _community = community; }

    [HttpGet("")]
    [RequirePermission("Messages.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Conversations",
            Select = @"SELECT c.ConversationId, c.Status, c.LastMessageUtc, c.CreatedUtc, l.Name AS ListingName, b.BookingRef, ru.FullName AS RenterName, COALESCE(mp.DisplayName, N'Rently') AS OwnerName,
                       (SELECT COUNT(1) FROM dbo.Messages m WHERE m.ConversationId = c.ConversationId) AS MessageCount,
                       (SELECT COUNT(1) FROM dbo.Messages m WHERE m.ConversationId = c.ConversationId AND m.IsReported = 1 AND m.IsRemoved = 0) AS ReportedCount
                       FROM dbo.Conversations c JOIN dbo.Users ru ON ru.UserId = c.RenterUserId LEFT JOIN dbo.Listings l ON l.ListingId = c.ListingId
                       LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = c.OwnerUserId",
            Columns = new[]
            {
                new Col("RenterName", "Renter"), new Col("OwnerName", "Owner"), new Col("ListingName", "Item"), new Col("BookingRef", "Booking"),
                new Col("MessageCount", "Messages", ColKind.Number), new Col("ReportedCount", "Reported", ColKind.Number), new Col("LastMessageUtc", "Last message", ColKind.DateTime), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "ru.FullName", "mp.DisplayName", "l.Name", "b.BookingRef" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("reported", "Reported", new[] { "Reported" }), new StatusTab("open", "Open", new[] { "Open" }), new StatusTab("closed", "Closed", new[] { "Closed" }) },
            DefaultSort = "x.LastMessageUtc DESC",
        };
        ViewData["Head"] = Head("Messages", "Conversations between renters and owners. Open a conversation only when needed for support or a report; access is audited.", "Messages");
        ViewData["Table"] = new TableOptions { RowHref = "/admin/messages/{ConversationId}", EmptyIcon = "chat-dots", EmptyTitle = "No conversations" };
        return ListPage(def, ListView, null, "Conversations");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Messages.View")]
    public async Task<IActionResult> Thread(int id)
    {
        var c = await _db.QuerySingleAsync(@"SELECT c.*, l.Name AS ListingName, b.BookingRef, ru.FullName AS RenterName, COALESCE(mp.DisplayName, N'Rently') AS OwnerName
                                             FROM dbo.Conversations c JOIN dbo.Users ru ON ru.UserId = c.RenterUserId LEFT JOIN dbo.Listings l ON l.ListingId = c.ListingId
                                             LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = c.OwnerUserId WHERE c.ConversationId = @id", new { id });
        if (c is null) return NotFound();
        await _audit.LogAsync("Viewed conversation", "Messages", "CV-" + id);
        return View(new ThreadModel { Conversation = c, Messages = await _community.MessagesAsync(id, null) });
    }

    [HttpPost("{id:int}/messages/{mid:long}/remove")]
    [RequirePermission("Messages.Edit")]
    public async Task<IActionResult> Remove(int id, long mid, string? reason)
    {
        reason = Clean(reason, 300);
        if (reason.Length < 5) { FlashError("Enter a reason."); return Redirect($"/admin/messages/{id}"); }
        var n = await _db.ExecuteAsync("UPDATE dbo.Messages SET IsRemoved = 1 WHERE MessageId = @mid AND ConversationId = @id", new { id, mid });
        if (n == 0) return NotFound();
        await _db.ExecuteAsync("INSERT INTO dbo.ModerationActions (TargetType, TargetId, Decision, Reason, StaffId) VALUES (N'Message', @mid, N'Removed', @reason, @sid)", new { mid = (int)mid, reason, sid = StaffId });
        await _audit.LogAsync("Removed message", "Messages", "M-" + mid, null, reason);
        Flash("Message removed. Both parties now see it as removed by Rently.");
        return Redirect($"/admin/messages/{id}");
    }

    [HttpPost("{id:int}/status")]
    [RequirePermission("Messages.Edit")]
    public async Task<IActionResult> SetStatus(int id, string status, string? reason)
    {
        if (status is not ("Open" or "Closed")) return BadRequest();
        reason = Clean(reason, 300);
        var old = await _db.ScalarAsync<string>("SELECT Status FROM dbo.Conversations WHERE ConversationId = @id", new { id });
        if (old is null) return NotFound();
        await _db.ExecuteAsync("UPDATE dbo.Conversations SET Status = @status WHERE ConversationId = @id", new { id, status });
        if (status == "Open") await _db.ExecuteAsync("UPDATE dbo.Messages SET IsReported = 0 WHERE ConversationId = @id AND IsReported = 1", new { id });
        await _audit.LogAsync(status == "Closed" ? "Closed conversation" : "Reopened conversation", "Messages", "CV-" + id, old, status + (reason.Length > 0 ? " – " + reason : ""));
        Flash(status == "Closed" ? "Conversation closed. Neither party can send new messages." : "Conversation reopened and reports cleared.");
        return Redirect($"/admin/messages/{id}");
    }

    [HttpPost("{id:int}/post")]
    [RequirePermission("Messages.Edit")]
    public async Task<IActionResult> Post(int id, string? body)
    {
        body = Clean(body, 2000);
        if (body.Length < 2) { FlashError("Write a message."); return Redirect($"/admin/messages/{id}"); }
        var n = await _db.ExecuteAsync(@"IF EXISTS (SELECT 1 FROM dbo.Conversations WHERE ConversationId = @id) BEGIN
            INSERT INTO dbo.Messages (ConversationId, SenderStaffId, Body, IsSystem) VALUES (@id, @sid, @body, 1);
            UPDATE dbo.Conversations SET LastMessageUtc = SYSUTCDATETIME() WHERE ConversationId = @id; END", new { id, sid = StaffId, body });
        if (n <= 0) return NotFound(); // no such conversation: nothing written, nothing audited
        await _audit.LogAsync("Posted message as Rently", "Messages", "CV-" + id, null, body);
        Flash("Message posted to both parties.");
        return Redirect($"/admin/messages/{id}");
    }
}
