using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin;

[Route("admin/reports")]
public sealed class ReportsController : AdminBaseController
{
    private readonly IReportService _reports;
    private readonly Fmt _fmt;
    public ReportsController(IReportService reports, Fmt fmt) { _reports = reports; _fmt = fmt; }

    [HttpGet("")]
    [RequirePermission("Reports.View")]
    public IActionResult Index() => View("~/Areas/Admin/Views/Reports/Index.cshtml", _reports.All);

    [HttpGet("{slug}")]
    [RequirePermission("Reports.View")]
    public async Task<IActionResult> Report(string slug, string? from, string? to, string? export,
        [FromServices] IExportService exporter, [FromServices] IPdfService pdf, [FromServices] IAuditService audit)
    {
        var def = _reports.Find(slug);
        if (def is null) return NotFound();
        var today = _fmt.Local(DateTime.UtcNow).Date;
        var fromLocal = DateTime.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : today.AddDays(-29);
        var toLocal = DateTime.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : today;
        if (toLocal < fromLocal) (fromLocal, toLocal) = (toLocal, fromLocal);
        if ((toLocal - fromLocal).TotalDays > 3660) fromLocal = toLocal.AddDays(-3660);
        var result = await _reports.RunAsync(def, _fmt.ToUtc(fromLocal), _fmt.ToUtc(toLocal.AddDays(1)));

        if (export is "csv" or "xlsx" or "pdf")
        {
            if (!await Can("Reports.Export")) { Response.StatusCode = 403; return View("~/Views/Error/AccessDenied.cshtml"); }
            var listDef = new ListDef { Name = def.Title, Select = "", Columns = def.Columns };
            var (headers, cells) = exporter.Table(listDef, result.Rows);
            var name = $"{def.Slug}-{fromLocal:yyyyMMdd}-{toLocal:yyyyMMdd}";
            await audit.LogAsync($"Exported report {def.Title} ({export.ToUpperInvariant()})", "Reports", def.Slug, null, $"{fromLocal:yyyy-MM-dd} to {toLocal:yyyy-MM-dd}, {cells.Count} rows");
            return export switch
            {
                "csv" => File(exporter.Csv(headers, cells), "text/csv", name + ".csv"),
                "xlsx" => File(exporter.Xlsx(def.Title, headers, cells), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx"),
                _ => File(pdf.Table(def.Title, $"{_fmt.Date(result.FromUtc)} – {_fmt.Date(result.ToUtc.AddDays(-1))}", headers, cells), "application/pdf", name + ".pdf"),
            };
        }
        ViewData["From"] = fromLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewData["To"] = toLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewData["CanExport"] = await Can("Reports.Export");
        ViewData["Charts"] = true;
        return View("~/Areas/Admin/Views/Reports/Report.cshtml", result);
    }
}

[Route("admin/audit")]
public sealed class AuditController : AdminBaseController
{
    private readonly IDb _db;
    public AuditController(IDb db) { _db = db; }

    [HttpGet("")]
    [RequirePermission("AuditLogs.View")]
    public async Task<IActionResult> Index()
    {
        if (Request.Query.ContainsKey("export") && !await Can("AuditLogs.Export")) { Response.StatusCode = 403; return View("~/Views/Error/AccessDenied.cshtml"); }
        var def = new ListDef
        {
            Name = "Audit log",
            Select = "SELECT a.AuditId, a.CreatedUtc, a.ActorType, a.ActorName, a.Action, a.Module, a.RecordRef, a.OldValue, a.NewValue, a.Outcome, a.Ip FROM dbo.AuditLogs a",
            Columns = new[]
            {
                new Col("CreatedUtc", "When", ColKind.DateTime, LinkFormat: "/admin/audit/{AuditId}"), new Col("ActorName", "Who"), new Col("ActorType", "Actor type"), new Col("Action", "Action"),
                new Col("Module", "Module"), new Col("RecordRef", "Record"), new Col("NewValue", "Change", Sortable: false), new Col("Outcome", "Outcome", ColKind.Status), new Col("Ip", "IP address"),
            },
            SearchSql = new[] { "a.Action", "a.ActorName", "a.RecordRef", "a.NewValue" },
            Filters = new[]
            {
                new Filter("module", "Module", "a.Module", Fin.Opts(Perm.Modules.Select(m => m.Code).Concat(new[] { "Security", "Files" }).Distinct().OrderBy(x => x).ToArray())),
                new Filter("actor", "Actor type", "a.ActorType", Fin.Opts("Admin", "User", "System")),
                new Filter("outcome", "Outcome", "a.Outcome", Fin.Opts("Success", "Failure")),
            },
            DateSql = "a.CreatedUtc",
            DefaultSort = "x.AuditId DESC",
        };
        ViewData["Head"] = new PageHead("Audit log", "Append-only record of every important change: who, what, when and from where. Entries can't be edited or deleted.",
            new[] { Fin.Home, new Crumb("Audit log") }, Fin.Links(("Security events", "/admin/audit/security", "light")));
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search action, person, record…", EmptyTitle = "No audit entries", EmptyIcon = "clock-history", Exports = await Can("AuditLogs.Export") };
        return await ListPage(def, Fin.ListView, title: "Audit log");
    }

