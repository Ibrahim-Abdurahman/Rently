using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

public sealed class CatalogController : AppController
{
    private const int PageSize = 24;
    public static readonly string[] ReportReasons = { "Prohibited or illegal item", "Misleading description or photos", "Suspected scam", "Offensive content", "Duplicate listing", "Other" };

    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IBookingService _bookings;
    private readonly Fmt _fmt;
    private readonly IAuditService _audit;
    private readonly ICurrencyService _cur;
    public CatalogController(IDb db, ISettingsService s, IBookingService bookings, Fmt fmt, IAuditService audit, ICurrencyService cur) { _db = db; _s = s; _bookings = bookings; _fmt = fmt; _audit = audit; _cur = cur; }

    private Task<List<Row>> CategoriesAsync() =>
        _db.QueryAsync(@"SELECT c.CategoryId, c.Slug, c.Name, c.NameAr, c.Description, c.DescriptionAr, c.Icon, c.ImagePath, c.ImageFileId,
                         (SELECT COUNT(1) FROM dbo.Listings l LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId WHERE l.CategoryId = c.CategoryId AND" + CatalogQuery.Visible + @") AS Listings
                         FROM dbo.Categories c WHERE c.IsDeleted = 0 AND c.Status = N'Active' ORDER BY c.SortOrder, c.Name");

    [AllowAnonymous, HttpGet("/browse")]
    public async Task<IActionResult> Browse([FromQuery] BrowseFilter f)
    {
        var emirates = _s.GetList(SettingKeys.Emirates);
        var (rows, total) = await CatalogQuery.SearchAsync(_db, f, emirates, _fmt, PageSize);
        var vm = new BrowseVm
        {
            Filter = f, Items = rows, Total = total, PageSize = PageSize, Emirates = emirates, Categories = await CategoriesAsync(),
            Subcategories = string.IsNullOrEmpty(f.Cat) ? new() : await _db.QueryAsync("SELECT s.Slug, s.Name, s.NameAr FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = @cat AND s.IsDeleted = 0 AND s.Status = N'Active' ORDER BY s.SortOrder", new { cat = f.Cat }),
            Favourites = await CatalogQuery.FavouritesAsync(_db, User.UserId()),
        };
        if (!string.IsNullOrWhiteSpace(f.Q) && total == 0 && f.Page == 1)
            await _db.ExecuteAsync("INSERT INTO dbo.ItemRequests (UserId, SearchText) VALUES (@uid, @q)", new { uid = User.IsUser() ? User.UserId() : (int?)null, q = Validation.Clean(f.Q, 100) });
        ViewData["Title"] = string.IsNullOrWhiteSpace(f.Q) ? "Browse rentals" : Loc.Current.F("Results for \"{0}\"", Validation.Clean(f.Q, 60));
        return View(vm);
    }

    [AllowAnonymous, HttpGet("/categories")]
    public async Task<IActionResult> Categories()
    {
        ViewData["Title"] = "All categories";
        var cats = await CategoriesAsync();
        ViewData["Subs"] = await _db.QueryAsync("SELECT s.CategoryId, s.Slug, s.Name, s.NameAr FROM dbo.Subcategories s WHERE s.IsDeleted = 0 AND s.Status = N'Active' ORDER BY s.SortOrder");
        return View(cats);
    }

    [AllowAnonymous, HttpGet("/c/{slug}")]
    public async Task<IActionResult> Category(string slug, [FromQuery] BrowseFilter f)
    {
        if (slug.Length > 60) return NotFound();
        var cat = await _db.QuerySingleAsync("SELECT * FROM dbo.Categories WHERE Slug = @slug AND IsDeleted = 0 AND Status = N'Active'", new { slug });
        if (cat is null) return NotFound();
        f.Cat = slug;
        var emirates = _s.GetList(SettingKeys.Emirates);
        var (rows, total) = await CatalogQuery.SearchAsync(_db, f, emirates, _fmt, PageSize);
        var arName = Loc.IsArabic && cat.Str("NameAr").Length > 0;
        ViewData["Title"] = arName ? cat.Str("NameAr") : cat.StrOrNull("MetaTitle") ?? cat.Str("Name");
        ViewData["Description"] = arName && cat.Str("DescriptionAr").Length > 0 ? cat.Str("DescriptionAr") : cat.StrOrNull("MetaDescription") ?? cat.StrOrNull("Description");
        return View(new BrowseVm
        {
            Filter = f, Items = rows, Total = total, PageSize = PageSize, Emirates = emirates, Category = cat,
            Subcategories = await _db.QueryAsync("SELECT Slug, Name, NameAr FROM dbo.Subcategories WHERE CategoryId = @id AND IsDeleted = 0 AND Status = N'Active' ORDER BY SortOrder", new { id = cat.Int("CategoryId") }),
            Favourites = await CatalogQuery.FavouritesAsync(_db, User.UserId()),
        });
    }

    private Task<Row?> LoadVisibleAsync(int id) =>
        _db.QuerySingleAsync(@"SELECT l.*, c.Name AS CategoryName, c.NameAr AS CategoryNameAr, c.Slug AS CategorySlug, s.Name AS SubcategoryName, s.NameAr AS SubcategoryNameAr, s.Slug AS SubcategorySlug
                               FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId LEFT JOIN dbo.Subcategories s ON s.SubcategoryId = l.SubcategoryId
                               LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId
                               WHERE l.ListingId = @id AND" + CatalogQuery.Visible, new { id });

    [AllowAnonymous, HttpGet("/item/{id:int}")]
    public async Task<IActionResult> Item(int id)
    {
        var l = await LoadVisibleAsync(id);
        if (l is null) return NotFound();
        await _db.ExecuteAsync("UPDATE dbo.Listings SET ViewCount = ViewCount + 1 WHERE ListingId = @id", new { id });
        var memberOwned = l.Str("OwnerType") == "M";
        Row? owner = null, location;
        if (memberOwned)
        {
            owner = await _db.QuerySingleAsync(@"SELECT p.UserId, p.DisplayName, p.Bio, p.PublicArea, p.Emirate, p.Rating, p.RatingCount, p.CompletedRentals, p.ApprovedUtc, u.ProfileFileId, u.IdentityVerified
                                                 FROM dbo.MemberProfiles p JOIN dbo.Users u ON u.UserId = p.UserId WHERE p.UserId = @o", new { o = l.Int("OwnerUserId") });
            location = l.IntOrNull("MemberLocationId") is { } ml ? await _db.QuerySingleAsync("SELECT Name, Address, PublicArea, Emirate FROM dbo.MemberLocations WHERE MemberLocationId = @ml", new { ml }) : null;
        }
        else
        {
            location = await _db.QuerySingleAsync("SELECT LocationId, Name, Address, Emirate, Phone, PickupInstructions FROM dbo.RentlyLocations WHERE LocationId = @lid", new { lid = l.IntOrNull("RentlyLocationId") });
            if (location is not null) ViewData["Hours"] = await _db.QueryAsync("SELECT DayOfWeek, OpensAt, ClosesAt, IsClosed FROM dbo.RentlyLocationHours WHERE LocationId = @lid ORDER BY DayOfWeek", new { lid = location.Int("LocationId") });
        }
        var blocks = await _db.QueryAsync(@"SELECT StartUtc, EndUtc, BlockType FROM dbo.AvailabilityBlocks WHERE ListingId = @id AND EndUtc > SYSUTCDATETIME()
                                            AND (BlockType <> N'Reservation' OR ExpiresUtc > SYSUTCDATETIME()) AND StartUtc < DATEADD(MONTH, 18, SYSUTCDATETIME())", new { id });
        var cal = JsonSerializer.Serialize(new
        {
            blocks = blocks.Select(b => new
            {
                s = CatalogQuery.Iso(_fmt.Local(b.Date("StartUtc"))),
                e = CatalogQuery.Iso(_fmt.Local(b.Date("EndUtc")).AddTicks(-1)),
                t = b.Str("BlockType") is "Reservation" or "Booking" ? "Booking" : b.Str("BlockType")
            })
        });
        var reviews = await _db.QueryAsync(@"SELECT TOP 20 r.ReviewId, r.ItemRating, r.Headline, r.Body, r.CreatedUtc, u.FullName, u.ProfileFileId, rr.Body AS Response
                                             FROM dbo.Reviews r JOIN dbo.Users u ON u.UserId = r.AuthorUserId LEFT JOIN dbo.ReviewResponses rr ON rr.ReviewId = r.ReviewId
                                             WHERE r.ListingId = @id AND r.Direction = N'RenterToOwner' AND r.Status = N'Published' ORDER BY r.CreatedUtc DESC", new { id });
        var bars = new int[5];
        foreach (var g in await _db.QueryAsync("SELECT ItemRating, COUNT(1) AS N FROM dbo.Reviews WHERE ListingId = @id AND Direction = N'RenterToOwner' AND Status = N'Published' GROUP BY ItemRating", new { id }))
            if (g.Int("ItemRating") is >= 1 and <= 5) bars[g.Int("ItemRating") - 1] = g.Int("N");
        var favs = await CatalogQuery.FavouritesAsync(_db, User.UserId());
        var vm = new ItemVm
        {
            Listing = l,
            Images = await _db.QueryAsync("SELECT FileId, StaticPath FROM dbo.ListingImages WHERE ListingId = @id ORDER BY SortOrder", new { id }),
            Specs = await _db.QueryAsync("SELECT Name, Value FROM dbo.ListingSpecifications WHERE ListingId = @id ORDER BY SortOrder", new { id }),
            Charges = await _db.QueryAsync("SELECT ChargeId, Name, Amount, Basis FROM dbo.ListingAdditionalCharges WHERE ListingId = @id ORDER BY ChargeId", new { id }),
            Reviews = reviews,
            Similar = await _db.QueryAsync("SELECT TOP 4 x.* FROM (" + CatalogQuery.CardSelect + " WHERE" + CatalogQuery.Visible + " AND l.CategoryId = @cat AND l.ListingId <> @id) x ORDER BY x.Rating DESC, x.BookingCount DESC", new { cat = l.Int("CategoryId"), id }),
            Owner = owner, Location = location, CalendarJson = cal, RatingBars = bars,
            IsFavourite = favs.Contains(id), Favourites = favs,
            ShowExactAddress = !memberOwned || !_s.GetBool(SettingKeys.HideExactAddress, true),
        };
        ViewData["Title"] = l.Str("Name");
        ViewData["Description"] = Validation.Clean(l.Str("Description"), 160);
        return View(vm);
    }

    /// <summary>Live price for the booking box. Always returns 200 with either { error } or { lines }.</summary>
    [AllowAnonymous, HttpGet("/item/{id:int}/quote")]
    public async Task<IActionResult> Quote(int id, [FromQuery] BookingRequest req)
    {
        req.ListingId = id;
        var t = Loc.Current;
        try
        {
            if (req.StartLocal == default || req.EndLocal == default) return Json(new { error = t["Choose your pickup and return times."] });
            // Priced for the visitor's market: its tax rate, shown and charged in its currency.
            var market = _cur.CurrentMarket(HttpContext);
            var code = market.CurrencyCode;
            string M(decimal aed) => _cur.Format(aed, code);
            var (q, error, _) = await _bookings.QuoteAsync(req, User.IsUser() ? User.UserId() : null, market);
            if (q is null) return Json(new { error = t.Msg(error ?? "Those dates can't be booked.") });
            var basis = string.Join(" + ", q.Basis.Split(" + ").Select(t.Msg));
            var lines = new List<object> { new { label = t.F("Rental ({0})", basis), amount = M(q.Rental), css = "" } };
            if (q.Discount > 0) lines.Add(new { label = t.Msg(q.DiscountLabel ?? "Discount"), amount = "−" + M(q.Discount), css = "minus" });
            foreach (var (name, amount) in q.FeeLines) lines.Add(new { label = name, amount = M(amount), css = "" });
            lines.Add(new { label = t["Service fee"], amount = M(q.ServiceFee), css = "" });
            lines.Add(new { label = q.VatRate > 0 ? t.F("VAT ({0})", _fmt.Percent(q.VatRate)) : t["VAT (0%)"], amount = M(q.Vat), css = "" });
            lines.Add(new { label = t["Total rental charges"], amount = M(q.Total), css = "total" });
            if (q.Deposit > 0) lines.Add(new { label = t["Refundable security deposit (held)"], amount = M(q.Deposit), css = "sub" });
            lines.Add(new { label = t["Pay now"], amount = M(q.PayNow), css = "total" });
            var notes = new List<string>();
            if (q.PromoNote is not null) notes.Add(t.Msg(q.PromoNote));
            if (code != _cur.Base.Code) notes.Add(t.F("You'll be charged {0} in {1}. Tax applied: {2} ({3}).", M(q.PayNow), code, _fmt.Percent(q.VatRate), t.Msg(market.Country)));
            return Json(new { lines, note = notes.Count == 0 ? null : string.Join(" ", notes) });
        }
        catch (Exception ex) when (ex is ArgumentException or BusinessException or FormatException)
        {
            return Json(new { error = t["Choose valid dates."] });
        }
    }

    [Authorize(Policy = AuthConstants.CustomerPolicy), HttpPost("/item/{id:int}/favourite")]
    public async Task<IActionResult> Favourite(int id)
    {
        var uid = User.UserId();
        var exists = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Favourites WHERE UserId = @uid AND ListingId = @id", new { uid, id }) > 0;
        bool favourited;
        if (exists)
        {
            await _db.ExecuteAsync("DELETE FROM dbo.Favourites WHERE UserId = @uid AND ListingId = @id", new { uid, id });
            Flash("Removed from your favourites.");
            favourited = false;
        }
        else
        {
            if (await LoadVisibleAsync(id) is null) return NotFound();
            await _db.ExecuteAsync("INSERT INTO dbo.Favourites (UserId, ListingId) VALUES (@uid, @id)", new { uid, id });
            Flash("Saved to your favourites.");
            favourited = true;
        }
        if (IsAjax) return Json(new { favourited });
        return BackOr($"/item/{id}");
    }

    [Authorize(Policy = AuthConstants.CustomerPolicy), HttpPost("/item/{id:int}/report"), EnableRateLimiting("write")]
    public async Task<IActionResult> Report(int id, string reason, string details)
    {
        if (await LoadVisibleAsync(id) is null) return NotFound();
        details = Validation.Clean(details, 1000);
        if (!ReportReasons.Contains(reason)) { FlashError("Choose a reason for the report."); return LocalRedirect($"/item/{id}"); }
        if (details.Length < 10) { FlashError("Describe the problem in at least 10 characters."); return LocalRedirect($"/item/{id}"); }
        var uid = User.UserId();
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.ListingReports WHERE ListingId = @id AND ReporterUserId = @uid AND Status <> N'Resolved'", new { id, uid }) > 0)
        {
            Flash("You've already reported this listing. Our team is reviewing it.");
            return LocalRedirect($"/item/{id}");
        }
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("INSERT INTO dbo.ListingReports (ListingId, ReporterUserId, Reason, Details) VALUES (@id, @uid, @reason, @details)", new { id, uid, reason, details }, tx);
            await _db.ExecuteAsync("UPDATE dbo.Listings SET IsReported = 1 WHERE ListingId = @id", new { id }, tx);
            await _audit.LogAsync("Reported a listing", "Listings", "RN-" + id, null, reason, tx: tx);
        });
        Flash("Thanks. Our team will review this listing.");
        return LocalRedirect($"/item/{id}");
    }

    [AllowAnonymous, HttpGet("/m/{userId:int}")]
    public async Task<IActionResult> Member(int userId)
    {
        var m = await _db.QuerySingleAsync(@"SELECT p.*, u.ProfileFileId, u.IdentityVerified FROM dbo.MemberProfiles p JOIN dbo.Users u ON u.UserId = p.UserId
                                             WHERE p.UserId = @userId AND p.Status = N'Approved' AND u.IsDeleted = 0 AND u.Status = N'Active'", new { userId });
        if (m is null) return NotFound();
        ViewData["Listings"] = await _db.QueryAsync("SELECT x.* FROM (" + CatalogQuery.CardSelect + " WHERE" + CatalogQuery.Visible + " AND l.OwnerUserId = @userId) x ORDER BY x.Rating DESC, x.CreatedUtc DESC", new { userId });
        ViewData["Reviews"] = await _db.QueryAsync(@"SELECT TOP 20 r.ItemRating, r.ServiceRating, r.Headline, r.Body, r.CreatedUtc, u.FullName, u.ProfileFileId, l.Name AS ListingName
                                                     FROM dbo.Reviews r JOIN dbo.Users u ON u.UserId = r.AuthorUserId JOIN dbo.Listings l ON l.ListingId = r.ListingId
                                                     WHERE r.SubjectUserId = @userId AND r.Direction = N'RenterToOwner' AND r.Status = N'Published' ORDER BY r.CreatedUtc DESC", new { userId });
        ViewData["Favourites"] = await CatalogQuery.FavouritesAsync(_db, User.UserId());
        ViewData["Title"] = m.Str("DisplayName");
        return View(m);
    }
}
