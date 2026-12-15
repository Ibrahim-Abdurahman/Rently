using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin;

[Route("admin/cms")]
public sealed class CmsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IMemoryCache _cache;
    private readonly Fmt _fmt;
    public CmsController(IDb db, IAuditService audit, IMemoryCache cache, Fmt fmt) { _db = db; _audit = audit; _cache = cache; _fmt = fmt; }

    private const string V = "~/Areas/Admin/Views/Cms/";
    public static readonly string[] FooterColumns = { "Rent", "Earn", "Help", "Policies" };
    public static readonly string[] FaqCategories = { "Renting", "Payments", "Members", "Safety", "Account" };
    public static readonly string[] Placements = { "Hero", "Promo" };
    public static readonly string[] AppliesTo = { "All items", "Rently-owned items", "Category" };

    private string? F(string key, int max) { var v = Request.Form[key].ToString().Trim(); return v.Length == 0 ? null : v.Length > max ? v[..max] : v; }
    private int I(string key, int fallback = 0) => int.TryParse(Request.Form[key], out var i) ? i : fallback;
    private bool B(string key) => Request.Form[key].Any(v => v is "true" or "on");
    private DateTime? D(string key) => DateTime.TryParseExact(Request.Form[key], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    private IActionResult Back(string url) => LocalRedirect(url);

    [HttpGet("")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Index()
    {
        var counts = await _db.QuerySingleAsync(@"SELECT (SELECT COUNT(1) FROM dbo.WebsitePages WHERE IsDeleted = 0) AS Pages, (SELECT COUNT(1) FROM dbo.HomepageSections) AS Sections,
            (SELECT COUNT(1) FROM dbo.HomepageBanners WHERE IsDeleted = 0) AS Banners, (SELECT COUNT(1) FROM dbo.FeaturedCategories) + (SELECT COUNT(1) FROM dbo.FeaturedListings) AS Featured,
            (SELECT COUNT(1) FROM dbo.Promotions) AS Promotions, (SELECT COUNT(1) FROM dbo.Faq WHERE IsDeleted = 0) AS Faq, (SELECT COUNT(1) FROM dbo.FooterLinks) AS Footer");
        return View(V + "Index.cshtml", counts ?? new Row());
    }

    // ---------------------------------------------------------------- Pages
    [HttpGet("pages")]
    [RequirePermission("Cms.View")]
    public Task<IActionResult> Pages()
    {
        var def = new ListDef
        {
            Name = "Website pages",
            Select = "SELECT p.PageId, p.Slug, p.Title, CASE WHEN p.TitleAr IS NOT NULL AND p.BodyAr IS NOT NULL THEN N'Yes' ELSE N'No' END AS HasArabic, p.Status, p.FooterColumn, p.Version, p.IsSystem, p.UpdatedUtc, p.UpdatedBy FROM dbo.WebsitePages p",
            Where = "p.IsDeleted = 0",
            Columns = new[] { new Col("Title", "Title", LinkFormat: "/admin/cms/pages/{PageId}"), new Col("Slug", "Address"), new Col("HasArabic", "Arabic"), new Col("Status", "Status", ColKind.Status), new Col("FooterColumn", "Footer column"),
                new Col("Version", "Version", ColKind.Number), new Col("IsSystem", "System page", ColKind.Bool), new Col("UpdatedUtc", "Updated", ColKind.DateTime), new Col("UpdatedBy", "By") },
            SearchSql = new[] { "p.Title", "p.Slug" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("published", "Published", new[] { "Published" }), new StatusTab("draft", "Draft", new[] { "Draft" }), new StatusTab("scheduled", "Scheduled", new[] { "Scheduled" }) },
            DefaultSort = "x.Title ASC",
        };
        ViewData["Head"] = new PageHead("Website pages", "Policies and information pages shown at /p/{address}.", new[] { Fin.Home, new Crumb("Website content", "/admin/cms"), new Crumb("Pages") }, Fin.Links(("New page", "/admin/cms/pages/new", "primary")));
        ViewData["Table"] = new TableOptions { EmptyTitle = "No pages", EmptyIcon = "file-earmark-text" };
        return ListPage(def, Fin.ListView, title: "Website pages");
    }

    [HttpGet("pages/new")]
    [RequirePermission("Cms.Create")]
    public IActionResult NewPage() => View(V + "Page.cshtml", new FinDetail { Main = new Row { ["PageId"] = 0, ["Status"] = "Draft" } });

    [HttpGet("pages/{id:int}")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Page(int id)
    {
        var p = await _db.QuerySingleAsync("SELECT * FROM dbo.WebsitePages WHERE PageId = @id AND IsDeleted = 0", new { id });
        if (p is null) return NotFound();
        return View(V + "Page.cshtml", new FinDetail { Main = p, Lists = { ["versions"] = await _db.QueryAsync("SELECT Id, Version, Title, CreatedBy, CreatedUtc FROM dbo.WebsitePageVersions WHERE PageId = @id ORDER BY Version DESC", new { id }) } });
    }

    [HttpGet("pages/{id:int}/preview")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Preview(int id)
    {
        var p = await _db.QuerySingleAsync("SELECT * FROM dbo.WebsitePages WHERE PageId = @id AND IsDeleted = 0", new { id });
        return p is null ? NotFound() : View(V + "Preview.cshtml", p);
    }

    /// <summary>Adding new content needs Cms.Create; Cms.Edit alone only changes existing content.</summary>
    private IActionResult CreateDenied() { Response.StatusCode = 403; return View("~/Views/Error/AccessDenied.cshtml"); }

    /// <summary>Re-shows the page editor after a validation error with the posted values, keeping the saved page's system flag, version and history.</summary>
    private async Task<IActionResult> PageForm(int id, Row row)
    {
        var lists = new Dictionary<string, List<Row>>();
        if (id > 0 && await _db.QuerySingleAsync("SELECT * FROM dbo.WebsitePages WHERE PageId = @id AND IsDeleted = 0", new { id }) is { } saved)
        {
            foreach (var k in saved.Keys) if (!row.ContainsKey(k)) row[k] = saved[k];
            lists["versions"] = await _db.QueryAsync("SELECT Id, Version, Title, CreatedBy, CreatedUtc FROM dbo.WebsitePageVersions WHERE PageId = @id ORDER BY Version DESC", new { id });
        }
        var vm = new FinDetail { Main = row };
        foreach (var (k, v) in lists) vm.Lists[k] = v;
        return View(V + "Page.cshtml", vm);
    }

    [HttpPost("pages/{id:int}")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> SavePage(int id)
    {
        var slug = (F("Slug", 80) ?? "").ToLowerInvariant();
        var title = F("Title", 150) ?? "";
        var body = HtmlSanitizer.Sanitize(Request.Form["Body"].ToString());
        var bodyArRaw = HtmlSanitizer.Sanitize(Request.Form["BodyAr"].ToString());
        string? bodyAr = bodyArRaw.Trim().Length > 0 ? bodyArRaw : null;
        var status = F("Status", 20);
        DateTime? publishAt = null;
        if (status is not ("Draft" or "Published" or "Scheduled")) status = "Draft";
        if (!Regex.IsMatch(slug, "^[a-z0-9]+(-[a-z0-9]+)*$")) ModelState.AddModelError("Slug", "Address uses lower-case letters, numbers and hyphens, e.g. rental-policy.");
        if (title.Length < 2) ModelState.AddModelError("Title", "Enter a title.");
        if (body.Length < 10) ModelState.AddModelError("Body", "Write the page content.");
        if (status == "Scheduled")
        {
            if (Fin.TryLocal(Request.Form["PublishAt"], out var local) && _fmt.ToUtc(local) > DateTime.UtcNow) publishAt = _fmt.ToUtc(local);
            else ModelState.AddModelError("PublishAt", "Choose a future publish date and time.");
        }
        var footer = F("FooterColumn", 30);
        if (footer is not null && !FooterColumns.Contains(footer)) footer = null;
        var row = new Row { ["PageId"] = id, ["Slug"] = slug, ["Title"] = title, ["Intro"] = F("Intro", 500), ["Body"] = body, ["MetaTitle"] = F("MetaTitle", 120), ["MetaDescription"] = F("MetaDescription", 300), ["Status"] = status, ["PublishAtUtc"] = publishAt, ["FooterColumn"] = footer, ["TitleAr"] = F("TitleAr", 150), ["IntroAr"] = F("IntroAr", 500), ["BodyAr"] = bodyAr };
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.WebsitePages WHERE Slug = @slug AND PageId <> @id", new { slug, id }) > 0) ModelState.AddModelError("Slug", "Another page already uses this address.");
        if (!ModelState.IsValid) return await PageForm(id, row);
        var by = User.DisplayName();
        var args = new { id, slug, title, intro = row.StrOrNull("Intro"), body, titleAr = row.StrOrNull("TitleAr"), introAr = row.StrOrNull("IntroAr"), bodyAr, mt = row.StrOrNull("MetaTitle"), md = row.StrOrNull("MetaDescription"), status, publishAt, footer, by };
        if (id == 0)
        {
            if (!await Can("Cms.Create")) return Forbid();
            id = await _db.InTransactionAsync(async tx =>
            {
                var nid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.WebsitePages (Slug, Title, Intro, Body, TitleAr, IntroAr, BodyAr, MetaTitle, MetaDescription, Status, PublishAtUtc, FooterColumn, UpdatedBy) OUTPUT INSERTED.PageId
                    VALUES (@slug, @title, @intro, @body, @titleAr, @introAr, @bodyAr, @mt, @md, @status, @publishAt, @footer, @by)", args, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.WebsitePageVersions (PageId, Version, Title, Body, CreatedBy) VALUES (@nid, 1, @title, @body, @by)", new { nid, title, body, by }, tx);
                return nid;
            });
            await _audit.LogAsync("Created page", "Cms", "/p/" + slug, null, status);
        }
        else
        {
            var old = await _db.QuerySingleAsync("SELECT Slug, Status, Version, IsSystem FROM dbo.WebsitePages WHERE PageId = @id AND IsDeleted = 0", new { id });
            if (old is null) return NotFound();
            if (old.Bool("IsSystem") && old.Str("Slug") != slug) { ModelState.AddModelError("Slug", "System pages keep their address because the site links to them."); return await PageForm(id, row); }
            await _db.InTransactionAsync(async tx =>
            {
                await _db.ExecuteAsync(@"UPDATE dbo.WebsitePages SET Slug = @slug, Title = @title, Intro = @intro, Body = @body, TitleAr = @titleAr, IntroAr = @introAr, BodyAr = @bodyAr, MetaTitle = @mt, MetaDescription = @md, Status = @status, PublishAtUtc = @publishAt,
                    FooterColumn = @footer, Version = Version + 1, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE PageId = @id", args, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.WebsitePageVersions (PageId, Version, Title, Body, CreatedBy) SELECT PageId, Version, Title, Body, @by FROM dbo.WebsitePages WHERE PageId = @id", new { id, by }, tx);
            });
            await _audit.LogAsync("Edited page", "Cms", "/p/" + slug, $"v{old.Int("Version")} {old.Str("Status")}", $"v{old.Int("Version") + 1} {status}{(bodyAr is null ? "" : " (with Arabic)")}");
        }
        Flash(status == "Published" ? "Page saved and published." : "Page saved.");
        return LocalRedirect($"/admin/cms/pages/{id}");
    }

    [HttpPost("pages/{id:int}/restore/{versionId:int}")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> Restore(int id, int versionId)
    {
        var v = await _db.QuerySingleAsync("SELECT Version, Title, Body FROM dbo.WebsitePageVersions WHERE Id = @versionId AND PageId = @id", new { versionId, id });
        if (v is null) return NotFound();
        var by = User.DisplayName();
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.WebsitePages SET Title = @t, Body = @b, Version = Version + 1, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE PageId = @id", new { id, t = v.Str("Title"), b = HtmlSanitizer.Sanitize(v.Str("Body")), by }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.WebsitePageVersions (PageId, Version, Title, Body, CreatedBy) SELECT PageId, Version, Title, Body, @by FROM dbo.WebsitePages WHERE PageId = @id", new { id, by }, tx);
        });
        await _audit.LogAsync("Restored page version", "Cms", "PG-" + id, null, "v" + v.Int("Version"));
        Flash($"Version {v.Int("Version")} restored as a new version.");
        return LocalRedirect($"/admin/cms/pages/{id}");
    }

    [HttpPost("pages/{id:int}/delete")]
    [RequirePermission("Cms.Delete")]
    public async Task<IActionResult> DeletePage(int id)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.WebsitePages SET IsDeleted = 1, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE PageId = @id AND IsSystem = 0 AND IsDeleted = 0", new { id, by = User.DisplayName() });
        if (n == 0) { FlashError("System pages can't be deleted. Set them to Draft instead."); return LocalRedirect($"/admin/cms/pages/{id}"); }
        await _audit.LogAsync("Deleted page", "Cms", "PG-" + id);
        Flash("Page deleted.");
        return LocalRedirect("/admin/cms/pages");
    }

    // ---------------------------------------------------------------- Homepage sections
    [HttpGet("homepage")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Homepage() => View(V + "Homepage.cshtml", await _db.QueryAsync("SELECT * FROM dbo.HomepageSections ORDER BY SortOrder"));

    [HttpPost("homepage")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> SaveHomepage()
    {
        var rows = await _db.QueryAsync("SELECT SectionKey, Title, IsVisible, SortOrder FROM dbo.HomepageSections");
        var changed = 0;
        foreach (var r in rows)
        {
            var k = r.Str("SectionKey");
            var title = F("title_" + k, 150) ?? r.Str("Title");
            var sub = F("sub_" + k, 300);
            var titleAr = F("titleAr_" + k, 150);
            var subAr = F("subAr_" + k, 300);
            var visible = B("vis_" + k);
            var order = Math.Clamp(I("order_" + k, r.Int("SortOrder")), 0, 99);
            changed += await _db.ExecuteAsync("UPDATE dbo.HomepageSections SET Title = @title, Subtitle = @sub, TitleAr = @titleAr, SubtitleAr = @subAr, IsVisible = @visible, SortOrder = @order WHERE SectionKey = @k", new { k, title, sub, titleAr, subAr, visible, order });
        }
        await _audit.LogAsync("Edited homepage sections", "Cms", "Homepage", null, $"{changed} sections saved");
        Flash("Homepage sections saved.");
        return LocalRedirect("/admin/cms/homepage");
    }

    // ---------------------------------------------------------------- Banners
    [HttpGet("banners")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Banners() => View(V + "Banners.cshtml", await _db.QueryAsync("SELECT * FROM dbo.HomepageBanners WHERE IsDeleted = 0 ORDER BY Placement, SortOrder, BannerId"));

    [HttpGet("banners/{id:int}")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Banner(int id)
    {
        var b = id == 0 ? new Row { ["BannerId"] = 0, ["Placement"] = "Promo", ["Status"] = "Draft", ["Audience"] = "Everyone" } : await _db.QuerySingleAsync("SELECT * FROM dbo.HomepageBanners WHERE BannerId = @id AND IsDeleted = 0", new { id });
        return b is null ? NotFound() : View(V + "Banner.cshtml", b);
    }

    [HttpPost("banners/{id:int}")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> SaveBanner(int id, [FromServices] IFileStorage files)
    {
        if (id == 0 && !await Can("Cms.Create")) return CreateDenied();
        var title = F("Title", 120) ?? ""; var link = F("LinkUrl", 300) ?? "";
        var placement = F("Placement", 40); var status = F("Status", 20) == "Published" ? "Published" : "Draft";
        var start = D("StartDate"); var end = D("EndDate");
        var audience = F("Audience", 30) is "Everyone" or "Logged-in customers" or "Members" ? F("Audience", 30) : "Everyone";
        if (title.Length < 2) ModelState.AddModelError("Title", "Enter a title.");
        if (!HtmlSanitizer.IsSafeUrl(link)) ModelState.AddModelError("LinkUrl", "Enter a link starting with / or https://.");
        if (!Placements.Contains(placement)) ModelState.AddModelError("Placement", "Choose a placement.");
        if (start is not null && end is not null && end < start) ModelState.AddModelError("EndDate", "The end date must be after the start date.");
        var row = new Row { ["BannerId"] = id, ["Title"] = title, ["Subtitle"] = F("Subtitle", 300), ["TitleAr"] = F("TitleAr", 120), ["SubtitleAr"] = F("SubtitleAr", 300), ["PromoCode"] = F("PromoCode", 30)?.ToUpperInvariant(), ["LinkUrl"] = link, ["Placement"] = placement, ["StartDate"] = start, ["EndDate"] = end, ["Audience"] = audience, ["Status"] = status, ["SortOrder"] = I("SortOrder") };
        Guid? fileId = null;
        var upload = Request.Form.Files["Image"];
        if (ModelState.IsValid && upload is { Length: > 0 })
        {
            try { fileId = (await files.SaveAsync(upload, "banner", false, null, StaffId)).FileId; }
            catch (BusinessException ex) { ModelState.AddModelError("Image", ex.Message); }
        }
        if (!ModelState.IsValid) return View(V + "Banner.cshtml", row);
        var args = new { id, title, sub = row.StrOrNull("Subtitle"), titleAr = row.StrOrNull("TitleAr"), subAr = row.StrOrNull("SubtitleAr"), promo = row.StrOrNull("PromoCode"), link, placement, fileId, start, end, audience, status, order = row.Int("SortOrder") };
        if (id == 0)
        {
            id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.HomepageBanners (Title, Subtitle, TitleAr, SubtitleAr, PromoCode, LinkUrl, Placement, FileId, StartDate, EndDate, Audience, Status, SortOrder) OUTPUT INSERTED.BannerId
                VALUES (@title, @sub, @titleAr, @subAr, @promo, @link, @placement, @fileId, @start, @end, @audience, @status, @order)", args);
            await _audit.LogAsync("Created banner", "Cms", "BN-" + id, null, title);
        }
        else
        {
            await _db.ExecuteAsync(@"UPDATE dbo.HomepageBanners SET Title = @title, Subtitle = @sub, TitleAr = @titleAr, SubtitleAr = @subAr, PromoCode = @promo, LinkUrl = @link, Placement = @placement, FileId = COALESCE(@fileId, FileId),
                StartDate = @start, EndDate = @end, Audience = @audience, Status = @status, SortOrder = @order WHERE BannerId = @id AND IsDeleted = 0", args);
            await _audit.LogAsync("Edited banner", "Cms", "BN-" + id, null, $"{title} ({status})");
        }
        Flash("Banner saved.");
        return LocalRedirect("/admin/cms/banners");
    }

    [HttpPost("banners/{id:int}/delete")]
    [RequirePermission("Cms.Delete")]
    public async Task<IActionResult> DeleteBanner(int id)
    {
        await _db.ExecuteAsync("UPDATE dbo.HomepageBanners SET IsDeleted = 1 WHERE BannerId = @id", new { id });
        await _audit.LogAsync("Deleted banner", "Cms", "BN-" + id);
        Flash("Banner deleted.");
        return LocalRedirect("/admin/cms/banners");
    }

    // ---------------------------------------------------------------- Featured
    [HttpGet("featured")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Featured()
    {
        var m = new FinDetail
        {
            Main = new Row(),
            Lists =
            {
                ["cats"] = await _db.QueryAsync("SELECT f.CategoryId, c.Name, c.Slug, f.SortOrder, f.FeaturedUntil FROM dbo.FeaturedCategories f JOIN dbo.Categories c ON c.CategoryId = f.CategoryId ORDER BY f.SortOrder"),
                ["listings"] = await _db.QueryAsync("SELECT f.ListingId, l.Name, l.PublicRef, l.Status, l.OwnerType, f.SortOrder, f.FeaturedUntil FROM dbo.FeaturedListings f JOIN dbo.Listings l ON l.ListingId = f.ListingId ORDER BY f.SortOrder"),
                ["allcats"] = await _db.QueryAsync("SELECT CategoryId, Name FROM dbo.Categories WHERE IsDeleted = 0 AND CategoryId NOT IN (SELECT CategoryId FROM dbo.FeaturedCategories) ORDER BY Name"),
            }
        };
        return View(V + "Featured.cshtml", m);
    }

    [HttpPost("featured/category")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> FeatureCategory()
    {
        var cid = I("CategoryId");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Categories WHERE CategoryId = @cid AND IsDeleted = 0", new { cid }) == 0) { FlashError("Choose a category."); return Back("/admin/cms/featured"); }
        await _db.ExecuteAsync("IF NOT EXISTS (SELECT 1 FROM dbo.FeaturedCategories WHERE CategoryId = @cid) INSERT INTO dbo.FeaturedCategories (CategoryId, SortOrder, FeaturedUntil) VALUES (@cid, @o, @u)",
            new { cid, o = I("SortOrder"), u = D("FeaturedUntil") });
        await _db.ExecuteAsync("UPDATE dbo.Categories SET IsFeatured = 1 WHERE CategoryId = @cid", new { cid });
        await _audit.LogAsync("Featured category", "Cms", "C-" + cid);
        Flash("Category featured on the homepage.");
        return Back("/admin/cms/featured");
    }

    [HttpPost("featured/listing")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> FeatureListing()
    {
        var reference = (F("ListingRef", 20) ?? "").ToUpperInvariant().Replace("RN-", "");
        if (!int.TryParse(reference, out var lid) || await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE ListingId = @lid AND Status = N'Published' AND IsDeleted = 0", new { lid }) == 0)
        { FlashError("Enter the reference of a published listing, e.g. RN-1042."); return Back("/admin/cms/featured"); }
        await _db.ExecuteAsync("IF NOT EXISTS (SELECT 1 FROM dbo.FeaturedListings WHERE ListingId = @lid) INSERT INTO dbo.FeaturedListings (ListingId, SortOrder, FeaturedUntil) VALUES (@lid, @o, @u)",
            new { lid, o = I("SortOrder"), u = D("FeaturedUntil") });
        await _audit.LogAsync("Featured listing", "Cms", "RN-" + lid);
        Flash("Listing featured.");
        return Back("/admin/cms/featured");
    }

    [HttpPost("featured/remove")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> Unfeature()
    {
        var kind = F("Kind", 10); var id = I("Id");
        if (kind == "category")
        {
            await _db.ExecuteAsync("DELETE FROM dbo.FeaturedCategories WHERE CategoryId = @id; UPDATE dbo.Categories SET IsFeatured = 0 WHERE CategoryId = @id", new { id });
            await _audit.LogAsync("Removed featured category", "Cms", "C-" + id);
        }
        else
        {
            await _db.ExecuteAsync("DELETE FROM dbo.FeaturedListings WHERE ListingId = @id", new { id });
            await _audit.LogAsync("Removed featured listing", "Cms", "RN-" + id);
        }
        Flash("Removed from featured.");
        return Back("/admin/cms/featured");
    }

    // ---------------------------------------------------------------- Promotions
    [HttpGet("promotions")]
    [RequirePermission("Cms.View")]
    public Task<IActionResult> Promotions()
    {
        var def = new ListDef
        {
            Name = "Promotions",
            Select = @"SELECT p.PromotionId, p.Name, p.Code, CASE WHEN p.DiscountType = N'Percent' THEN CAST(p.DiscountValue AS nvarchar(20)) + N'%' ELSE N'" + new string(_fmt.Currency.Where(char.IsLetter).Take(3).ToArray()) + @" ' + CAST(p.DiscountValue AS nvarchar(20)) END AS Discount,
                       p.AppliesTo, p.StartDate, p.EndDate, p.Uses, CASE WHEN p.Status = N'Active' AND p.EndDate < CAST(SYSUTCDATETIME() AS date) THEN N'Expired' ELSE p.Status END AS Status FROM dbo.Promotions p",
            Columns = new[] { new Col("Name", "Promotion", LinkFormat: "/admin/cms/promotions/{PromotionId}"), new Col("Code", "Code"), new Col("Discount", "Discount", Sortable: false), new Col("AppliesTo", "Applies to"),
                new Col("StartDate", "From", ColKind.Date), new Col("EndDate", "To", ColKind.Date), new Col("Uses", "Uses", ColKind.Number), new Col("Status", "Status", ColKind.Status) },
            SearchSql = new[] { "p.Name", "p.Code" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("active", "Active", new[] { "Active" }), new StatusTab("paused", "Paused", new[] { "Paused" }), new StatusTab("expired", "Expired", new[] { "Expired" }) },
            DefaultSort = "x.EndDate DESC",
        };
        ViewData["Head"] = new PageHead("Promotions", "Promo codes customers enter at checkout. Discounts reduce the rental and the commission base.", new[] { Fin.Home, new Crumb("Website content", "/admin/cms"), new Crumb("Promotions") }, Fin.Links(("New promotion", "/admin/cms/promotions/0", "primary")));
        ViewData["Table"] = new TableOptions { EmptyTitle = "No promotions", EmptyIcon = "ticket-perforated" };
        return ListPage(def, Fin.ListView, title: "Promotions");
    }

    [HttpGet("promotions/{id:int}")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Promotion(int id)
    {
        var p = id == 0 ? new Row { ["PromotionId"] = 0, ["DiscountType"] = "Percent", ["AppliesTo"] = "All items", ["Status"] = "Active", ["StartDate"] = DateTime.UtcNow.Date, ["EndDate"] = DateTime.UtcNow.Date.AddDays(30) }
            : await _db.QuerySingleAsync("SELECT * FROM dbo.Promotions WHERE PromotionId = @id", new { id });
        if (p is null) return NotFound();
        ViewData["Categories"] = await _db.QueryAsync("SELECT CategoryId, Name FROM dbo.Categories WHERE IsDeleted = 0 ORDER BY Name");
        return View(V + "Promotion.cshtml", p);
    }

    [HttpPost("promotions/{id:int}")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> SavePromotion(int id)
    {
        if (id == 0 && !await Can("Cms.Create")) return CreateDenied();
        var name = F("Name", 100) ?? ""; var code = (F("Code", 30) ?? "").ToUpperInvariant();
        var type = F("DiscountType", 10) == "Amount" ? "Amount" : "Percent";
        var value = Fin.Dec(Request.Form["DiscountValue"]) ?? 0; var applies = F("AppliesTo", 30);
        int? cat = I("CategoryId") is var c && c > 0 ? c : null;
        var start = D("StartDate"); var end = D("EndDate");
        if (name.Length < 3) ModelState.AddModelError("Name", "Enter a name.");
        if (!Regex.IsMatch(code, "^[A-Z0-9]{3,30}$")) ModelState.AddModelError("Code", "Codes are 3–30 letters or numbers.");
        if (value <= 0 || (type == "Percent" && value > 90)) ModelState.AddModelError("DiscountValue", type == "Percent" ? "Percent discounts must be between 0 and 90." : "Enter an amount above zero.");
        if (!AppliesTo.Contains(applies)) ModelState.AddModelError("AppliesTo", "Choose what the code applies to.");
        if (applies == "Category" && cat is null) ModelState.AddModelError("CategoryId", "Choose the category.");
        if (start is null || end is null || end < start) ModelState.AddModelError("EndDate", "Choose valid start and end dates.");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Promotions WHERE Code = @code AND PromotionId <> @id", new { code, id }) > 0) ModelState.AddModelError("Code", "This code already exists.");
        int? minDays = I("MinDays") is var md && md > 0 ? md : null;
        decimal? minAmount = Fin.Dec(Request.Form["MinAmount"]) is { } ma && ma > 0 ? ma : null;
        var status = F("Status", 20) == "Paused" ? "Paused" : "Active";
        var row = new Row { ["PromotionId"] = id, ["Name"] = name, ["Code"] = code, ["DiscountType"] = type, ["DiscountValue"] = value, ["AppliesTo"] = applies, ["CategoryId"] = cat, ["MinAmount"] = minAmount, ["MinDays"] = minDays, ["StartDate"] = start, ["EndDate"] = end, ["Status"] = status, ["SectionText"] = F("SectionText", 300) };
        if (!ModelState.IsValid)
        {
            ViewData["Categories"] = await _db.QueryAsync("SELECT CategoryId, Name FROM dbo.Categories WHERE IsDeleted = 0 ORDER BY Name");
            return View(V + "Promotion.cshtml", row);
        }
        var args = new { id, name, code, type, value, applies, cat = applies == "Category" ? cat : null, minAmount, minDays, start, end, status, text = row.StrOrNull("SectionText") };
        if (id == 0)
        {
            id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Promotions (Name, Code, DiscountType, DiscountValue, AppliesTo, CategoryId, MinAmount, MinDays, StartDate, EndDate, Status, SectionText) OUTPUT INSERTED.PromotionId
                VALUES (@name, @code, @type, @value, @applies, @cat, @minAmount, @minDays, @start, @end, @status, @text)", args);
            await _audit.LogAsync("Created promotion", "Cms", code, null, $"{value} {type}");
        }
        else
        {
            var old = await _db.QuerySingleAsync("SELECT DiscountType, DiscountValue, Status FROM dbo.Promotions WHERE PromotionId = @id", new { id });
            await _db.ExecuteAsync(@"UPDATE dbo.Promotions SET Name = @name, Code = @code, DiscountType = @type, DiscountValue = @value, AppliesTo = @applies, CategoryId = @cat, MinAmount = @minAmount,
                MinDays = @minDays, StartDate = @start, EndDate = @end, Status = @status, SectionText = @text WHERE PromotionId = @id", args);
            await _audit.LogAsync("Edited promotion", "Cms", code, old is null ? null : $"{old.Dec("DiscountValue")} {old.Str("DiscountType")} {old.Str("Status")}", $"{value} {type} {status}");
        }
        Flash("Promotion saved.");
        return LocalRedirect("/admin/cms/promotions");
    }

    // ---------------------------------------------------------------- FAQ
    [HttpGet("faq")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Faq() => View(V + "Faq.cshtml", await _db.QueryAsync("SELECT * FROM dbo.Faq WHERE IsDeleted = 0 ORDER BY Category, SortOrder"));

    [HttpGet("faq/{id:int}")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> FaqItem(int id)
    {
        var f = id == 0 ? new Row { ["FaqId"] = 0, ["Category"] = "Renting", ["Status"] = "Published", ["SortOrder"] = 10 } : await _db.QuerySingleAsync("SELECT * FROM dbo.Faq WHERE FaqId = @id AND IsDeleted = 0", new { id });
        return f is null ? NotFound() : View(V + "FaqItem.cshtml", f);
    }

    [HttpPost("faq/{id:int}")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> SaveFaq(int id)
    {
        if (id == 0 && !await Can("Cms.Create")) return CreateDenied();
        var cat = F("Category", 30); var q = F("Question", 300) ?? ""; var a = F("Answer", 2000) ?? "";
        var qAr = F("QuestionAr", 300); var aAr = F("AnswerAr", 2000);
        if ((qAr is null) != (aAr is null)) ModelState.AddModelError("QuestionAr", "Enter both the Arabic question and the Arabic answer, or leave both empty.");
        if (!FaqCategories.Contains(cat)) ModelState.AddModelError("Category", "Choose a category.");
        if (q.Length < 5) ModelState.AddModelError("Question", "Enter the question.");
        if (a.Length < 5) ModelState.AddModelError("Answer", "Enter the answer.");
        var status = F("Status", 20) == "Draft" ? "Draft" : "Published";
        var row = new Row { ["FaqId"] = id, ["Category"] = cat, ["Question"] = q, ["Answer"] = a, ["QuestionAr"] = qAr, ["AnswerAr"] = aAr, ["SortOrder"] = I("SortOrder"), ["ShowOnHomepage"] = B("ShowOnHomepage"), ["Status"] = status };
        if (!ModelState.IsValid) return View(V + "FaqItem.cshtml", row);
        var args = new { id, cat, q, a, qAr, aAr, o = row.Int("SortOrder"), h = row.Bool("ShowOnHomepage"), status };
        if (id == 0) id = await _db.ScalarAsync<int>("INSERT INTO dbo.Faq (Category, Question, Answer, QuestionAr, AnswerAr, SortOrder, ShowOnHomepage, Status) OUTPUT INSERTED.FaqId VALUES (@cat, @q, @a, @qAr, @aAr, @o, @h, @status)", args);
        else await _db.ExecuteAsync("UPDATE dbo.Faq SET Category = @cat, Question = @q, Answer = @a, QuestionAr = @qAr, AnswerAr = @aAr, SortOrder = @o, ShowOnHomepage = @h, Status = @status WHERE FaqId = @id", args);
        await _audit.LogAsync("Saved FAQ", "Cms", "FAQ-" + id, null, q.Length > 80 ? q[..80] : q);
        Flash("Question saved.");
        return LocalRedirect("/admin/cms/faq");
    }

    [HttpPost("faq/{id:int}/delete")]
    [RequirePermission("Cms.Delete")]
    public async Task<IActionResult> DeleteFaq(int id)
    {
        await _db.ExecuteAsync("UPDATE dbo.Faq SET IsDeleted = 1 WHERE FaqId = @id", new { id });
        await _audit.LogAsync("Deleted FAQ", "Cms", "FAQ-" + id);
        Flash("Question deleted.");
        return LocalRedirect("/admin/cms/faq");
    }

    // ---------------------------------------------------------------- Footer links
    [HttpGet("footer")]
    [RequirePermission("Cms.View")]
    public async Task<IActionResult> Footer() => View(V + "Footer.cshtml", await _db.QueryAsync("SELECT * FROM dbo.FooterLinks ORDER BY ColumnName, SortOrder"));

    [HttpPost("footer")]
    [RequirePermission("Cms.Edit")]
    public async Task<IActionResult> SaveFooter()
    {
        var id = I("LinkId"); var col = F("ColumnName", 30); var label = F("Label", 60) ?? ""; var labelAr = F("LabelAr", 60); var url = F("Url", 300) ?? ""; var order = I("SortOrder");
        if (id == 0 && !await Can("Cms.Create")) return CreateDenied();
        if (!FooterColumns.Contains(col) || label.Length < 2 || !HtmlSanitizer.IsSafeUrl(url)) { FlashError("Choose a column and enter a label and a link starting with / or https://."); return Back("/admin/cms/footer"); }
        if (id == 0) await _db.ExecuteAsync("INSERT INTO dbo.FooterLinks (ColumnName, Label, LabelAr, Url, SortOrder) VALUES (@col, @label, @labelAr, @url, @order)", new { col, label, labelAr, url, order });
        else await _db.ExecuteAsync("UPDATE dbo.FooterLinks SET ColumnName = @col, Label = @label, LabelAr = @labelAr, Url = @url, SortOrder = @order WHERE LinkId = @id", new { id, col, label, labelAr, url, order });
        _cache.Remove("footer-links");
        await _audit.LogAsync(id == 0 ? "Added footer link" : "Edited footer link", "Cms", "Footer", null, $"{col}: {label} / {labelAr} → {url}");
        Flash("Footer link saved.");
        return Back("/admin/cms/footer");
    }

    [HttpPost("footer/{id:int}/delete")]
    [RequirePermission("Cms.Delete")]
    public async Task<IActionResult> DeleteFooter(int id)
    {
        await _db.ExecuteAsync("DELETE FROM dbo.FooterLinks WHERE LinkId = @id", new { id });
        _cache.Remove("footer-links");
        await _audit.LogAsync("Deleted footer link", "Cms", "Footer-" + id);
        Flash("Footer link deleted.");
        return Back("/admin/cms/footer");
    }
}
