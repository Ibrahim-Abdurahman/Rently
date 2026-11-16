using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class ListingDetailModel
{
    public required Row Listing { get; init; }
    public List<Row> Images { get; init; } = new();
    public List<Row> Specs { get; init; } = new();
    public List<Row> Charges { get; init; } = new();
    public List<Row> History { get; init; } = new();
    public List<Row> Reports { get; init; } = new();
    public List<Row> Bookings { get; init; } = new();
    public bool Featured { get; init; }
    public string CalendarJson { get; init; } = "{}";
}

public static class ListingAdminQueries
{
    public static async Task<string> CalendarJsonAsync(IDb db, Fmt fmt, int listingId)
    {
        var blocks = await db.QueryAsync(@"SELECT StartUtc, EndUtc, BlockType FROM dbo.AvailabilityBlocks WHERE ListingId = @listingId AND EndUtc > DATEADD(DAY, -31, SYSUTCDATETIME())
                                           AND (BlockType <> N'Reservation' OR ExpiresUtc > SYSUTCDATETIME())", new { listingId });
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            blocks = blocks.Select(b => new
            {
                s = fmt.Local(b.Date("StartUtc")).ToString("yyyy-MM-dd"),
                e = fmt.Local(b.Date("EndUtc").AddSeconds(-1)).ToString("yyyy-MM-dd"),
                t = b.Str("BlockType"),
            })
        });
    }
}

