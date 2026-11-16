using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class CaseDetailModel
{
    public required Row Case { get; init; }
    public List<Row> Files { get; init; } = new();
    public List<Row> Notes { get; init; } = new();
}

[Route("admin/cases")]
public sealed class CasesController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    public CasesController(IDb db, IAuditService audit, INotificationService notify) { _db = db; _audit = audit; _notify = notify; }

    [HttpGet("")]
    [RequirePermission("Operations.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Support cases",
            Select = @"SELECT c.CaseId, c.CaseRef, c.Kind, c.IssueType, c.Urgency, c.Status, c.CreatedUtc, c.ResolvedUtc, c.BookingId, b.BookingRef,
                       COALESCE(fu.FullName, N'System') AS FromName, au.FullName AS AgainstName
                       FROM dbo.SupportCases c LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId LEFT JOIN dbo.Users fu ON fu.UserId = c.FromUserId LEFT JOIN dbo.Users au ON au.UserId = c.AgainstUserId",
            Columns = new[]
            {
                new Col("CaseRef", "Case"), new Col("Kind", "Type"), new Col("IssueType", "Issue"), new Col("Urgency", "Urgency", ColKind.Status), new Col("BookingRef", "Booking"),
                new Col("FromName", "From"), new Col("AgainstName", "About"), new Col("CreatedUtc", "Opened", ColKind.DateTime), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "c.CaseRef", "c.IssueType", "c.Description", "b.BookingRef", "fu.FullName" },
            Filters = new[] { new Filter("kind", "Type", "c.Kind", Opts("Issue", "Pickup issue", "Complaint", "Contact")), new Filter("urgency", "Urgency", "c.Urgency", Opts("Low", "Normal", "High", "Urgent")) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("open", "Open", new[] { "Open" }), new StatusTab("review", "Under review", new[] { "Under Review" }), new StatusTab("resolved", "Resolved", new[] { "Resolved" }) },
            DefaultSort = "x.CreatedUtc DESC",
            DateSql = "c.CreatedUtc",
        };
        ViewData["Head"] = Head("Support cases", "Issues, pickup problems and complaints raised on bookings, plus automatic overdue escalations.", "Support cases", actions: Link("/admin/cases/contact", "Contact form messages"));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/cases/{CaseId}", EmptyIcon = "life-preserver", EmptyTitle = "No support cases" };
        return ListPage(def, ListView, null, "Support cases");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Operations.View")]
    public async Task<IActionResult> Details(int id)
    {
        var c = await _db.QuerySingleAsync(@"SELECT c.*, b.BookingRef, fu.FullName AS FromName, fu.Email AS FromEmail, fu.Mobile AS FromMobile, au.FullName AS AgainstName, s.FullName AS ResolverName
                                             FROM dbo.SupportCases c LEFT JOIN dbo.Bookings b ON b.BookingId = c.BookingId LEFT JOIN dbo.Users fu ON fu.UserId = c.FromUserId
                                             LEFT JOIN dbo.Users au ON au.UserId = c.AgainstUserId LEFT JOIN dbo.StaffAccounts s ON s.StaffId = c.ResolvedBy WHERE c.CaseId = @id", new { id });
        if (c is null) return NotFound();
        return View(new CaseDetailModel
        {
            Case = c,
            Files = await _db.QueryAsync("SELECT f.FileId, f.OriginalName, f.ContentType FROM dbo.SupportCaseFiles cf JOIN dbo.StoredFiles f ON f.FileId = cf.FileId WHERE cf.CaseId = @id", new { id }),
            Notes = await _db.QueryAsync("SELECT n.*, s.FullName FROM dbo.CaseNotes n JOIN dbo.StaffAccounts s ON s.StaffId = n.StaffId WHERE n.TargetType IN (N'Case', N'CaseReply') AND n.TargetId = @id ORDER BY n.NoteId DESC", new { id }),
        });
    }

    [HttpPost("{id:int}/note")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Note(int id, string? body)
    {
        body = Clean(body, 2000);
        if (body.Length < 3) { FlashError("Write a note."); return Redirect($"/admin/cases/{id}"); }
        var n = await _db.ExecuteAsync(@"IF EXISTS (SELECT 1 FROM dbo.SupportCases WHERE CaseId = @id) BEGIN
                                         INSERT INTO dbo.CaseNotes (TargetType, TargetId, StaffId, Body) VALUES (N'Case', @id, @sid, @body);
                                         UPDATE dbo.SupportCases SET Status = N'Under Review' WHERE CaseId = @id AND Status = N'Open'; END", new { id, sid = StaffId, body });
        if (n <= 0) return NotFound(); // no such case: nothing written, nothing audited
        await _audit.LogAsync("Added case note", "Operations", "CS-" + id, null, body);
        Flash("Note added.");
        return Redirect($"/admin/cases/{id}");
    }

    /// <summary>Reply to the customer who raised the case: stored with the case, shown on their Claims and issues page, and sent as a notification.</summary>
    [HttpPost("{id:int}/reply")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Reply(int id, string? body)
    {
        body = Clean(body, 2000);
        if (body.Length < 3) { FlashError("Write a reply."); return Redirect($"/admin/cases/{id}"); }
        var c = await _db.QuerySingleAsync("SELECT CaseRef, FromUserId, Status FROM dbo.SupportCases WHERE CaseId = @id", new { id });
        if (c is null) return NotFound();
        if (c.IntOrNull("FromUserId") is not { } uid) { FlashError("This case wasn't raised by a customer, so there is no one to reply to."); return Redirect($"/admin/cases/{id}"); }
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync(@"INSERT INTO dbo.CaseNotes (TargetType, TargetId, StaffId, Body) VALUES (N'CaseReply', @id, @sid, @body);
                                     UPDATE dbo.SupportCases SET Status = N'Under Review' WHERE CaseId = @id AND Status = N'Open';", new { id, sid = StaffId, body }, tx);
            await _notify.NotifyUserAsync(uid, "case.reply", "Customer", new Dictionary<string, string?> { ["case_ref"] = c.Str("CaseRef"), ["message"] = body }, "/customer/issues", tx);
        });
        await _audit.LogAsync("Replied to support case", "Operations", c.Str("CaseRef"), null, body);
        Flash("Reply sent to the customer.");
        return Redirect($"/admin/cases/{id}");
    }

    [HttpPost("{id:int}/resolve")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Resolve(int id, string? resolution)
    {
        resolution = Clean(resolution, 1000);
        if (resolution.Length < 10) { FlashError("Describe the resolution in at least 10 characters."); return Redirect($"/admin/cases/{id}"); }
        var old = await _db.ScalarAsync<string>("SELECT Status FROM dbo.SupportCases WHERE CaseId = @id", new { id });
        if (old is null) return NotFound();
        if (old == "Resolved") { FlashError("This case is already resolved."); return Redirect($"/admin/cases/{id}"); }
        await _db.ExecuteAsync("UPDATE dbo.SupportCases SET Status = N'Resolved', Resolution = @resolution, ResolvedBy = @sid, ResolvedUtc = SYSUTCDATETIME() WHERE CaseId = @id", new { id, resolution, sid = StaffId });
        var from = await _db.QuerySingleAsync("SELECT CaseRef, FromUserId FROM dbo.SupportCases WHERE CaseId = @id", new { id });
        if (from?.IntOrNull("FromUserId") is { } customer)
            await _notify.NotifyUserAsync(customer, "case.resolved", "Customer", new Dictionary<string, string?> { ["case_ref"] = from.Str("CaseRef"), ["resolution"] = resolution }, "/customer/issues");
        await _audit.LogAsync("Resolved support case", "Operations", "CS-" + id, old, "Resolved – " + resolution);
        Flash("Case resolved.");
        return Redirect($"/admin/cases/{id}");
    }

    [HttpPost("{id:int}/reopen")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Reopen(int id)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.SupportCases SET Status = N'Under Review', ResolvedUtc = NULL WHERE CaseId = @id AND Status = N'Resolved'", new { id });
        if (n > 0) await _audit.LogAsync("Reopened support case", "Operations", "CS-" + id, "Resolved", "Under Review");
        Flash("Case reopened.");
        return Redirect($"/admin/cases/{id}");
    }

    [HttpGet("contact")]
    [RequirePermission("Operations.View")]
    public async Task<IActionResult> Contact()
    {
        var def = new ListDef
        {
            Name = "Contact messages",
            Select = "SELECT m.MessageId, m.Name, m.Email, m.Mobile, m.Topic, m.BookingRef, m.Body, m.Status, m.CreatedUtc FROM dbo.ContactMessages m",
            Columns = new[]
            {
                new Col("Name", "From", ColKind.Person, SubKey: "Email"), new Col("Topic", "Topic"), new Col("BookingRef", "Booking"), new Col("Body", "Message", Sortable: false),
                new Col("CreatedUtc", "Received", ColKind.DateTime), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "m.Name", "m.Email", "m.Body", "m.BookingRef" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("open", "Open", new[] { "Open" }), new StatusTab("resolved", "Resolved", new[] { "Resolved" }) },
            DefaultSort = "x.CreatedUtc DESC",
        };
        var ctx = HttpContext;
        ViewData["Head"] = Head("Contact form messages", "Messages sent from the public contact page. Reply by email, then mark as resolved.", "Support cases", "/admin/cases");
        ViewData["Table"] = new TableOptions
        {
            EmptyIcon = "envelope", EmptyTitle = "No messages",
            Actions = r => new HtmlContentBuilder()
                .AppendHtml(Link("mailto:" + r.Str("Email") + "?subject=" + Uri.EscapeDataString("Re: " + r.Str("Topic")), "Reply"))
                .AppendHtml(" ")
                .AppendHtml(PostButton(ctx, $"/admin/cases/contact/{r.Int("MessageId")}/status?status={(r.Str("Status") == "Open" ? "Resolved" : "Open")}", r.Str("Status") == "Open" ? "Mark resolved" : "Reopen")),
        };
        return await ListPage(def, ListView, null, "Contact messages");
    }

    [HttpPost("contact/{id:int}/status")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> ContactStatus(int id, [FromQuery] string status)
    {
        if (status is not ("Open" or "Resolved")) return BadRequest();
        await _db.ExecuteAsync("UPDATE dbo.ContactMessages SET Status = @status WHERE MessageId = @id", new { id, status });
        await _audit.LogAsync("Updated contact message", "Operations", "CM-" + id, null, status);
        Flash("Message updated.");
        return Redirect("/admin/cases/contact");
    }
}
