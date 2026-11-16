using Microsoft.AspNetCore.Mvc;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;

namespace Rently.Controllers;

/// <summary>Language switcher for the public site and portals (the admin panel is English only).</summary>
[Route("lang")]
public sealed class LanguageController : AppController
{
    private readonly IDb _db;
    public LanguageController(IDb db) { _db = db; }

    [HttpPost("")]
    public async Task<IActionResult> Set(string? lang, string? returnUrl)
    {
        var l = lang == "ar" ? "ar" : "en";
        Response.Cookies.Append(Loc.Cookie, l, new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps });
        if (User.IsUser()) await _db.ExecuteAsync("UPDATE dbo.Users SET PreferredLanguage = @l WHERE UserId = @uid", new { l, uid = User.UserId() });
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