[Route("admin/listings")]
public sealed class ListingsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly Fmt _fmt;
    public ListingsController(IDb db, IAuditService audit, INotificationService notify, Fmt fmt) { _db = db; _audit = audit; _notify = notify; _fmt = fmt; }

    [HttpGet("")]
    [RequirePermission("Listings.View")]
    public async Task<IActionResult> Index()
    {
        var cats = (await _db.QueryAsync("SELECT CategoryId, Name FROM dbo.Categories WHERE IsDeleted = 0 ORDER BY SortOrder")).Select(c => (c.Int("CategoryId").ToString(), c.Str("Name"))).ToList();
        var def = new ListDef
        {
            Name = "Listings",
            Select = @"SELECT l.ListingId, l.PublicRef, l.Name, l.OwnerType, l.Status, l.DailyPrice, l.Deposit, l.Emirate, l.Rating, l.BookingCount, l.CreatedUtc, l.UpdatedUtc, c.Name AS CategoryName,
                       COALESCE(mp.DisplayName, rl.Name, N'Rently') AS OwnerName, img.FileId AS Img, img.StaticPath AS ImgPath,
                       CASE WHEN l.IsReported = 1 THEN N'Reported' ELSE l.Status END AS Tab
                       FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId
                       LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = l.RentlyLocationId
                       OUTER APPLY (SELECT TOP 1 FileId, StaticPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img",
            Where = "l.IsDeleted = 0",
            Columns = new[]
            {
                new Col("Name", "Listing", ColKind.Item, SubKey: "PublicRef", ImageKey: "Img"), new Col("CategoryName", "Category"), new Col("OwnerName", "Owner"),
                new Col("OwnerType", "Ownership", ColKind.Ownership), new Col("Emirate", "Emirate"), new Col("DailyPrice", "Per day", ColKind.Money),
                new Col("BookingCount", "Bookings", ColKind.Number), new Col("UpdatedUtc", "Updated", ColKind.Date), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "l.Name", "l.PublicRef", "l.Brand", "mp.DisplayName" },
            Filters = new[] { new Filter("cat", "Category", "l.CategoryId", cats), new Filter("owner", "Ownership", "l.OwnerType", OwnerTypes), new Filter("emirate", "Emirate", "l.Emirate", Opts(SettingsCatalog.Emirates)) },
            StatusSql = "Tab",
            Tabs = new[]
            {
                new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("pending", "Awaiting approval", new[] { "Pending Approval" }), new StatusTab("published", "Published", new[] { "Published" }),
                new StatusTab("rejected", "Rejected", new[] { "Rejected" }), new StatusTab("suspended", "Suspended / hidden", new[] { "Suspended", "Hidden" }),
                new StatusTab("unavailable", "Unavailable", new[] { "Temporarily Unavailable", "Unavailable", "Maintenance", "Damaged", "Archived", "Draft" }), new StatusTab("reported", "Reported", new[] { "Reported" }),
            },
            DefaultSort = "x.UpdatedUtc DESC",
            DateSql = "l.CreatedUtc",
        };
        ViewData["Head"] = Head("All listings", "Member-owned and Rently-owned items.", "Listings", actions: Link("/admin/inventory/new", "Add Rently-owned item"));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/listings/{ListingId}", SearchPlaceholder = "Name, reference, brand or member…", EmptyIcon = "grid" };
        return await ListPage(def, ListView, null, "Listings");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Listings.View")]
    public async Task<IActionResult> Details(int id)
    {
        var l = await _db.QuerySingleAsync(@"SELECT l.*, c.Name AS CategoryName, s.Name AS SubcategoryName, mp.DisplayName AS OwnerName, u.Email AS OwnerEmail, rl.Name AS LocationName, ml.Name AS MemberLocationName, ml.Address AS MemberLocationAddress
                                             FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId LEFT JOIN dbo.Subcategories s ON s.SubcategoryId = l.SubcategoryId
                                             LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId LEFT JOIN dbo.Users u ON u.UserId = l.OwnerUserId
                                             LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = l.RentlyLocationId LEFT JOIN dbo.MemberLocations ml ON ml.MemberLocationId = l.MemberLocationId
                                             WHERE l.ListingId = @id AND l.IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        return View(new ListingDetailModel
        {
            Listing = l,
            Images = await _db.QueryAsync("SELECT ImageId, FileId, StaticPath FROM dbo.ListingImages WHERE ListingId = @id ORDER BY SortOrder", new { id }),
            Specs = await _db.QueryAsync("SELECT Name, Value FROM dbo.ListingSpecifications WHERE ListingId = @id ORDER BY SortOrder", new { id }),
            Charges = await _db.QueryAsync("SELECT Name, Amount, Basis FROM dbo.ListingAdditionalCharges WHERE ListingId = @id", new { id }),
            History = await _db.QueryAsync("SELECT TOP 50 * FROM dbo.ListingStatusHistory WHERE ListingId = @id ORDER BY Id DESC", new { id }),
            Reports = await _db.QueryAsync("SELECT r.*, u.FullName AS ReporterName FROM dbo.ListingReports r LEFT JOIN dbo.Users u ON u.UserId = r.ReporterUserId WHERE r.ListingId = @id ORDER BY r.ReportId DESC", new { id }),
            Bookings = await _db.QueryAsync("SELECT TOP 20 b.BookingId, b.BookingRef, b.Status, b.StartUtc, b.EndUtc, b.TotalAmount, u.FullName FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.RenterUserId WHERE b.ListingId = @id ORDER BY b.BookingId DESC", new { id }),
            Featured = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.FeaturedListings WHERE ListingId = @id", new { id }) > 0,
            CalendarJson = await ListingAdminQueries.CalendarJsonAsync(_db, _fmt, id),
        });
    }

    [HttpPost("{id:int}/approve")]
    [RequirePermission("Listings.Approve")]
    public async Task<IActionResult> Approve(int id)
    {
        var l = await _db.QuerySingleAsync("SELECT Status, Name, OwnerUserId FROM dbo.Listings WHERE ListingId = @id AND IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        if (l.Str("Status") != "Pending Approval") { FlashError("Only listings awaiting approval can be approved."); return Redirect($"/admin/listings/{id}"); }
        var imgs = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.ListingImages WHERE ListingId = @id", new { id });
        if (imgs == 0) { FlashError("A listing needs at least one photo before it can be published."); return Redirect($"/admin/listings/{id}"); }
        await ChangeListingStatusAsync(_db, _audit, id, "Published", "Approved", CurrentActor);
        await _db.ExecuteAsync("UPDATE dbo.Listings SET StatusReason = NULL WHERE ListingId = @id", new { id });
        if (l.IntOrNull("OwnerUserId") is { } o) await _notify.NotifyUserAsync(o, "listing.approved", "Member", new Dictionary<string, string?> { ["item"] = l.Str("Name") }, $"/member/listings/{id}");
        Flash("Listing approved and published.");
        return BackOr($"/admin/listings/{id}");
    }

    [HttpPost("{id:int}/reject")]
    [RequirePermission("Listings.Approve")]
    public async Task<IActionResult> Reject(int id, string? reason)
    {
        reason = Clean(reason, 600);
        if (reason.Length < 10) { FlashError("Tell the member what to change (at least 10 characters)."); return Redirect($"/admin/listings/{id}"); }
        var l = await _db.QuerySingleAsync("SELECT Status, Name, OwnerUserId FROM dbo.Listings WHERE ListingId = @id AND IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        if (l.Str("Status") != "Pending Approval") { FlashError("Only listings awaiting approval can be rejected."); return Redirect($"/admin/listings/{id}"); }
        await ChangeListingStatusAsync(_db, _audit, id, "Rejected", reason, CurrentActor);
        if (l.IntOrNull("OwnerUserId") is { } o) await _notify.NotifyUserAsync(o, "listing.rejected", "Member", new Dictionary<string, string?> { ["item"] = l.Str("Name"), ["reason"] = reason }, $"/member/listings/{id}");
        Flash("Listing rejected and the member told what to change.");
        return Redirect($"/admin/listings/{id}");
    }

    [HttpPost("{id:int}/status")]
    [RequirePermission("Listings.Edit")]
    public async Task<IActionResult> SetStatus(int id, string status, string? reason)
    {
        var allowed = new[] { "Suspended", "Hidden", "Published" };
        reason = Clean(reason, 600);
        if (!allowed.Contains(status)) { FlashError("Choose a valid status."); return Redirect($"/admin/listings/{id}"); }
        if (reason.Length < 5) { FlashError("Enter a reason."); return Redirect($"/admin/listings/{id}"); }
        var l = await _db.QuerySingleAsync("SELECT Status, Name, OwnerUserId, OwnerType FROM dbo.Listings WHERE ListingId = @id AND IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        if (status == "Published" && l.Str("Status") is not ("Suspended" or "Hidden")) { FlashError("Only suspended or hidden listings can be restored here."); return Redirect($"/admin/listings/{id}"); }
        if (status == "Published" && l.Str("OwnerType") == "M" && await _db.ScalarAsync<string>("SELECT Status FROM dbo.MemberProfiles WHERE UserId = @o", new { o = l.IntOrNull("OwnerUserId") }) == "Suspended")
        { FlashError("The owner is suspended. Reinstate the member first."); return Redirect($"/admin/listings/{id}"); }
        await ChangeListingStatusAsync(_db, _audit, id, status, reason, CurrentActor);
        if (l.IntOrNull("OwnerUserId") is { } o && status != "Published")
            await _notify.NotifyUserAsync(o, "listing.status_changed", "Member", new Dictionary<string, string?> { ["item"] = l.Str("Name"), ["status"] = status.ToLowerInvariant(), ["reason"] = reason }, $"/member/listings/{id}");
        Flash($"Listing is now {status.ToLowerInvariant()}. Existing bookings are not affected.");
        return Redirect($"/admin/listings/{id}");
    }

    [HttpPost("{id:int}/feature")]
    [RequirePermission("Listings.Edit")]
    public async Task<IActionResult> Feature(int id, bool on, DateTime? until)
    {
        if (on)
        {
            if (await _db.ScalarAsync<string>("SELECT Status FROM dbo.Listings WHERE ListingId = @id AND IsDeleted = 0", new { id }) != "Published") { FlashError("Only published listings can be featured."); return Redirect($"/admin/listings/{id}"); }
            await _db.ExecuteAsync(@"IF EXISTS (SELECT 1 FROM dbo.FeaturedListings WHERE ListingId = @id) UPDATE dbo.FeaturedListings SET FeaturedUntil = @until WHERE ListingId = @id
                                     ELSE INSERT INTO dbo.FeaturedListings (ListingId, SortOrder, FeaturedUntil) VALUES (@id, (SELECT COALESCE(MAX(SortOrder), 0) + 1 FROM dbo.FeaturedListings), @until)", new { id, until = until?.Date });
        }
        else await _db.ExecuteAsync("DELETE FROM dbo.FeaturedListings WHERE ListingId = @id", new { id });
        await _audit.LogAsync(on ? "Featured listing" : "Removed listing from featured", "Listings", "RN-" + id, null, on ? "until " + (until?.ToString("yyyy-MM-dd") ?? "removed manually") : null);
        Flash(on ? "Listing featured on the homepage." : "Listing removed from featured.");
        return Redirect($"/admin/listings/{id}");
    }

    [HttpPost("reports/{reportId:int}/resolve")]
    [RequirePermission("Listings.Edit")]
    public async Task<IActionResult> ResolveReport(int reportId, string? reason)
    {
        reason = Clean(reason, 600);
        if (reason.Length < 5) { FlashError("Describe how the report was resolved."); return BackOr("/admin/listings?status=reported"); }
        var r = await _db.QuerySingleAsync("SELECT ListingId, Status FROM dbo.ListingReports WHERE ReportId = @reportId", new { reportId });
        if (r is null) return NotFound();
        var lid = r.Int("ListingId");
        await _db.ExecuteAsync(@"UPDATE dbo.ListingReports SET Status = N'Resolved', Resolution = @reason, ResolvedBy = @sid, ResolvedUtc = SYSUTCDATETIME() WHERE ReportId = @reportId;
                                 UPDATE dbo.Listings SET IsReported = CASE WHEN EXISTS (SELECT 1 FROM dbo.ListingReports WHERE ListingId = @lid AND Status <> N'Resolved') THEN 1 ELSE 0 END WHERE ListingId = @lid",
            new { reportId, reason, sid = StaffId, lid });
        await _audit.LogAsync("Resolved listing report", "Listings", "RN-" + lid, r.Str("Status"), "Resolved – " + reason);
        Flash("Report resolved.");
        return BackOr($"/admin/listings/{lid}");
    }
}
