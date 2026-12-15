using Microsoft.AspNetCore.Mvc;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

/// <summary>Market switcher for the public site. Choosing a country sets the currency the visitor sees, books and
/// pays in, and the tax rate applied at checkout. The ledger itself stays in the base currency (AED).</summary>
[Route("currency")]
public sealed class CurrencyController : AppController
{
    private readonly ICurrencyService _cur;
    public CurrencyController(ICurrencyService cur) { _cur = cur; }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public IActionResult Set(string? market, string? cur, string? returnUrl)
    {
        var opts = new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps };
        if (_cur.FindMarket(market) is { IsActive: true } m && _cur.Find(m.CurrencyCode) is { IsActive: true })
        {
            Response.Cookies.Append(ICurrencyService.MarketCookie, m.Country, opts);
            Response.Cookies.Delete(ICurrencyService.Cookie);
        }
        else if (_cur.Find(cur) is { IsActive: true } c && _cur.Markets.FirstOrDefault(x => x.CurrencyCode == c.Code) is { } byCur)
        {
            // Legacy currency-only form: map to the first market trading in that currency.
            Response.Cookies.Append(ICurrencyService.MarketCookie, byCur.Country, opts);
            Response.Cookies.Delete(ICurrencyService.Cookie);
        }
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
