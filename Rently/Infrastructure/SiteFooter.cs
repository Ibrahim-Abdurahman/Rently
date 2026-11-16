using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Rently.Data;

namespace Rently.Infrastructure;

/// <summary>Public footer links come from the CMS (Admin > Website content > Footer links), cached for 5 minutes.</summary>
public sealed class SiteFooterViewComponent : ViewComponent
{
    private readonly IDb _db;
    private readonly IMemoryCache _cache;
    public SiteFooterViewComponent(IDb db, IMemoryCache cache) { _db = db; _cache = cache; }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var links = await _cache.GetOrCreateAsync("footer-links", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            return await _db.QueryAsync("SELECT ColumnName, Label, LabelAr, Url FROM dbo.FooterLinks ORDER BY ColumnName, SortOrder");
        }) ?? new List<Row>();
        return View(links);
    }
}
