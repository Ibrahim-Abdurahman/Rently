using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Rently.Data;
using Rently.Services;

namespace Rently.Security;

public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _frameAncestors, _demoOrigin;

    /// <param name="cfg">
    /// Rently:Embed:FrameAncestors - space-separated origins allowed to show the site in a frame (e.g. "https://vibe96.com https://*.vibe96.com").
    /// Empty (default) = no framing at all. Rently:Embed:DemoScript - optional third-party script added to every page (its origin is allowed by the CSP).
    /// </param>
    public SecurityHeadersMiddleware(RequestDelegate next, IConfiguration cfg)
    {
        _next = next;
        var fa = cfg["Rently:Embed:FrameAncestors"]?.Trim() ?? "";
        _frameAncestors = fa.Length > 0 ? "'self' " + fa : "'none'";
        _demoOrigin = Uri.TryCreate(cfg["Rently:Embed:DemoScript"], UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? " " + u.GetLeftPart(UriPartial.Authority) : "";
    }

    public Task Invoke(HttpContext ctx)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            if (_frameAncestors == "'none'") h["X-Frame-Options"] = "DENY"; else h.Remove("X-Frame-Options"); // CSP frame-ancestors decides
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(self), payment=()";
            h["Cross-Origin-Opener-Policy"] = "same-origin";
            // The static product landing page (/rently.html) is a design-tool export: inline script, React from unpkg,
            // Google Fonts. It gets its own policy; every other page keeps the strict one.
            // The product page also carries the Vibe96 demo-insights script (https://vibe96.com/js/v96-demo.js).
            h["Content-Security-Policy"] = ctx.Request.Path.Equals("/rently.html", StringComparison.OrdinalIgnoreCase)
                ? "default-src 'self'; script-src 'self' 'unsafe-inline' 'unsafe-eval' https://unpkg.com https://vibe96.com; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
                  $"font-src 'self' https://fonts.gstatic.com; img-src 'self' data: https://vibe96.com; connect-src 'self' https://vibe96.com; frame-ancestors {_frameAncestors}; base-uri 'self'; object-src 'none'"
                : $"default-src 'self'; script-src 'self'{_demoOrigin}; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:{_demoOrigin}; font-src 'self'; connect-src 'self'{_demoOrigin}; " +
                  $"form-action 'self' https://checkout.stripe.com; frame-ancestors {_frameAncestors}; base-uri 'self'; object-src 'none'";
            h.Remove("Server");
            h.Remove("X-Powered-By");
            return Task.CompletedTask;
        });
        return _next(ctx);
    }
}

/// <summary>Pages for signed-in people are never stored by the browser, so Back after logout cannot show them.</summary>
public sealed class NoCacheForAuthenticatedMiddleware
{
    private readonly RequestDelegate _next;
    public NoCacheForAuthenticatedMiddleware(RequestDelegate next) { _next = next; }