    [HttpGet("{id:long}")]
    [RequirePermission("AuditLogs.View")]
    public async Task<IActionResult> Detail(long id)
    {
        var a = await _db.QuerySingleAsync("SELECT * FROM dbo.AuditLogs WHERE AuditId = @id", new { id });
        return a is null ? NotFound() : View("~/Areas/Admin/Views/Audit/Detail.cshtml", a);
    }

    [HttpGet("security")]
    [RequirePermission("AuditLogs.View")]
    public async Task<IActionResult> Security(string? tab)
    {
        ListDef def;
        if (tab == "logins")
        {
            def = new ListDef
            {
                Name = "Sign-in attempts",
                Select = "SELECT l.Id, l.CreatedUtc, l.Email, CASE WHEN l.IsStaff = 1 THEN N'Staff' ELSE N'Customer' END AS Account, l.Ip, CASE WHEN l.Succeeded = 1 THEN N'Successful' ELSE N'Failed' END AS Result, l.Reason FROM dbo.LoginAttempts l",
                Columns = new[] { new Col("CreatedUtc", "When", ColKind.DateTime), new Col("Email", "Email"), new Col("Account", "Account"), new Col("Ip", "IP address"), new Col("Result", "Result", ColKind.Status), new Col("Reason", "Reason") },
                SearchSql = new[] { "l.Email", "l.Ip" },
                StatusSql = "Result",
                Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("failed", "Failed", new[] { "Failed" }), new StatusTab("ok", "Successful", new[] { "Successful" }) },
                Filters = new[] { new Filter("acct", "Account", "CASE WHEN l.IsStaff = 1 THEN N'Staff' ELSE N'Customer' END", Fin.Opts("Staff", "Customer")) },
                DateSql = "l.CreatedUtc",
                DefaultSort = "x.Id DESC",
            };
        }
        else
        {
            def = new ListDef
            {
                Name = "Security events",
                Select = "SELECT e.EventId, e.CreatedUtc, e.EventType, e.Subject, e.Ip, e.Path, e.Details FROM dbo.SecurityEvents e",
                Columns = new[] { new Col("CreatedUtc", "When", ColKind.DateTime), new Col("EventType", "Event"), new Col("Subject", "Subject"), new Col("Ip", "IP address"), new Col("Path", "Path"), new Col("Details", "Details", Sortable: false) },
                SearchSql = new[] { "e.EventType", "e.Subject", "e.Ip", "e.Path" },
                Filters = new[] { new Filter("type", "Event", "e.EventType", Fin.Opts("LoginFailed", "AdminLoginFailed", "AdminLoginBlockedIp", "AccessDenied", "PasswordResetUnknownEmail", "WebhookSignatureInvalid", "PaymentAmountMismatch")) },
                DateSql = "e.CreatedUtc",
                DefaultSort = "x.EventId DESC",
            };
        }
        var tabs = Fin.Links(("Security events", "/admin/audit/security", tab == "logins" ? "light" : "primary"), ("Sign-in attempts", "/admin/audit/security?tab=logins", tab == "logins" ? "primary" : "light"), ("Audit log", "/admin/audit", "light"));
        ViewData["Head"] = new PageHead("Security events", "Failed sign-ins, blocked access, invalid webhook signatures and other security signals.", new[] { Fin.Home, new Crumb("Audit log", "/admin/audit"), new Crumb("Security") }, tabs);
        ViewData["Table"] = new TableOptions { EmptyTitle = "Nothing recorded", EmptyIcon = "shield-check", Exports = await Can("AuditLogs.Export") };
        return await ListPage(def, Fin.ListView, title: def.Name);
    }
}
