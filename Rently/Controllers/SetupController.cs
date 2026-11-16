using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

/// <summary>
/// First-run setup. Creates the first Super Admin. Requires the one-time setup code written to App_Data/setup-token.txt
/// at start-up, so nobody who only has network access can claim the installation. Closed by middleware once an admin exists.
/// </summary>
[AllowAnonymous]
[Route("setup")]
public sealed class SetupController : AppController
{
    private readonly IAuthService _auth;
    private readonly IWebHostEnvironment _env;
    private readonly IAuditService _audit;
    private readonly ILogger<SetupController> _log;
    public SetupController(IAuthService auth, IWebHostEnvironment env, IAuditService audit, ILogger<SetupController> log) { _auth = auth; _env = env; _audit = audit; _log = log; }

    private string TokenPath => StartupTasks.SetupTokenPath(_env);

    [HttpGet("")]
    public IActionResult Index()
    {
        ViewData["Title"] = "Set up Rently";
        ViewData["TokenPath"] = TokenPath;
        ViewData["TokenMissing"] = !System.IO.File.Exists(TokenPath);
        return View();
    }

    [HttpPost(""), EnableRateLimiting("auth")]
    public async Task<IActionResult> Index(string setupCode, string fullName, string email, string password, string confirmPassword)
    {
        ViewData["Title"] = "Set up Rently";
        ViewData["TokenPath"] = TokenPath;
        ViewData["FullName"] = Validation.Clean(fullName, 120);
        ViewData["Email"] = Validation.Clean(email, 256);
        if (!System.IO.File.Exists(TokenPath))
        {
            ViewData["TokenMissing"] = true;
            ModelState.AddModelError("", "No setup code exists yet. Restart the application to generate one.");
            return View();
        }
        var expected = (await System.IO.File.ReadAllTextAsync(TokenPath)).Trim();
        if (string.IsNullOrEmpty(setupCode) || expected.Length == 0 || !Tokens.FixedEquals(setupCode.Trim(), expected))
        {
            await _audit.SecurityEventAsync("SetupCodeInvalid", Validation.Clean(email, 256));
            ModelState.AddModelError("setupCode", "The setup code is not correct.");
            return View();
        }
        try
        {
            var (id, errors) = await _auth.CreateFirstAdminAsync(fullName ?? "", email ?? "", password ?? "", confirmPassword ?? "");
            if (id == 0) { AddErrors(errors); return View(); }
        }
        catch (BusinessException ex) { ModelState.AddModelError("", ex.Message); return View(); }
        try { System.IO.File.Delete(TokenPath); }
        catch (IOException ex) { _log.LogWarning(ex, "Could not delete the setup token file; delete {Path} manually.", TokenPath); }
        Flash("Your administrator account is ready. Log in to finish configuring Rently.");
        return LocalRedirect("/admin/login");
    }
}
