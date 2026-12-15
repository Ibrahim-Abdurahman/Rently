using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

[Route("account")]
public sealed class AccountController : AppController
{
    private readonly IAuthService _auth;
    private readonly ISettingsService _s;
    private readonly IDb _db;
    public AccountController(IAuthService auth, ISettingsService s, IDb db) { _auth = auth; _s = s; _db = db; }

    /// <summary>After login, restore the user's saved language unless they already chose one on this device.</summary>
    private async Task ApplySavedLanguageAsync(System.Security.Claims.ClaimsPrincipal p)
    {
        if (!int.TryParse(p.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid)) return;
        var u = await _db.QuerySingleAsync("SELECT PreferredLanguage, Country FROM dbo.Users WHERE UserId = @uid", new { uid });
        if (u is null) return;
        var opts = new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps };
        if (!Request.Cookies.ContainsKey(Loc.Cookie) && u.StrOrNull("PreferredLanguage") is "ar" or "en")
            Response.Cookies.Append(Loc.Cookie, u.Str("PreferredLanguage"), opts);
        ApplyMarket(u.StrOrNull("Country"), opts);
    }

    /// <summary>First sign-in on this browser: shop in the currency and tax rules of the customer's own country when we serve it.</summary>
    private void ApplyMarket(string? country, CookieOptions opts)
    {
        if (Request.Cookies.ContainsKey(ICurrencyService.MarketCookie)) return;
        var cur = HttpContext.RequestServices.GetRequiredService<ICurrencyService>();
        if (cur.FindMarket(country) is { IsActive: true } m && cur.Find(m.CurrencyCode) is { IsActive: true })
            Response.Cookies.Append(ICurrencyService.MarketCookie, m.Country, opts);
    }

    private static string SafeReturn(string? returnUrl) => HtmlSanitizer.IsLocalUrl(returnUrl) && !returnUrl!.StartsWith("/admin", StringComparison.OrdinalIgnoreCase) ? returnUrl : "/customer";

    [AllowAnonymous, HttpGet("register")]
    public IActionResult Register(string? returnUrl)
    {
        if (User.IsUser()) return LocalRedirect(SafeReturn(returnUrl));
        ViewData["Title"] = "Create your account";
        ViewData["ReturnUrl"] = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl : null;
        ViewData["Emirates"] = _s.GetList(SettingKeys.Emirates);
        return View(new RegisterInput { Country = _s.Get(SettingKeys.OperatingCountry) is { Length: > 0 } oc ? oc : "United Arab Emirates" });
    }

    [AllowAnonymous, HttpPost("register"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterInput m, string? returnUrl)
    {
        ViewData["Title"] = "Create your account";
        ViewData["ReturnUrl"] = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl : null;
        ViewData["Emirates"] = _s.GetList(SettingKeys.Emirates);
        if (User.IsUser()) return LocalRedirect(SafeReturn(returnUrl));
        var (id, errors) = await _auth.RegisterAsync(m);
        if (id == 0)
        {
            AddErrors(errors);
            m.Password = m.ConfirmPassword = "";
            return View(m);
        }
        var login = await _auth.LoginUserAsync(m.Email, m.Password, false);
        if (login.Ok && login.Principal is not null)
        {
            await HttpContext.SignInAsync(AuthConstants.UserScheme, login.Principal, new AuthenticationProperties { IsPersistent = false });
            ApplyMarket(m.Country, new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps });
        }
        Flash(Loc.Current.F("Welcome to {0}! We've sent a link to {1} – confirm your email to start booking.", _s.Get(SettingKeys.SiteName), m.Email));
        return LocalRedirect(login.Ok ? SafeReturn(returnUrl) : "/account/login");
    }

    [AllowAnonymous, HttpGet("login")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.IsUser()) return LocalRedirect(SafeReturn(returnUrl));
        ViewData["Title"] = "Log in";
        ViewData["ReturnUrl"] = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (HttpContext.Items["SessionEnded"] is string) ViewData["Ended"] = true;
        return View();
    }

    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(string email, string password, bool remember, string? returnUrl)
    {
        ViewData["Title"] = "Log in";
        ViewData["ReturnUrl"] = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl : null;
        ViewData["Email"] = Validation.Clean(email, 256);
        var r = await _auth.LoginUserAsync(email ?? "", password ?? "", remember);
        if (!r.Ok || r.Principal is null)
        {
            ModelState.AddModelError("", r.Error ?? "Email or password is incorrect.");
            return View();
        }
        await HttpContext.SignInAsync(AuthConstants.UserScheme, r.Principal, new AuthenticationProperties
        {
            IsPersistent = remember,
            ExpiresUtc = remember ? DateTimeOffset.UtcNow.AddHours(_s.GetInt(SettingKeys.CustomerAbsoluteHours, 168)) : null,
        });
        await ApplySavedLanguageAsync(r.Principal);
        return LocalRedirect(SafeReturn(returnUrl));
    }

    /// <summary>Logging out changes state, so it is POST only. A GET shows a confirmation button.</summary>
    [AllowAnonymous, HttpGet("logout")]
    public IActionResult LogoutConfirm()
    {
        if (!User.IsUser()) return LocalRedirect("/");
        ViewData["Title"] = "Log out";
        return View("Logout");
    }

    [AllowAnonymous, HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (User.IsUser()) await _auth.LogoutAsync(User);
        await HttpContext.SignOutAsync(AuthConstants.UserScheme);
        Flash("You've been logged out.");
        return LocalRedirect("/");
    }

    [AllowAnonymous, HttpGet("forgot-password")]
    public IActionResult ForgotPassword()
    {
        ViewData["Title"] = "Reset your password";
        return View();
    }

    [AllowAnonymous, HttpPost("forgot-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        await _auth.RequestPasswordResetAsync(email ?? "", false);
        Flash("If an account exists for that email, we've sent a reset link. It expires in 60 minutes.");
        return LocalRedirect("/account/forgot-password");
    }

    [AllowAnonymous, HttpGet("reset-password")]
    public IActionResult ResetPassword(string? token)
    {
        ViewData["Title"] = "Choose a new password";
        if (string.IsNullOrEmpty(token)) { FlashError("This reset link is invalid or has expired."); return LocalRedirect("/account/forgot-password"); }
        ViewData["Token"] = token;
        return View();
    }

    [AllowAnonymous, HttpPost("reset-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(string token, string password, string confirmPassword)
    {
        ViewData["Title"] = "Choose a new password";
        ViewData["Token"] = token;
        if (password != confirmPassword) { ModelState.AddModelError("confirmPassword", "Passwords don't match."); return View(); }
        var error = await _auth.ResetPasswordAsync(token ?? "", password ?? "");
        if (error is not null) { ModelState.AddModelError("password", error); return View(); }
        if (User.IsUser()) await HttpContext.SignOutAsync(AuthConstants.UserScheme);
        Flash("Your password has been changed and you've been signed out everywhere. Log in with your new password.");
        return LocalRedirect("/account/login");
    }

    [AllowAnonymous, HttpGet("verify-email")]
    public async Task<IActionResult> VerifyEmail(string? token)
    {
        ViewData["Title"] = "Email verification";
        ViewData["Ok"] = await _auth.VerifyEmailAsync(token ?? "");
        return View();
    }

    [Authorize(Policy = AuthConstants.CustomerPolicy), HttpPost("resend-verification"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ResendVerification(string? returnUrl)
    {
        await _auth.SendEmailVerificationAsync(UserId);
        Flash(Loc.Current.F("We've sent a new verification link to {0}.", User.Email()));
        return LocalRedirect(SafeReturn(returnUrl));
    }
}
