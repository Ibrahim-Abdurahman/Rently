using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin;

public sealed class SettingsPageModel
{
    public required SettingPage Page { get; init; }
    public Dictionary<string, string?> Values { get; init; } = new();
    public Dictionary<string, string> Errors { get; init; } = new();
}

[Route("admin/settings")]
public sealed class SettingsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuditService _audit;
    public SettingsController(IDb db, ISettingsService s, IAuditService audit) { _db = db; _s = s; _audit = audit; }
    private const string V = "~/Areas/Admin/Views/Settings/";

    [HttpGet("")]
    [RequirePermission("Settings.View")]
    public IActionResult Root() => LocalRedirect("/admin/settings/general");

    [HttpGet("{key}")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> Page(string key)
    {
        var page = SettingsCatalog.Page(key);
        if (page is null) return NotFound();
        if (page.Custom == "account") return await Account();
        if (!await Can(page.Custom == "backup" ? "Backup.View" : "Settings.View")) { Response.StatusCode = 403; return View("~/Views/Error/AccessDenied.cshtml"); }
        switch (page.Custom)
        {
            case "commission": return LocalRedirect("/admin/commissions");
            case "backup": return await Backup();
            case "system": return await SystemInfo();
        }
        var values = page.Sections.SelectMany(s => s.Fields).ToDictionary(f => f.Key, f => f.Type == FieldType.Secret ? (_s.HasSecret(f.Key) ? "set" : null) : _s.Get(f.Key));
        ViewData["CanEdit"] = await Can("Settings.Edit");
        return View(V + "Page.cshtml", new SettingsPageModel { Page = page, Values = values });
    }

    [HttpPost("{key}")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> Save(string key)
    {
        var page = SettingsCatalog.Page(key);
        if (page is null || page.Custom is not null) return NotFound();
        var form = new Dictionary<string, string?>();
        foreach (var f in page.Sections.SelectMany(s => s.Fields))
        {
            var vals = Request.Form[f.Key];
            form[f.Key] = f.Type switch
            {
                FieldType.Bool => vals.Contains("true") ? "true" : "false",
                FieldType.Multi => string.Join("|", vals.Where(v => !string.IsNullOrEmpty(v))),
                _ => vals.Count > 0 ? vals[^1] : null,
            };
        }
        var errors = await _s.SavePageAsync(key, form, User.DisplayName(), StaffId);
        if (errors.Count > 0)
        {
            foreach (var (k, v) in errors) ModelState.AddModelError(k, v);
            var shown = form.ToDictionary(kv => kv.Key, kv => SettingsCatalog.Field(kv.Key)?.Type == FieldType.Secret ? (_s.HasSecret(kv.Key) ? "set" : null) : kv.Value);
            ViewData["CanEdit"] = true;
            return View(V + "Page.cshtml", new SettingsPageModel { Page = page, Values = shown, Errors = errors });
        }
        Flash($"{page.Title} settings saved.");
        return LocalRedirect($"/admin/settings/{key}");
    }

    [HttpPost("payment-gateway/test")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> TestGateway([FromServices] IPaymentService payments)
    {
        var result = await payments.TestConnectionAsync();
        await _audit.LogAsync("Tested payment gateway connection", "Settings", "payment-gateway", null, result);
        if (result.StartsWith("Connected", StringComparison.Ordinal) || result.StartsWith("Sandbox", StringComparison.Ordinal)) Flash(result); else FlashError(result);
        return LocalRedirect("/admin/settings/payment-gateway");
    }

    // ---------------------------------------------------------------- My admin account
    private async Task<IActionResult> Account()
    {
        var me = await _db.QuerySingleAsync(@"SELECT a.StaffId, a.FullName, a.Email, a.Mobile, a.JobTitle, a.ProfileFileId, a.LastLoginUtc, a.PasswordChangedUtc, r.Name AS RoleName
            FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE a.StaffId = @sid", new { sid = StaffId });
        if (me is null) return NotFound();
        var m = new FinDetail
        {
            Main = me,
            Lists =
            {
                ["sessions"] = await _db.QueryAsync("SELECT SessionId, CreatedUtc, LastSeenUtc, ExpiresUtc, Ip, UserAgent FROM dbo.UserSessions WHERE StaffId = @sid AND RevokedUtc IS NULL AND ExpiresUtc > SYSUTCDATETIME() ORDER BY LastSeenUtc DESC", new { sid = StaffId }),
                ["logins"] = await _db.QueryAsync("SELECT TOP 10 Ip, Succeeded, Reason, CreatedUtc FROM dbo.LoginAttempts WHERE IsStaff = 1 AND Email = @e ORDER BY Id DESC", new { e = Validation.NormalizeEmail(me.Str("Email")) }),
            }
        };
        ViewData["CurrentSession"] = User.SessionId();
        return View(V + "Account.cshtml", m);
    }

    [HttpPost("account/profile")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> SaveProfile(string? fullName, string? mobile, string? jobTitle, [FromServices] IFileStorage files)
    {
        var name = Validation.Clean(fullName, 120);
        if (name.Length < 3) { FlashError("Enter your full name."); return LocalRedirect("/admin/settings/account"); }
        if (!string.IsNullOrWhiteSpace(mobile) && !Validation.IsPhone(mobile)) { FlashError("Enter a valid mobile number."); return LocalRedirect("/admin/settings/account"); }
        Guid? photo = null;
        var upload = Request.Form.Files["photo"];
        if (upload is { Length: > 0 })
        {
            try { photo = (await files.SaveAsync(upload, "profile", false, null, StaffId)).FileId; }
            catch (BusinessException ex) { FlashError(ex.Message); return LocalRedirect("/admin/settings/account"); }
        }
        await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET FullName = @name, Mobile = @mobile, JobTitle = @job, ProfileFileId = COALESCE(@photo, ProfileFileId), UpdatedUtc = SYSUTCDATETIME() WHERE StaffId = @sid",
            new { name, mobile = string.IsNullOrWhiteSpace(mobile) ? null : Validation.NormalizePhone(mobile), job = Validation.Clean(jobTitle, 120) is { Length: > 0 } j ? j : null, photo, sid = StaffId });
        await _audit.LogAsync("Updated own staff profile", "Staff", "S-" + StaffId);
        Flash("Profile saved. Your new name shows after your next sign-in.");
        return LocalRedirect("/admin/settings/account");
    }

    [HttpPost("account/password")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> ChangePassword(string? current, string? next, string? confirm, [FromServices] IAuthService auth)
    {
        if (next != confirm) { FlashError("The new passwords don't match."); return LocalRedirect("/admin/settings/account"); }
        var err = await auth.ChangeStaffPasswordAsync(StaffId, current ?? "", next ?? "", User.SessionId());
        if (err is not null) FlashError(err); else Flash("Password changed. Your other sessions have been signed out.");
        return LocalRedirect("/admin/settings/account");
    }

    [HttpPost("account/sessions/revoke")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> RevokeSession(Guid? sessionId, [FromServices] IAuthService auth)
    {
        if (sessionId is { } sid && sid != User.SessionId())
        {
            await _db.ExecuteAsync("UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = N'revoked by owner' WHERE SessionId = @sid AND StaffId = @staff AND RevokedUtc IS NULL", new { sid, staff = StaffId });
            await _audit.LogAsync("Signed out a session", "Security", "S-" + StaffId, null, sid.ToString()[..8]);
            Flash("Session signed out.");
        }
        else if (sessionId is null)
        {
            await auth.RevokeSessionsAsync(null, StaffId, User.SessionId(), "signed out other sessions");
            await _audit.LogAsync("Signed out all other sessions", "Security", "S-" + StaffId);
            Flash("All other sessions signed out.");
        }
        return LocalRedirect("/admin/settings/account");
    }

    // ---------------------------------------------------------------- Backup
    private async Task<IActionResult> Backup()
    {
        var history = await _db.QueryAsync("SELECT TOP 50 h.*, s.FullName AS StaffName FROM dbo.BackupHistory h LEFT JOIN dbo.StaffAccounts s ON s.StaffId = h.ByStaffId ORDER BY h.BackupId DESC");
        ViewData["BackupPath"] = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Rently:BackupPath"];
        ViewData["CanRun"] = await Can("Backup.Create");
        return View(V + "Backup.cshtml", history);
    }

    [HttpPost("backup/run")]
    [RequirePermission("Backup.Create")]
    public async Task<IActionResult> RunBackup([FromServices] IConfiguration cfg, [FromServices] ILogger<SettingsController> log)
    {
        var folder = cfg["Rently:BackupPath"];
        if (string.IsNullOrWhiteSpace(folder)) { FlashError("Set Rently:BackupPath in the server configuration first (a folder the SQL Server service account can write to)."); return LocalRedirect("/admin/settings/backup"); }
        var name = $"Rently_{DateTime.UtcNow:yyyyMMdd_HHmmss}.bak";
        var path = Path.Combine(folder, name);
        var id = await _db.ScalarAsync<int>("INSERT INTO dbo.BackupHistory (BackupName, BackupType, Status, ByStaffId) OUTPUT INSERTED.BackupId VALUES (@name, N'Full (copy-only)', N'Running', @sid)", new { name, sid = StaffId });
        try
        {
            await _db.ExecuteAsync("DECLARE @db sysname = DB_NAME(); BACKUP DATABASE @db TO DISK = @path WITH COPY_ONLY, INIT, CHECKSUM;", new { path });
            await _db.ExecuteAsync("UPDATE dbo.BackupHistory SET Status = N'Completed', Details = @d WHERE BackupId = @id", new { id, d = path });
            await _audit.LogAsync("Ran database backup", "Backup", name, null, path);
            Flash($"Backup completed: {name}");
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            log.LogError(ex, "Backup failed");
            var msg = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            await _db.ExecuteAsync("UPDATE dbo.BackupHistory SET Status = N'Failed', Details = @d WHERE BackupId = @id", new { id, d = msg });
            await _audit.LogAsync("Database backup failed", "Backup", name, null, msg, "Failure");
            FlashError("Backup failed: " + msg);
        }
        return LocalRedirect("/admin/settings/backup");
    }

    // ---------------------------------------------------------------- System information
    private async Task<IActionResult> SystemInfo()
    {
        var env = HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var cfg = HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var info = new List<(string, string?)>
        {
            ("Application version", Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0.0"),
            ("Environment", env.EnvironmentName),
            (".NET runtime", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription),
            ("Operating system", System.Runtime.InteropServices.RuntimeInformation.OSDescription),
            ("Server time (UTC)", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
            ("Display time zone", _s.Zone.Id),
            ("Payment mode", _s.Get(SettingKeys.PaymentMode)),
            ("Email sending", _s.GetBool(SettingKeys.SmtpEnabled) ? "On" : "Off"),
            ("SMS sending", _s.GetBool(SettingKeys.SmsEnabled) ? "On" : "Off"),
            ("Maintenance mode", _s.GetBool(SettingKeys.MaintenanceMode) ? "On" : "Off"),
        };
        var uploads = string.IsNullOrWhiteSpace(cfg["Rently:UploadsPath"]) ? Path.Combine(env.ContentRootPath, "App_Data", "uploads") : cfg["Rently:UploadsPath"]!;
        var keys = string.IsNullOrWhiteSpace(cfg["Rently:KeysPath"]) ? Path.Combine(env.ContentRootPath, "App_Data", "keys") : cfg["Rently:KeysPath"]!;
        var logs = Path.Combine(env.ContentRootPath, "App_Data", "logs");
        var storage = new List<(string, string?)> { ("Uploads folder", Fin.FolderSize(uploads)), ("Log files", Fin.FolderSize(logs)),
            ("Data protection keys", Directory.Exists(keys) ? "Present – back this folder up; without it saved secrets and IBANs can't be decrypted" : "Not created yet") };
        var db = await _db.QuerySingleAsync(@"SELECT @@VERSION AS Version, DB_NAME() AS Name,
            (SELECT CAST(SUM(CAST(size AS bigint)) * 8 / 1024.0 AS decimal(12,1)) FROM sys.database_files) AS SizeMb,
            (SELECT MAX(Version) FROM dbo.SchemaVersions) AS SchemaVersion");
        var counts = await _db.QuerySingleAsync(@"SELECT (SELECT COUNT(1) FROM dbo.Users) AS Users, (SELECT COUNT(1) FROM dbo.MemberProfiles) AS Members, (SELECT COUNT(1) FROM dbo.Listings WHERE IsDeleted = 0) AS Listings,
            (SELECT COUNT(1) FROM dbo.Bookings) AS Bookings, (SELECT COUNT(1) FROM dbo.Payments) AS Payments, (SELECT COUNT(1) FROM dbo.AuditLogs) AS AuditEntries, (SELECT COUNT(1) FROM dbo.StoredFiles WHERE IsDeleted = 0) AS Files,
            (SELECT COUNT(1) FROM dbo.NotificationDeliveryLogs WHERE Status = N'Queued') AS QueuedMessages, (SELECT COUNT(1) FROM dbo.NotificationDeliveryLogs WHERE Status = N'Failed') AS FailedMessages,
            (SELECT COUNT(1) FROM dbo.Refunds WHERE Status = N'Pending') AS PendingRefunds, (SELECT COUNT(1) FROM dbo.UserSessions WHERE RevokedUtc IS NULL AND ExpiresUtc > SYSUTCDATETIME()) AS ActiveSessions");
        var m = new FinDetail { Main = counts ?? new Row(), Lists = { ["db"] = db is null ? new() : new List<Row> { db } } };
        ViewData["Info"] = info;
        ViewData["Storage"] = storage;
        return View(V + "System.cshtml", m);
    }
}
