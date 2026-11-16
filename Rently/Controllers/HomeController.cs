using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rently.Data;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

[AllowAnonymous]
public sealed class HomeController : AppController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    public HomeController(IDb db, ISettingsService s) { _db = db; _s = s; }

    [HttpGet("/")]
    public async Task<IActionResult> Index()
    {
        var today = DateTime.UtcNow.Date;
        var vm = new HomeVm
        {
            Sections = await _db.QueryAsync("SELECT SectionKey, Title, Subtitle, TitleAr, SubtitleAr FROM dbo.HomepageSections WHERE IsVisible = 1 ORDER BY SortOrder"),
            Banners = await _db.QueryAsync(@"SELECT TOP 4 BannerId, Title, Subtitle, TitleAr, SubtitleAr, PromoCode, LinkUrl, FileId, StaticPath FROM dbo.HomepageBanners
                                             WHERE Status = N'Published' AND IsDeleted = 0 AND (StartDate IS NULL OR StartDate <= @today) AND (EndDate IS NULL OR EndDate >= @today)
                                             AND Audience IN (N'Everyone', @aud, @aud2) ORDER BY SortOrder, BannerId DESC", new { today, aud = User.IsUser() ? "Logged-in customers" : "-", aud2 = User.IsMember() ? "Members" : "-" }),
            Categories = await _db.QueryAsync(@"SELECT c.Slug, c.Name, c.NameAr, c.Icon, c.ImagePath, c.ImageFileId,
                                                (SELECT COUNT(1) FROM dbo.Listings l LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId WHERE l.CategoryId = c.CategoryId AND" + CatalogQuery.Visible + @") AS Listings
                                                FROM dbo.FeaturedCategories fc JOIN dbo.Categories c ON c.CategoryId = fc.CategoryId
                                                WHERE c.IsDeleted = 0 AND c.Status = N'Active' AND (fc.FeaturedUntil IS NULL OR fc.FeaturedUntil >= @today) ORDER BY fc.SortOrder", new { today }),
            Featured = await _db.QueryAsync("SELECT TOP 8 x.* FROM (" + CatalogQuery.CardSelect + " JOIN dbo.FeaturedListings fl ON fl.ListingId = l.ListingId WHERE" + CatalogQuery.Visible +
                                            " AND (fl.FeaturedUntil IS NULL OR fl.FeaturedUntil >= @today)) x", new { today }),
            Rently = await _db.QueryAsync("SELECT TOP 8 x.* FROM (" + CatalogQuery.CardSelect + " WHERE" + CatalogQuery.Visible + " AND l.OwnerType = 'R') x ORDER BY x.CreatedUtc DESC"),
            Popular = await _db.QueryAsync("SELECT TOP 8 x.* FROM (" + CatalogQuery.CardSelect + " WHERE" + CatalogQuery.Visible + ") x ORDER BY x.BookingCount DESC, x.Rating DESC, x.CreatedUtc DESC"),
            Faq = await _db.QueryAsync("SELECT TOP 6 Question, Answer, QuestionAr, AnswerAr FROM dbo.Faq WHERE ShowOnHomepage = 1 AND Status = N'Published' AND IsDeleted = 0 ORDER BY SortOrder"),
            Emirates = _s.GetList(SettingKeys.Emirates),
            Favourites = await CatalogQuery.FavouritesAsync(_db, User.UserId()),
        };
        ViewData["Title"] = null;
        return View(vm);
    }
}
