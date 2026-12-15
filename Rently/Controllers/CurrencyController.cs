using Microsoft.AspNetCore.Mvc;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

/// <summary>Display-currency switcher for the public site. Money is still settled in AED; this changes shown prices only.</summary>
[Route("currency")]
public sealed class CurrencyController : AppController
{
    private readonly ICurrencyService _cur;
    public CurrencyController(ICurrencyService cur) { _cur = cur; }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    public IActionResult Set(string? cur, string? returnUrl)
    {
        if (_cur.Find(cur) is { IsActive: true } c)
            Response.Cookies.Append(ICurrencyService.Cookie, c.Code, new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps });
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
