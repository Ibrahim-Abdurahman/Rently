using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

/// <summary>Shared helpers for every controller: flash messages, list requests, exports and business-error handling.</summary>
public abstract class AppController : Controller
{
    protected int UserId => User.UserId();
    protected int StaffId => User.StaffId();
    protected Actor CurrentActor => User.IsStaff() ? Actor.Staff(User.StaffId(), User.DisplayName()) : User.IsUser() ? Actor.User(User.UserId(), User.DisplayName()) : Actor.System;

    protected void Flash(string message) => TempData["flash"] = message;
    protected void FlashError(string message) => TempData["flash-error"] = message;

    /// <summary>True when the request came from site.js fetch() rather than a full-page form post.</summary>
    protected bool IsAjax => Request.Headers.XRequestedWith == "fetch" || Request.Headers.XRequestedWith == "XMLHttpRequest";

    /// <summary>Active emirate names from the admin-managed Emirates table (via the mirrored setting). Single
    /// source for every emirate dropdown and filter (QA F-10).</summary>
    protected string[] Emirates() => HttpContext.RequestServices.GetRequiredService<ISettingsService>().GetList(SettingKeys.Emirates);

    /// <summary>Presentation profile of the operating country: what a region is called, the ID document, dial code, bank account style.</summary>
    protected CountryProfile Country => CountryProfiles.For(HttpContext.RequestServices.GetRequiredService<ISettingsService>().Get(SettingKeys.OperatingCountry));
    protected string RegionLabel => Country.Region;

    /// <summary>Reads standard list query-string parameters: q, sort, dir, page, size, status, from, to, f_*.</summary>
    protected ListRequest ListRequestFromQuery()
    {
        var q = Request.Query;
        var r = new ListRequest
        {
            Q = q["q"].ToString() is { Length: > 0 } s ? s : null,
            Sort = q["sort"].ToString() is { Length: > 0 } so ? so : null,
            Dir = q["dir"].ToString(),
            Status = q["status"].ToString() is { Length: > 0 } st ? st : null,
            Page = int.TryParse(q["page"], out var p) ? p : 1,
            Size = int.TryParse(q["size"], out var z) ? z : 25,
            From = DateTime.TryParseExact(q["from"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : null,
            To = DateTime.TryParseExact(q["to"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null,
        };
        foreach (var kv in q.Where(k => k.Key.StartsWith("f_", StringComparison.Ordinal))) r.Filters[kv.Key[2..]] = kv.Value.ToString();
        return r;
    }

    /// <summary>Runs a list. When ?export=csv|xlsx|pdf is present, returns the file instead of the page.</summary>
    protected async Task<IActionResult> ListPage(ListDef def, string viewName, object? extraModel = null, string? title = null)
    {
        var svc = HttpContext.RequestServices.GetRequiredService<IListService>();
        var req = ListRequestFromQuery();
        var export = Request.Query["export"].ToString();
        if (export is "csv" or "xlsx" or "pdf")
        {
            // Staff exports need the module's Export permission (derived from the action's RequirePermission).
            // Fail closed: a staff list without a RequirePermission attribute can't be exported (Super Admins always pass).
            if (User.IsStaff())
            {
                var module = ExportModule();
                var perms = HttpContext.RequestServices.GetRequiredService<IPermissionService>();
                if (module is null ? !User.IsSuperAdmin() : !await perms.HasAsync(User, module + ".Export"))
                { Response.StatusCode = 403; return View("~/Views/Error/AccessDenied.cshtml"); }
            }
            var data = await svc.RunAsync(def, req, export: true);
            return await ExportFileAsync(def, data.Rows, export, title ?? def.Name);
        }
        var result = await svc.RunAsync(def, req);
        ViewData["Extra"] = extraModel;
        return View(viewName, result);
    }

    protected async Task<IActionResult> ExportFileAsync(ListDef def, IEnumerable<Row> rows, string format, string title)
    {
        var ex = HttpContext.RequestServices.GetRequiredService<IExportService>();
        var (headers, cells) = ex.Table(def, rows.Take(50_000));
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);
        var name = new string(title.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-') + "-" + stamp;
        await HttpContext.RequestServices.GetRequiredService<IAuditService>().LogAsync("Exported " + title + " (" + format.ToUpperInvariant() + ")", ExportModule() ?? "Reports", null, null, cells.Count + " rows");
        return format switch
        {
            "csv" => File(ex.Csv(headers, cells), "text/csv", name + ".csv"),
            "xlsx" => File(ex.Xlsx(title, headers, cells), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx"),
            _ => File(HttpContext.RequestServices.GetRequiredService<IPdfService>().Table(title, "Exported " + HttpContext.RequestServices.GetRequiredService<Fmt>().DateTime(DateTime.UtcNow), headers, cells.Take(5000).ToList()), "application/pdf", name + ".pdf"),
        };
    }

    /// <summary>Runs a state-changing action, turning BusinessException into a flash error and redirecting back.</summary>
    protected async Task<IActionResult> Try(Func<Task> action, string success, string redirect)
    {
        try
        {
            await action();
            Flash(success);
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return LocalRedirect(redirect);
    }

    /// <summary>The admin module of the current action, taken from its RequirePermission attribute (e.g. "Bookings"), or null.</summary>
    private string? ExportModule() =>
        HttpContext.GetEndpoint()?.Metadata.GetOrderedMetadata<RequirePermissionAttribute>().FirstOrDefault()?.Permission.Split('.')[0];

    protected IActionResult BackOr(string fallback)
    {
        // Works for form posts and for plain GET/redirect requests (Request.Form throws without a form body).
        var r = Request.HasFormContentType && Request.Form.TryGetValue("returnUrl", out var v) ? v.ToString()
              : Request.Query.TryGetValue("returnUrl", out var q) ? q.ToString() : null;
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(r) ? r! : fallback);
    }

    protected void AddErrors(Dictionary<string, string> errors)
    {
        foreach (var (k, v) in errors) ModelState.AddModelError(k, v);
    }
}

[Area("Customer")]
[Authorize(Policy = AuthConstants.CustomerPolicy)]
public abstract class CustomerBaseController : AppController { }

[Area("Member")]
[Authorize(Policy = AuthConstants.MemberPolicy)]
public abstract class MemberBaseController : AppController { }

/// <summary>Every admin controller: staff cookie only, plus a forced password change when required.</summary>
[Area("Admin")]
[Authorize(Policy = AuthConstants.StaffPolicy)]
[ForcePasswordChange]
public abstract class AdminBaseController : AppController
{
    protected Task<bool> Can(string permission) => HttpContext.RequestServices.GetRequiredService<IPermissionService>().HasAsync(User, permission);
}

public sealed class ForcePasswordChangeAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var u = context.HttpContext.User;
        if (u.IsStaff() && u.HasClaim("rently:mustchange", "1"))
        {
            var path = context.HttpContext.Request.Path;
            if (!path.StartsWithSegments("/admin/change-password") && !path.StartsWithSegments("/admin/logout"))
                context.Result = new RedirectResult("/admin/change-password");
        }
    }
}
