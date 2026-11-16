using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class StaffForm
{
    public int StaffId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public string? JobTitle { get; set; }
    public int RoleId { get; set; }
    public int? LocationId { get; set; }
    public bool RestrictFinancial { get; set; }
    public bool RestrictSensitive { get; set; }
}

public sealed class StaffFormModel
{
    public required StaffForm Form { get; init; }
    public List<Row> Roles { get; init; } = new();
    public List<Row> Locations { get; init; } = new();
    public Row? Existing { get; init; }
    public List<Row> Sessions { get; init; } = new();
}

[Route("admin/staff")]
public sealed class StaffController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IAuthService _auth;
    private readonly IPermissionService _perm;
    public StaffController(IDb db, IAuditService audit, IAuthService auth, IPermissionService perm) { _db = db; _audit = audit; _auth = auth; _perm = perm; }

    [HttpGet("")]
    [RequirePermission("Staff.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Staff",
            Select = @"SELECT a.StaffId, a.FullName, a.Email, a.JobTitle, a.Status, a.LastLoginUtc, a.CreatedUtc, a.ProfileFileId AS Photo, r.Name AS RoleName, l.Name AS LocationName,
                       CASE WHEN a.LockoutEndUtc > SYSUTCDATETIME() THEN N'Locked' ELSE N'' END AS Lock FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId LEFT JOIN dbo.RentlyLocations l ON l.LocationId = a.LocationId",
            Where = "a.IsDeleted = 0",
            Columns = new[]
            {
                new Col("FullName", "Staff member", ColKind.Person, SubKey: "Email", ImageKey: "Photo"), new Col("JobTitle", "Job title"), new Col("RoleName", "Role"),
                new Col("LocationName", "Location"), new Col("LastLoginUtc", "Last login", ColKind.DateTime), new Col("Lock", "Lockout", ColKind.Status), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "a.FullName", "a.Email", "r.Name" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("active", "Active", new[] { "Active" }), new StatusTab("disabled", "Disabled", new[] { "Disabled" }) },
            DefaultSort = "x.FullName ASC",
        };
        ViewData["Head"] = Head("Staff", "People who can sign in to the admin panel.", "Staff", actions: Link("/admin/staff/new", "Add staff member", "btn btn-primary"));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/staff/{StaffId}", EmptyIcon = "person-gear" };
        return ListPage(def, ListView, null, "Staff");
    }

    private async Task<StaffFormModel> BuildModel(StaffForm f, Row? existing = null) => new()
    {
        Form = f,
        Existing = existing,
        Roles = await _db.QueryAsync("SELECT RoleId, Name, IsSuperAdmin FROM dbo.Roles WHERE IsDeleted = 0 ORDER BY IsSuperAdmin DESC, Name"),
        Locations = await _db.QueryAsync("SELECT LocationId, Name FROM dbo.RentlyLocations WHERE IsDeleted = 0 ORDER BY Name"),
        Sessions = existing is null ? new() : await _db.QueryAsync("SELECT TOP 20 SessionId, CreatedUtc, LastSeenUtc, RevokedUtc, Ip FROM dbo.UserSessions WHERE StaffId = @id ORDER BY CreatedUtc DESC", new { id = f.StaffId }),
    };

    [HttpGet("new")]
    [RequirePermission("Staff.Create")]
    public async Task<IActionResult> New() => View("Form", await BuildModel(new StaffForm()));

    [HttpGet("{id:int}")]
    [RequirePermission("Staff.View")]
    public async Task<IActionResult> Edit(int id)
    {
        var a = await _db.QuerySingleAsync("SELECT a.*, r.Name AS RoleName, r.IsSuperAdmin FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE a.StaffId = @id AND a.IsDeleted = 0", new { id });
        if (a is null) return NotFound();
        var f = new StaffForm
        {
            StaffId = id, FullName = a.Str("FullName"), Email = a.Str("Email"), Mobile = a.StrOrNull("Mobile"), JobTitle = a.StrOrNull("JobTitle"), RoleId = a.Int("RoleId"),
            LocationId = a.IntOrNull("LocationId"), RestrictFinancial = a.Bool("RestrictFinancial"), RestrictSensitive = a.Bool("RestrictSensitive"),
        };
        return View("Form", await BuildModel(f, a));
    }

    private async Task Validate(StaffForm f)
    {
        f.FullName = Clean(f.FullName, 120); f.Email = Clean(f.Email, 256); f.Mobile = Clean(f.Mobile, 30); f.JobTitle = Clean(f.JobTitle, 120);
        if (f.FullName.Length < 3) ModelState.AddModelError(nameof(f.FullName), "Enter the full name.");
        if (!Validation.IsEmail(f.Email)) ModelState.AddModelError(nameof(f.Email), "Enter a valid email address.");
        if (f.Mobile.Length > 0 && !Validation.IsPhone(f.Mobile)) ModelState.AddModelError(nameof(f.Mobile), "Enter a valid mobile number.");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Roles WHERE RoleId = @r AND IsDeleted = 0", new { r = f.RoleId }) == 0) ModelState.AddModelError(nameof(f.RoleId), "Choose a role.");
        if (f.LocationId is { } loc && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.RentlyLocations WHERE LocationId = @loc AND IsDeleted = 0", new { loc }) == 0) ModelState.AddModelError(nameof(f.LocationId), "Choose a valid location.");
    }

    [HttpPost("new")]
    [RequirePermission("Staff.Create")]
    public async Task<IActionResult> Create(StaffForm f)
    {
        await Validate(f);
        if (await IsSuperRole(f.RoleId) && !User.IsSuperAdmin()) ModelState.AddModelError(nameof(f.RoleId), "Only a Super Admin can create another Super Admin.");
        if (!ModelState.IsValid) return View("Form", await BuildModel(f));
        try
        {
            var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.StaffAccounts (Email, EmailNormalized, FullName, Mobile, JobTitle, PasswordHash, RoleId, LocationId, RestrictFinancial, RestrictSensitive, MustChangePassword)
                                                 OUTPUT INSERTED.StaffId VALUES (@Email, @norm, @FullName, @mobile, @job, @hash, @RoleId, @LocationId, @RestrictFinancial, @RestrictSensitive, 1)",
                new { f.Email, norm = Validation.NormalizeEmail(f.Email), f.FullName, mobile = f.Mobile is { Length: > 0 } ? f.Mobile : null, job = f.JobTitle is { Length: > 0 } ? f.JobTitle : null,
                      hash = Passwords.Hash(Tokens.NewToken()), f.RoleId, f.LocationId, f.RestrictFinancial, f.RestrictSensitive });
            await _audit.LogAsync("Created staff account", "Staff", "S-" + id, null, $"{f.FullName} <{f.Email}>");
            await _auth.RequestPasswordResetAsync(f.Email, true);
            Flash("Staff account created. An invitation to set a password has been emailed (valid 30 minutes; resend from their page if needed).");
            return Redirect($"/admin/staff/{id}");
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex))
        {
            ModelState.AddModelError(nameof(f.Email), "A staff account with this email already exists.");
            return View("Form", await BuildModel(f));
        }
    }

    private async Task<bool> IsSuperRole(int roleId) => await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Roles WHERE RoleId = @roleId AND IsSuperAdmin = 1", new { roleId }) > 0;

    private Task<int> ActiveSupers(int? excluding) => _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId
        WHERE r.IsSuperAdmin = 1 AND a.Status = N'Active' AND a.IsDeleted = 0 AND (@excluding IS NULL OR a.StaffId <> @excluding)", new { excluding });

    [HttpPost("{id:int}")]
    [RequirePermission("Staff.Edit")]
    public async Task<IActionResult> Update(int id, StaffForm f)
    {
        f.StaffId = id;
        var a = await _db.QuerySingleAsync("SELECT a.*, r.IsSuperAdmin, r.Name AS RoleName FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE a.StaffId = @id AND a.IsDeleted = 0", new { id });
        if (a is null) return NotFound();
        await Validate(f);
        var toSuper = await IsSuperRole(f.RoleId);
        if ((toSuper || a.Bool("IsSuperAdmin")) && !User.IsSuperAdmin()) ModelState.AddModelError(nameof(f.RoleId), "Only a Super Admin can change Super Admin accounts.");
        if (a.Bool("IsSuperAdmin") && !toSuper && await ActiveSupers(id) == 0) ModelState.AddModelError(nameof(f.RoleId), "This is the last active Super Admin; keep the role.");
        if (!ModelState.IsValid) return View("Form", await BuildModel(f, a));
        var roleChanged = a.Int("RoleId") != f.RoleId || a.Bool("RestrictFinancial") != f.RestrictFinancial || a.Bool("RestrictSensitive") != f.RestrictSensitive;
        try
        {
            await _db.ExecuteAsync(@"UPDATE dbo.StaffAccounts SET FullName = @FullName, Email = @Email, EmailNormalized = @norm, Mobile = @mobile, JobTitle = @job, RoleId = @RoleId, LocationId = @LocationId,
                                     RestrictFinancial = @RestrictFinancial, RestrictSensitive = @RestrictSensitive, UpdatedUtc = SYSUTCDATETIME(),
                                     SecurityStamp = CASE WHEN @roleChanged = 1 THEN NEWID() ELSE SecurityStamp END WHERE StaffId = @id",
                new { id, f.FullName, f.Email, norm = Validation.NormalizeEmail(f.Email), mobile = f.Mobile is { Length: > 0 } ? f.Mobile : null, job = f.JobTitle is { Length: > 0 } ? f.JobTitle : null,
                      f.RoleId, f.LocationId, f.RestrictFinancial, f.RestrictSensitive, roleChanged });
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex))
        {
            ModelState.AddModelError(nameof(f.Email), "Another staff account uses this email.");
            return View("Form", await BuildModel(f, a));
        }
        await _audit.LogAsync("Updated staff account", "Staff", "S-" + id, $"{a.Str("FullName")}, role {a.Str("RoleName")}", $"{f.FullName}, role id {f.RoleId}");
        Flash(roleChanged && id == StaffId ? "Saved. Your access changed, so please sign in again." : roleChanged ? "Saved. The staff member must sign in again for the new access to apply." : "Staff account saved.");
        return Redirect($"/admin/staff/{id}");
    }

    [HttpPost("{id:int}/disable")]
    [RequirePermission("Staff.Edit")]
    public async Task<IActionResult> Disable(int id, string? reason)
    {
        if (id == StaffId) { FlashError("You can't disable your own account."); return Redirect($"/admin/staff/{id}"); }
        var a = await _db.QuerySingleAsync("SELECT a.Status, r.IsSuperAdmin FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE a.StaffId = @id AND a.IsDeleted = 0", new { id });
        if (a is null) return NotFound();
        if (a.Bool("IsSuperAdmin") && !User.IsSuperAdmin()) { FlashError("Only a Super Admin can disable a Super Admin."); return Redirect($"/admin/staff/{id}"); }
        if (a.Bool("IsSuperAdmin") && await ActiveSupers(id) == 0) { FlashError("You can't disable the last active Super Admin."); return Redirect($"/admin/staff/{id}"); }
        await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET Status = N'Disabled', SecurityStamp = NEWID(), UpdatedUtc = SYSUTCDATETIME() WHERE StaffId = @id", new { id });
        await _auth.RevokeSessionsAsync(null, id, null, "account disabled");
        await _audit.LogAsync("Disabled staff account", "Staff", "S-" + id, a.Str("Status"), "Disabled – " + Clean(reason, 300));
        Flash("Staff account disabled and signed out.");
        return Redirect($"/admin/staff/{id}");
    }

    [HttpPost("{id:int}/enable")]
    [RequirePermission("Staff.Edit")]
    public async Task<IActionResult> Enable(int id)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET Status = N'Active', FailedLoginCount = 0, LockoutEndUtc = NULL, UpdatedUtc = SYSUTCDATETIME() WHERE StaffId = @id AND IsDeleted = 0", new { id });
        if (n == 0) return NotFound();
        await _audit.LogAsync("Enabled staff account", "Staff", "S-" + id, "Disabled", "Active");
        Flash("Staff account enabled.");
        return Redirect($"/admin/staff/{id}");
    }

    [HttpPost("{id:int}/invite")]
    [RequirePermission("Staff.Edit")]
    public async Task<IActionResult> Invite(int id)
    {
        var email = await _db.ScalarAsync<string>("SELECT Email FROM dbo.StaffAccounts WHERE StaffId = @id AND IsDeleted = 0 AND Status = N'Active'", new { id });
        if (email is null) { FlashError("Only active accounts can be invited."); return Redirect($"/admin/staff/{id}"); }
        await _auth.RequestPasswordResetAsync(email, true);
        await _audit.LogAsync("Sent staff password link", "Staff", "S-" + id);
        Flash("A password set-up link has been emailed.");
        return Redirect($"/admin/staff/{id}");
    }

    [HttpPost("{id:int}/delete")]
    [RequirePermission("Staff.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        if (id == StaffId) { FlashError("You can't delete your own account."); return Redirect($"/admin/staff/{id}"); }
        var a = await _db.QuerySingleAsync("SELECT a.FullName, r.IsSuperAdmin FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE a.StaffId = @id AND a.IsDeleted = 0", new { id });
        if (a is null) return NotFound();
        if (a.Bool("IsSuperAdmin") && (!User.IsSuperAdmin() || await ActiveSupers(id) == 0)) { FlashError("This Super Admin account can't be deleted."); return Redirect($"/admin/staff/{id}"); }
        await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET IsDeleted = 1, Status = N'Disabled', SecurityStamp = NEWID() WHERE StaffId = @id", new { id });
        await _auth.RevokeSessionsAsync(null, id, null, "account deleted");
        await _audit.LogAsync("Deleted staff account", "Staff", "S-" + id, a.Str("FullName"), "Deleted");
        Flash("Staff account deleted. Their audit history is kept.");
        return Redirect("/admin/staff");
    }
}
