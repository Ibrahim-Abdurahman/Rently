using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class UserDetailModel
{
    public required Row User { get; init; }
    public List<Row> Bookings { get; init; } = new();
    public List<Row> Documents { get; init; } = new();
    public List<Row> Payments { get; init; } = new();
    public List<Row> Sessions { get; init; } = new();
    public List<Row> Logins { get; init; } = new();
    public List<Row> Audit { get; init; } = new();
    public Row? Member { get; init; }
}

[Route("admin/users")]
public sealed class UsersController : AdminBaseController
{
    public static readonly string[] Statuses = { "Active", "Pending verification", "Suspended", "Blocked", "Deactivated", "Closed" };
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IAuthService _auth;
    private readonly INotificationService _notify;
    private readonly ISettingsService _s;
    public UsersController(IDb db, IAuditService audit, IAuthService auth, INotificationService notify, ISettingsService s) { _db = db; _audit = audit; _auth = auth; _notify = notify; _s = s; }

    [HttpGet("")]
    [RequirePermission("Users.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Users",
            Select = @"SELECT u.UserId, u.FullName, u.Email, u.Mobile, u.Emirate, u.Status, u.IsMember, u.IdentityVerified, u.EmailVerified, u.CreatedUtc, u.LastLoginUtc, u.ProfileFileId AS Photo,
                       CASE WHEN u.ClosureRequestedUtc IS NOT NULL AND u.Status <> N'Closed' THEN N'Closure requested' ELSE u.Status END AS Tab FROM dbo.Users u",
            Where = "u.IsDeleted = 0",
            Columns = new[]
            {
                new Col("FullName", "User", ColKind.Person, SubKey: "Email", ImageKey: "Photo"),
                new Col("Mobile", "Mobile"), new Col("Emirate", RegionLabel),
                new Col("IsMember", "Member", ColKind.Bool), new Col("IdentityVerified", "ID verified", ColKind.Bool),
                new Col("Status", "Status", ColKind.Status), new Col("CreatedUtc", "Joined", ColKind.Date), new Col("LastLoginUtc", "Last login", ColKind.DateTime),
            },
            SearchSql = new[] { "u.FullName", "u.Email", "u.Mobile" },
            Filters = new[]
            {
                new Filter("emirate", RegionLabel, "u.Emirate", Opts(Emirates())),
                new Filter("member", "Member", "CAST(u.IsMember AS int)", YesNo),
                new Filter("verified", "ID verified", "CAST(u.IdentityVerified AS int)", YesNo),
            },
            StatusSql = "Tab",
            Tabs = new[]
            {
                new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("active", "Active", new[] { "Active" }),
                new StatusTab("pending", "Pending verification", new[] { "Pending verification" }), new StatusTab("suspended", "Suspended", new[] { "Suspended", "Deactivated" }),
                new StatusTab("blocked", "Blocked", new[] { "Blocked" }), new StatusTab("closure", "Closure requested / closed", new[] { "Closure requested", "Closed" }),
            },
            DefaultSort = "x.CreatedUtc DESC",
            DateSql = "u.CreatedUtc",
        };
        ViewData["Head"] = Head("Users", "Every customer and member account.", "Users", actions: Link("/admin/users/documents", "ID verification queue"));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/users/{UserId}", SearchPlaceholder = "Name, email or mobile…", EmptyIcon = "people" };
        return ListPage(def, ListView, null, "Users");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Users.View")]
    public async Task<IActionResult> Details(int id)
    {
        var u = await _db.QuerySingleAsync("SELECT * FROM dbo.Users WHERE UserId = @id AND IsDeleted = 0", new { id });
        if (u is null) return NotFound();
        var m = new UserDetailModel
        {
            User = u,
            Bookings = await _db.QueryAsync(@"SELECT TOP 50 b.BookingId, b.BookingRef, b.Status, b.StartUtc, b.EndUtc, b.TotalAmount, l.Name, CASE WHEN b.RenterUserId = @id THEN N'Renter' ELSE N'Owner' END AS Role
                                              FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.RenterUserId = @id OR b.OwnerUserId = @id ORDER BY b.BookingId DESC", new { id }),
            Documents = await _db.QueryAsync(@"SELECT d.*, f.OriginalName, f.ContentType, s.FullName AS ReviewerName FROM dbo.UserDocuments d JOIN dbo.StoredFiles f ON f.FileId = d.FileId
                                               LEFT JOIN dbo.StaffAccounts s ON s.StaffId = d.ReviewedBy WHERE d.UserId = @id AND d.IsDeleted = 0 ORDER BY d.DocumentId DESC", new { id }),
            Payments = await _db.QueryAsync(@"SELECT TOP 50 p.PaymentRef, p.Purpose, p.Amount, p.Status, p.Provider, p.Mode, p.CreatedUtc, b.BookingRef, b.BookingId FROM dbo.Payments p
                                              JOIN dbo.Bookings b ON b.BookingId = p.BookingId WHERE b.RenterUserId = @id ORDER BY p.PaymentId DESC", new { id }),
            Sessions = await _db.QueryAsync("SELECT TOP 30 SessionId, CreatedUtc, LastSeenUtc, ExpiresUtc, RevokedUtc, RevokeReason, Ip, UserAgent FROM dbo.UserSessions WHERE UserId = @id ORDER BY CreatedUtc DESC", new { id }),
            Logins = await _db.QueryAsync("SELECT TOP 30 CreatedUtc, Ip, Succeeded, Reason FROM dbo.LoginAttempts WHERE Email = @e AND IsStaff = 0 ORDER BY Id DESC", new { e = u.Str("EmailNormalized") }),
            Audit = await _db.QueryAsync("SELECT TOP 50 CreatedUtc, ActorName, Action, OldValue, NewValue FROM dbo.AuditLogs WHERE RecordRef = @r ORDER BY AuditId DESC", new { r = "U-" + id }),
            Member = await _db.QuerySingleAsync("SELECT * FROM dbo.MemberProfiles WHERE UserId = @id", new { id }),
        };
        return View(m);
    }

    [HttpPost("{id:int}/status")]
    [RequirePermission("Users.Edit")]
    public async Task<IActionResult> ChangeStatus(int id, string status, string? reason)
    {
        if (!Statuses.Contains(status)) { FlashError("Choose a valid status."); return Redirect($"/admin/users/{id}"); }
        reason = Clean(reason, 300);
        if (reason.Length < 5) { FlashError("Enter a reason of at least 5 characters."); return Redirect($"/admin/users/{id}"); }
        var u = await _db.QuerySingleAsync("SELECT Status, FullName FROM dbo.Users WHERE UserId = @id AND IsDeleted = 0", new { id });
        if (u is null) return NotFound();
        var old = u.Str("Status");
        var restricts = status is "Suspended" or "Blocked" or "Closed" or "Deactivated";
        await _db.ExecuteAsync(@"UPDATE dbo.Users SET Status = @status, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by,
                                 SecurityStamp = CASE WHEN @restricts = 1 THEN NEWID() ELSE SecurityStamp END WHERE UserId = @id",
            new { id, status, by = User.DisplayName(), restricts });
        if (restricts) await _auth.RevokeSessionsAsync(id, null, null, "status " + status.ToLowerInvariant());
        await _audit.LogAsync("Changed user status", "Users", "U-" + id, old, status + " – " + reason);
        await _notify.NotifyUserAsync(id, "account.status_changed", "Customer", new Dictionary<string, string?> { ["status"] = status.ToLowerInvariant(), ["reason"] = reason });
        Flash($"{u.Str("FullName")} is now {status.ToLowerInvariant()}.");
        return Redirect($"/admin/users/{id}");
    }

    [HttpPost("{id:int}/verify-email")]
    [RequirePermission("Users.Edit")]
    public async Task<IActionResult> VerifyEmail(int id)
    {
        await _db.ExecuteAsync("UPDATE dbo.Users SET EmailVerified = 1, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE UserId = @id", new { id, by = User.DisplayName() });
        await _audit.LogAsync("Marked email verified manually", "Users", "U-" + id, "Unverified", "Verified");
        Flash("Email marked as verified.");
        return Redirect($"/admin/users/{id}");
    }

    [HttpPost("{id:int}/reset-password")]
    [RequirePermission("Users.Edit")]
    public async Task<IActionResult> SendReset(int id)
    {
        var email = await _db.ScalarAsync<string>("SELECT Email FROM dbo.Users WHERE UserId = @id", new { id });
        if (email is null) return NotFound();
        await _auth.RequestPasswordResetAsync(email, false);
        await _audit.LogAsync("Sent password reset link", "Users", "U-" + id);
        Flash("A password reset link has been emailed to the user.");
        return Redirect($"/admin/users/{id}");
    }

    [HttpPost("{id:int}/note")]
    [RequirePermission("Users.Edit")]
    public async Task<IActionResult> AddNote(int id, string? note)
    {
        note = Clean(note, 1000);
        if (note.Length < 3) { FlashError("Write a note."); return Redirect($"/admin/users/{id}#notes"); }
        var line = $"[{HttpContext.RequestServices.GetRequiredService<Fmt>().DateTime(DateTime.UtcNow)} · {User.DisplayName()}] {note}";
        await _db.ExecuteAsync("UPDATE dbo.Users SET InternalNotes = CASE WHEN InternalNotes IS NULL THEN @line ELSE InternalNotes + CHAR(10) + @line END WHERE UserId = @id", new { id, line });
        await _audit.LogAsync("Added internal note", "Users", "U-" + id, null, note);
        Flash("Note added.");
        return Redirect($"/admin/users/{id}");
    }

    [HttpPost("{id:int}/sessions/{sid:guid}/revoke")]
    [RequirePermission("Users.Edit")]
    public async Task<IActionResult> RevokeSession(int id, Guid sid)
    {
        await _db.ExecuteAsync("UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = N'revoked by staff' WHERE SessionId = @sid AND UserId = @id AND RevokedUtc IS NULL", new { sid, id });
        await _audit.LogAsync("Revoked user session", "Users", "U-" + id, null, sid.ToString()[..8]);
        Flash("Session signed out.");
        return Redirect($"/admin/users/{id}");
    }

    [HttpPost("{id:int}/sessions/revoke-all")]
    [RequirePermission("Users.Edit")]
    public async Task<IActionResult> RevokeAll(int id)
    {
        await _auth.RevokeSessionsAsync(id, null, null, "revoked by staff");
        await _audit.LogAsync("Signed user out everywhere", "Users", "U-" + id);
        Flash("All sessions signed out.");
        return Redirect($"/admin/users/{id}");
    }

    // ---------------------------------------------------------------- ID documents
    [HttpGet("documents")]
    [RequirePermission("Users.View")]
    public async Task<IActionResult> Documents()
    {
        if (string.IsNullOrEmpty(Request.Query["status"]) && string.IsNullOrEmpty(Request.Query["export"])) return Redirect("/admin/users/documents?status=review");
        var def = new ListDef
        {
            Name = "ID documents",
            Select = @"SELECT d.DocumentId, d.UserId, d.DocType, d.Status, d.ExpiryDate, d.CreatedUtc, d.FileId, d.ReviewNote, u.FullName, u.Email, u.ProfileFileId AS Photo, u.IdentityVerified
                       FROM dbo.UserDocuments d JOIN dbo.Users u ON u.UserId = d.UserId",
            Where = "d.IsDeleted = 0",
            Columns = new[]
            {
                new Col("FullName", "User", ColKind.Person, SubKey: "Email", ImageKey: "Photo", LinkFormat: "/admin/users/{UserId}"),
                new Col("DocType", "Document"), new Col("ExpiryDate", "Expiry", ColKind.Date), new Col("CreatedUtc", "Uploaded", ColKind.DateTime),
                new Col("Status", "Status", ColKind.Status), new Col("IdentityVerified", "User verified", ColKind.Bool),
            },
            SearchSql = new[] { "u.FullName", "u.Email", "d.DocType" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("review", "Under review", new[] { "Under Review" }), new StatusTab("verified", "Verified", new[] { "Verified" }), new StatusTab("rejected", "Rejected", new[] { "Rejected" }), new StatusTab("all", "All", Array.Empty<string>()) },
            DefaultSort = "x.CreatedUtc ASC",
        };
        var ctx = HttpContext;
        ViewData["Head"] = Head("ID verification", $"Check each document against the selfie. A user is verified with {Country.IdDocument} front + back + selfie, or passport + selfie.", "Users", "/admin/users");
        ViewData["Table"] = new TableOptions
        {
            EmptyIcon = "patch-check", EmptyTitle = "No documents waiting", EmptyText = "New uploads appear here for review.",
            Actions = r => new Microsoft.AspNetCore.Html.HtmlContentBuilder()
                .AppendHtml(Link("/admin/files/" + r.Guid("FileId"), "Open"))
                .AppendHtml(" ")
                .AppendHtml(r.Str("Status") == "Under Review" ? PostButton(ctx, $"/admin/users/documents/{r.Int("DocumentId")}/verify", "Verify", "btn-primary", "Confirm this document is genuine, readable, in date and matches the selfie.") : Microsoft.AspNetCore.Html.HtmlString.Empty)
                .AppendHtml(" ")
                .AppendHtml(r.Str("Status") == "Under Review" ? PostButton(ctx, $"/admin/users/documents/{r.Int("DocumentId")}/reject", "Reject", "btn-outline-danger", "Reject this document? The user is asked to upload a new one.", "Reason shown to the user", true) : Microsoft.AspNetCore.Html.HtmlString.Empty),
        };
        return await ListPage(def, ListView, null, "ID documents");
    }

    [HttpPost("documents/{docId:int}/verify")]
    [RequirePermission("Users.Approve")]
    public async Task<IActionResult> VerifyDocument(int docId) => await DecideDocument(docId, true, null);

    [HttpPost("documents/{docId:int}/reject")]
    [RequirePermission("Users.Approve")]
    public async Task<IActionResult> RejectDocument(int docId, string? reason) => await DecideDocument(docId, false, reason);

    private async Task<IActionResult> DecideDocument(int docId, bool approve, string? reason)
    {
        reason = Clean(reason, 300);
        if (!approve && reason.Length < 5) { FlashError("Enter a reason for the user."); return BackOr("/admin/users/documents"); }
        var d = await _db.QuerySingleAsync("SELECT UserId, DocType, Status FROM dbo.UserDocuments WHERE DocumentId = @docId AND IsDeleted = 0", new { docId });
        if (d is null) return NotFound();
        if (d.Str("Status") != "Under Review") { FlashError("This document has already been reviewed."); return BackOr("/admin/users/documents"); }
        var uid = d.Int("UserId");
        var verifiedNow = false;
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.UserDocuments SET Status = @st, ReviewedBy = @by, ReviewedUtc = SYSUTCDATETIME(), ReviewNote = @note WHERE DocumentId = @docId",
                new { docId, st = approve ? "Verified" : "Rejected", by = StaffId, note = approve ? null : reason }, tx);
            if (approve)
            {
                var types = (await _db.QueryAsync("SELECT DocType FROM dbo.UserDocuments WHERE UserId = @uid AND Status = N'Verified' AND IsDeleted = 0 AND (ExpiryDate IS NULL OR ExpiryDate >= CAST(SYSUTCDATETIME() AS date))", new { uid }, tx))
                    .Select(r => r.Str("DocType")).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool HasId(string side) => types.Any(t => t.EndsWith($"ID ({side})", StringComparison.OrdinalIgnoreCase)); // "National ID (front)" or legacy "Emirates ID (front)"
                var ok = types.Contains("Selfie") && ((HasId("front") && HasId("back")) || types.Contains("Passport"));
                if (ok)
                {
                    var n = await _db.ExecuteAsync("UPDATE dbo.Users SET IdentityVerified = 1, Status = CASE WHEN Status = N'Pending verification' THEN N'Active' ELSE Status END, UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @uid AND IdentityVerified = 0", new { uid }, tx);
                    verifiedNow = n > 0;
                }
            }
            await _audit.LogAsync(approve ? "Verified ID document" : "Rejected ID document", "Users", "U-" + uid, "Under Review", (approve ? "Verified " : "Rejected ") + d.Str("DocType") + (approve ? "" : " – " + reason), tx: tx);
            if (!approve) await _notify.NotifyUserAsync(uid, "document.rejected", "Customer", new Dictionary<string, string?> { ["reason"] = reason }, "/customer/verification", tx);
            if (verifiedNow) await _notify.NotifyUserAsync(uid, "document.verified", "Customer", new Dictionary<string, string?>(), "/customer/verification", tx);
        });
        Flash(approve ? (verifiedNow ? "Document verified. The user is now identity-verified." : "Document verified. More documents are needed to complete verification.") : "Document rejected and the user notified.");
        return BackOr("/admin/users/documents");
    }
}