    public Task Invoke(HttpContext ctx)
    {
        var p = ctx.Request.Path;
        var sensitive = ctx.User.Identity?.IsAuthenticated == true || p.StartsWithSegments("/admin") || p.StartsWithSegments("/customer")
                        || p.StartsWithSegments("/member") || p.StartsWithSegments("/account") || p.StartsWithSegments("/checkout") || p.StartsWithSegments("/setup") || p.StartsWithSegments("/files");
        if (sensitive)
        {
            ctx.Response.OnStarting(() =>
            {
                // Responses that are explicitly public (static CSS/JS/images, public listing photos) stay cacheable for
                // signed-in people too; they never contain personal data. Everything else is never stored.
                if (ctx.Response.Headers.CacheControl.ToString().StartsWith("public", StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;
                ctx.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
                ctx.Response.Headers.Pragma = "no-cache";
                ctx.Response.Headers.Expires = "0";
                return Task.CompletedTask;
            });
        }
        return _next(ctx);
    }
}

/// <summary>Until the first administrator is created, every page redirects to /setup. Afterwards /setup is closed.</summary>
public sealed class SetupGateMiddleware
{
    private readonly RequestDelegate _next;
    public SetupGateMiddleware(RequestDelegate next) { _next = next; }

    public async Task Invoke(HttpContext ctx, ISettingsService settings)
    {
        var p = ctx.Request.Path;
        if (p.StartsWithSegments("/error") || p.StartsWithSegments("/payments/webhook") || Path.HasExtension(p.Value ?? "")) { await _next(ctx); return; }
        bool initialized;
        try { initialized = await settings.IsInitializedAsync(); }
        catch (DatabaseUnavailableException) { ctx.Response.Redirect("/error/database"); return; }
        if (!initialized && !p.StartsWithSegments("/setup")) { ctx.Response.Redirect("/setup"); return; }
        if (initialized && p.StartsWithSegments("/setup")) { ctx.Response.StatusCode = 404; return; }
        await _next(ctx);
    }
}

/// <summary>Maintenance mode from settings. Staff and the admin area keep working.</summary>
public sealed class MaintenanceMiddleware
{
    private readonly RequestDelegate _next;
    public MaintenanceMiddleware(RequestDelegate next) { _next = next; }

    public async Task Invoke(HttpContext ctx, ISettingsService settings)
    {
        var p = ctx.Request.Path;
        if (settings.GetBool(SettingKeys.MaintenanceMode) && !p.StartsWithSegments("/admin") && !p.StartsWithSegments("/error")
            && !p.StartsWithSegments("/payments/webhook") && !p.StartsWithSegments("/setup") && !Path.HasExtension(p.Value ?? ""))
        {
            ctx.Response.StatusCode = 503;
            ctx.Response.Headers.RetryAfter = "3600";
            ctx.Request.Path = "/error/maintenance";
            ctx.Request.QueryString = QueryString.Empty;
        }
        await _next(ctx);
    }
}

/// <summary>Turns a lost database connection into a friendly page instead of a stack trace.</summary>
public sealed class DbUnavailableFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is DatabaseUnavailableException)
        {
            context.Result = new ViewResult { ViewName = "~/Views/Error/Database.cshtml", StatusCode = 503 };
            context.ExceptionHandled = true;
        }
    }
}

/// <summary>
/// ASP.NET adds its own English messages ("The Body field is required.", "The value '' is invalid.") next to the
/// app's friendly ones. Before a page is shown, drop them where the field already has its own message, and otherwise
/// replace them with plain, translatable text. Validation itself is unchanged.
/// </summary>
public sealed partial class FriendlyModelErrorsFilter : IResultFilter
{
    [System.Text.RegularExpressions.GeneratedRegex(@"^(The .+ field is required\.|The value '.*' is (invalid|not valid( for .+)?)\.|The field .+ must be a number\.|A value is required\.|A value for the '.+' parameter or property was not provided\.|The supplied value is invalid for .+\.|The value '.*' is not valid for .+\.)$", System.Text.RegularExpressions.RegexOptions.Singleline)]
    private static partial System.Text.RegularExpressions.Regex Builtin();

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.ModelState.IsValid) return;
        foreach (var (key, entry) in context.ModelState)
        {
            var builtin = entry.Errors.Where(e => Builtin().IsMatch(e.ErrorMessage)).ToList();
            if (builtin.Count == 0) continue;
            var hasOwn = entry.Errors.Count > builtin.Count;
            var required = builtin.Any(e => e.ErrorMessage.EndsWith(" field is required.", StringComparison.Ordinal) || e.ErrorMessage.StartsWith("A value", StringComparison.Ordinal));
            foreach (var e in builtin) entry.Errors.Remove(e);
            if (!hasOwn)
            {
                var field = Humanize(key);
                entry.Errors.Add(field is null
                    ? (required ? "This field is required." : "Enter a valid value.")
                    : (required ? $"{field} is required." : $"Enter a valid {field.ToLowerInvariant()}."));
            }
        }
    }

    /// <summary>Turns a model-state key such as "req.PickupInstructions" into "Pickup instructions" for a
    /// readable message. Returns null for empty/indexed keys so the generic wording is used instead.</summary>
    private static string? Humanize(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        var name = key.Contains('.') ? key[(key.LastIndexOf('.') + 1)..] : key;
        if (name.Length == 0 || name.Contains('[') || !char.IsLetter(name[0])) return null;
        var sb = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1])) sb.Append(' ').Append(char.ToLowerInvariant(c));
            else sb.Append(i == 0 ? char.ToUpperInvariant(c) : c);
        }
        return sb.ToString();
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
