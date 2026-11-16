using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Controllers;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin.Controllers;

/// <summary>Staff sign-in. Uses its own cookie (path /admin) and server-side sessions, separate from customer accounts.</summary>
[Area("Admin")]
[Route("admin")]
public sealed class AuthController : AppController
{
    private readonly IAuthService _auth;
    public AuthController(IAuthService auth) { _auth = auth; }

    private static string SafeReturn(string? r) => HtmlSanitizer.IsLocalUrl(r) && r!.StartsWith("/admin", StringComparison.OrdinalIgnoreCase) && !r.StartsWith("/admin/login", StringComparison.OrdinalIgnoreCase) ? r : "/admin";

    private void Auth(string title) { ViewData["Title"] = title; ViewData["AdminAuth"] = true; }

    [AllowAnonymous, HttpGet("login")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.IsStaff()) return LocalRedirect(SafeReturn(returnUrl));
        Auth("Staff log in");
        ViewData["ReturnUrl"] = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl : null;
        if (HttpContext.Items["SessionEnded"] is string) ViewData["Ended"] = true;
        return View();
    }

    [AllowAnonymous, HttpPost("login"), EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(string email, string password, string? returnUrl)
    {
        Auth("Staff log in");
        ViewData["ReturnUrl"] = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl : null;
        ViewData["Email"] = Validation.Clean(email, 256);
        var r = await _auth.LoginStaffAsync(email ?? "", password ?? "");
        if (!r.Ok || r.Principal is null)
        {
            ModelState.AddModelError("", r.Error ?? "Email or password is incorrect.");
            return View();
        }
        await HttpContext.SignInAsync(AuthConstants.AdminScheme, r.Principal, new AuthenticationProperties { IsPersistent = false });
        if (r.MustChangePassword)
        {
            Flash("Please choose a new password before continuing.");
            return LocalRedirect("/admin/change-password");
        }
        return LocalRedirect(SafeReturn(returnUrl));
    }

    [AllowAnonymous, HttpGet("logout")]
    public IActionResult LogoutConfirm()
    {
        if (!User.IsStaff()) return LocalRedirect("/admin/login");
        Auth("Log out");
        return View("Logout");
    }

    [AllowAnonymous, HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (User.IsStaff()) await _auth.LogoutAsync(User);
        await HttpContext.SignOutAsync(AuthConstants.AdminScheme);
        Flash("You've been logged out.");
        return LocalRedirect("/admin/login");
    }

    [AllowAnonymous, HttpGet("forgot-password")]
    public IActionResult ForgotPassword() { Auth("Reset staff password"); return View(); }

    [AllowAnonymous, HttpPost("forgot-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        await _auth.RequestPasswordResetAsync(email ?? "", true);
        Flash("If a staff account exists for that email, we've sent a reset link. It expires in 30 minutes.");
        return LocalRedirect("/admin/forgot-password");
    }

    [AllowAnonymous, HttpGet("reset-password")]
    public IActionResult ResetPassword(string? token)
    {
        Auth("Choose a new password");
        if (string.IsNullOrEmpty(token)) { FlashError("This reset link is invalid or has expired."); return LocalRedirect("/admin/forgot-password"); }
        ViewData["Token"] = token;
        return View("~/Views/Account/ResetPassword.cshtml");
    }

    [AllowAnonymous, HttpPost("reset-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(string token, string password, string confirmPassword)
    {
        Auth("Choose a new password");
        ViewData["Token"] = token;
        if (password != confirmPassword) { ModelState.AddModelError("confirmPassword", "Passwords don't match."); return View("~/Views/Account/ResetPassword.cshtml"); }
        var error = await _auth.ResetPasswordAsync(token ?? "", password ?? "");
        if (error is not null) { ModelState.AddModelError("password", error); return View("~/Views/Account/ResetPassword.cshtml"); }
        if (User.IsStaff()) await HttpContext.SignOutAsync(AuthConstants.AdminScheme);
        Flash("Your password has been changed. Log in with your new password.");
        return LocalRedirect("/admin/login");
    }

    [Authorize(Policy = AuthConstants.StaffPolicy), HttpGet("change-password")]
    public IActionResult ChangePassword()
    {
        Auth("Change your password");
        ViewData["Forced"] = User.HasClaim("rently:mustchange", "1");
        return View();
    }

    [Authorize(Policy = AuthConstants.StaffPolicy), HttpPost("change-password"), EnableRateLimiting("auth")]
    public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
    {
        Auth("Change your password");
        ViewData["Forced"] = User.HasClaim("rently:mustchange", "1");
        if (newPassword != confirmPassword) { ModelState.AddModelError("confirmPassword", "Passwords don't match."); return View(); }
        var error = await _auth.ChangeStaffPasswordAsync(StaffId, currentPassword ?? "", newPassword ?? "", User.SessionId());
        if (error is not null) { ModelState.AddModelError("newPassword", error); return View(); }
        // Re-issue the cookie for the same server session with the forced-change flag cleared.
        var identity = (ClaimsIdentity)User.Identity!;
        var claims = identity.Claims.Where(c => c.Type != "rently:mustchange").ToList();
        claims.Add(new Claim("rently:mustchange", "0"));
        await HttpContext.SignInAsync(AuthConstants.AdminScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, AuthConstants.AdminScheme)), new AuthenticationProperties { IsPersistent = false });
        Flash("Your password has been changed. Other sessions have been signed out.");
        return LocalRedirect("/admin");
    }
}
