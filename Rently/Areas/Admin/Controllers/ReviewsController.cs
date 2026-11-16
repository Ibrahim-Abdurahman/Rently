using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

[Route("admin/reviews")]
public sealed class ReviewsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly ICommunityService _community;
    public ReviewsController(IDb db, IAuditService audit, ICommunityService community) { _db = db; _audit = audit; _community = community; }

    [HttpGet("")]
    [RequirePermission("Reviews.View")]
    public async Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Reviews",
            Select = @"SELECT r.ReviewId, r.BookingId, r.ListingId, r.Direction, r.ItemRating, r.Headline, r.Body, r.Status, r.CreatedUtc, b.BookingRef, l.Name AS ListingName, a.FullName AS AuthorName,
                       CASE r.Direction WHEN N'RenterToOwner' THEN N'Renter → owner' ELSE N'Owner → renter' END AS DirectionLabel,
                       (SELECT COUNT(1) FROM dbo.ReviewReports rr WHERE rr.ReviewId = r.ReviewId) AS Reports
                       FROM dbo.Reviews r JOIN dbo.Bookings b ON b.BookingId = r.BookingId JOIN dbo.Listings l ON l.ListingId = r.ListingId JOIN dbo.Users a ON a.UserId = r.AuthorUserId",
            Columns = new[]
            {
                new Col("Headline", "Review", SubKey: null), new Col("ItemRating", "Stars", ColKind.Number), new Col("DirectionLabel", "Direction"), new Col("AuthorName", "Author"),
                new Col("ListingName", "Item", LinkFormat: "/admin/listings/{ListingId}"), new Col("BookingRef", "Booking", LinkFormat: "/admin/bookings/{BookingId}"),
                new Col("Reports", "Reports", ColKind.Number), new Col("CreatedUtc", "Posted", ColKind.Date), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "r.Headline", "r.Body", "a.FullName", "l.Name", "b.BookingRef" },
            Filters = new[] { new Filter("stars", "Stars", "r.ItemRating", Opts("1", "2", "3", "4", "5")) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("reported", "Reported", new[] { "Reported" }), new StatusTab("published", "Published", new[] { "Published" }), new StatusTab("hidden", "Hidden", new[] { "Hidden", "Pending" }) },
            DefaultSort = "x.CreatedUtc DESC",
        };
        var ctx = HttpContext;
        var canEdit = await Can("Reviews.Edit");
        ViewData["Head"] = Head("Reviews and reports", "Hide reviews that break the rules; ratings are recalculated automatically.", "Reviews",
            actions: Link("/admin/reviews/reports", "Review reports"));
        ViewData["Table"] = new TableOptions
        {
            EmptyIcon = "star-half", EmptyTitle = "No reviews",
            Actions = r => !canEdit ? new HtmlString($"<span class=\"small text-muted\">{System.Net.WebUtility.HtmlEncode(r.Str("Body").Length > 60 ? r.Str("Body")[..60] + "…" : r.Str("Body"))}</span>") :
                r.Str("Status") is "Hidden" or "Pending"
                    ? PostButton(ctx, $"/admin/reviews/{r.Int("ReviewId")}/moderate?action=publish", "Publish", "btn-light", "Publish this review again?", "Reason")
                    : PostButton(ctx, $"/admin/reviews/{r.Int("ReviewId")}/moderate?action=hide", "Hide", "btn-outline-danger", $"Hide this review? “{r.Str("Headline")}” – {(r.Str("Body").Length > 140 ? r.Str("Body")[..140] + "…" : r.Str("Body"))}", "Reason (recorded)", true),
        };
        return await ListPage(def, ListView, null, "Reviews");
    }

    [HttpPost("{id:int}/moderate")]
    [RequirePermission("Reviews.Edit")]
    public async Task<IActionResult> Moderate(int id, [FromQuery] string action, string? reason)
    {
        if (action is not ("hide" or "publish")) return BadRequest();
        reason = Clean(reason, 1000);
        if (reason.Length < 5) { FlashError("Enter a reason."); return Redirect("/admin/reviews"); }
        var r = await _db.QuerySingleAsync("SELECT r.Status, r.ListingId, l.OwnerUserId FROM dbo.Reviews r JOIN dbo.Listings l ON l.ListingId = r.ListingId WHERE r.ReviewId = @id", new { id });
        if (r is null) return NotFound();
        var to = action == "hide" ? "Hidden" : "Published";
        await _db.ExecuteAsync("UPDATE dbo.Reviews SET Status = @to, UpdatedUtc = SYSUTCDATETIME() WHERE ReviewId = @id", new { id, to });
        await _db.ExecuteAsync("INSERT INTO dbo.ModerationActions (TargetType, TargetId, Decision, Reason, StaffId) VALUES (N'Review', @id, @to, @reason, @sid)", new { id, to, reason, sid = StaffId });
        await _community.RecalculateRatingsAsync(r.Int("ListingId"), r.IntOrNull("OwnerUserId"));
        await _audit.LogAsync(action == "hide" ? "Hid review" : "Published review", "Reviews", "RV-" + id, r.Str("Status"), to + " – " + reason);
        Flash(action == "hide" ? "Review hidden and ratings recalculated." : "Review published and ratings recalculated.");
        return Redirect("/admin/reviews" + (Request.Query.ContainsKey("returnStatus") ? "?status=" + Uri.EscapeDataString(Request.Query["returnStatus"].ToString()) : ""));
    }

    [HttpGet("reports")]
    [RequirePermission("Reviews.View")]
    public Task<IActionResult> Reports()
    {
        var def = new ListDef
        {
            Name = "Review reports",
            Select = @"SELECT rr.ReportId, rr.ReviewId, rr.Reason, rr.CreatedUtc, r.Headline, r.Status, u.FullName AS ReporterName
                       FROM dbo.ReviewReports rr JOIN dbo.Reviews r ON r.ReviewId = rr.ReviewId LEFT JOIN dbo.Users u ON u.UserId = rr.ReporterUserId",
            Columns = new[] { new Col("Headline", "Review"), new Col("Reason", "Reason given", Sortable: false), new Col("ReporterName", "Reported by"), new Col("CreatedUtc", "Reported", ColKind.DateTime), new Col("Status", "Review status", ColKind.Status) },
            SearchSql = new[] { "r.Headline", "rr.Reason", "u.FullName" },
            DefaultSort = "x.CreatedUtc DESC",
        };
        ViewData["Head"] = Head("Review reports", "Reports submitted by users. Moderate the review from the reviews list.", "Reviews and reports", "/admin/reviews");
        ViewData["Table"] = new TableOptions { RowHref = "/admin/reviews?status=reported", EmptyIcon = "flag", EmptyTitle = "No reports" };
        return ListPage(def, ListView, null, "Review reports");
    }
}
