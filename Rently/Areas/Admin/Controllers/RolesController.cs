using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class RoleFormModel
{
    public int RoleId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool RestrictFinancial { get; set; }
    public bool RestrictSensitive { get; set; }
    public bool IsSuperAdmin { get; set; }
    public bool IsSystem { get; set; }
    public HashSet<string> Granted { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int StaffCount { get; set; }
}

[Route("admin/roles")]
public sealed class RolesController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IPermissionService _perm;
    public RolesController(IDb db, IAuditService audit, IPermissionService perm) { _db = db; _audit = audit; _perm = perm; }

    [HttpGet("")]
    [RequirePermission("Roles.View")]
    public async Task<IActionResult> Index()
    {
        var rows = await _db.QueryAsync(@"SELECT r.RoleId, r.Name, r.Description, r.IsSystem, r.IsSuperAdmin, r.RestrictFinancial, r.RestrictSensitive,
                                          (SELECT COUNT(1) FROM dbo.StaffAccounts a WHERE a.RoleId = r.RoleId AND a.IsDeleted = 0) AS StaffCount,
                                          (SELECT COUNT(1) FROM dbo.RolePermissions p WHERE p.RoleId = r.RoleId) AS PermCount
                                          FROM dbo.Roles r WHERE r.IsDeleted = 0 ORDER BY r.IsSuperAdmin DESC, r.Name");
        return View(rows);
    }

    [HttpGet("new")]
    [RequirePermission("Roles.Create")]
    public IActionResult New() => View("Form", new RoleFormModel());

    [HttpGet("{id:int}")]
    [RequirePermission("Roles.View")]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await _db.QuerySingleAsync("SELECT *, (SELECT COUNT(1) FROM dbo.StaffAccounts a WHERE a.RoleId = r.RoleId AND a.IsDeleted = 0) AS StaffCount FROM dbo.Roles r WHERE r.RoleId = @id AND r.IsDeleted = 0", new { id });
        if (r is null) return NotFound();
        var perms = await _db.QueryAsync("SELECT p.Code FROM dbo.RolePermissions rp JOIN dbo.Permissions p ON p.PermissionId = rp.PermissionId WHERE rp.RoleId = @id", new { id });
        return View("Form", new RoleFormModel
        {
            RoleId = id, Name = r.Str("Name"), Description = r.StrOrNull("Description"), RestrictFinancial = r.Bool("RestrictFinancial"), RestrictSensitive = r.Bool("RestrictSensitive"),
            IsSuperAdmin = r.Bool("IsSuperAdmin"), IsSystem = r.Bool("IsSystem"), StaffCount = r.Int("StaffCount"),
            Granted = perms.Select(p => p.Str("Code")).ToHashSet(StringComparer.OrdinalIgnoreCase),
        });
    }

    [HttpPost("save")]
    [RequirePermission("Roles.View")]
    public async Task<IActionResult> Save(int roleId, string name, string? description, bool restrictFinancial, bool restrictSensitive, string[]? perm)
    {
        // Creating a role needs Roles.Create; changing one needs Roles.Edit.
        if (!await Can(roleId == 0 ? "Roles.Create" : "Roles.Edit")) { Response.StatusCode = 403; return View("~/Views/Error/AccessDenied.cshtml"); }
        name = Clean(name, 60); description = Clean(description, 300);
        var granted = (perm ?? Array.Empty<string>()).Where(p => Perm.All().Contains(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var model = new RoleFormModel { RoleId = roleId, Name = name, Description = description, RestrictFinancial = restrictFinancial, RestrictSensitive = restrictSensitive, Granted = granted };
        Row? existing = null;
        if (roleId > 0)
        {
            existing = await _db.QuerySingleAsync("SELECT * FROM dbo.Roles WHERE RoleId = @roleId AND IsDeleted = 0", new { roleId });
            if (existing is null) return NotFound();
            if (existing.Bool("IsSuperAdmin")) { FlashError("The Super Admin role always has full access and can't be edited."); return Redirect($"/admin/roles/{roleId}"); }
            model.IsSystem = existing.Bool("IsSystem");
        }
        else if (!await Can("Roles.Create")) return Forbid();
        if (name.Length < 3) ModelState.AddModelError("Name", "Enter a role name of at least 3 characters.");
        if (!ModelState.IsValid) return View("Form", model);
        // Staff can't grant permissions they don't hold themselves.
        if (!User.IsSuperAdmin())
        {
            foreach (var p in granted) if (!await Can(p)) { ModelState.AddModelError("perm", $"You can't grant {p} because you don't have it."); }
            if (!ModelState.IsValid) return View("Form", model);
        }
        try
        {
            var oldPerms = roleId > 0 ? (await _db.QueryAsync("SELECT p.Code FROM dbo.RolePermissions rp JOIN dbo.Permissions p ON p.PermissionId = rp.PermissionId WHERE rp.RoleId = @roleId", new { roleId })).Select(r => r.Str("Code")).ToList() : new List<string>();
            var id = await _db.InTransactionAsync(async tx =>
            {
                var rid = roleId;
                if (rid == 0)
                    rid = await _db.ScalarAsync<int>("INSERT INTO dbo.Roles (Name, Description, RestrictFinancial, RestrictSensitive) OUTPUT INSERTED.RoleId VALUES (@name, @description, @restrictFinancial, @restrictSensitive)",
                        new { name, description, restrictFinancial, restrictSensitive }, tx);
                else
                    await _db.ExecuteAsync("UPDATE dbo.Roles SET Name = @name, Description = @description, RestrictFinancial = @restrictFinancial, RestrictSensitive = @restrictSensitive WHERE RoleId = @rid",
                        new { rid, name, description, restrictFinancial, restrictSensitive }, tx);
                await _db.ExecuteAsync("DELETE FROM dbo.RolePermissions WHERE RoleId = @rid", new { rid }, tx);
                if (granted.Count > 0)
                {
                    var args = new Dictionary<string, object?> { ["rid"] = rid };
                    await _db.ExecuteAsync($"INSERT INTO dbo.RolePermissions (RoleId, PermissionId) SELECT @rid, PermissionId FROM dbo.Permissions WHERE Code IN ({Db.InList(granted, args, "p")})", args, tx);
                }
                // Restriction flags live in the sign-in claims, so staff in this role sign in again.
                if (existing is not null && (existing.Bool("RestrictFinancial") != restrictFinancial || existing.Bool("RestrictSensitive") != restrictSensitive))
                    await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET SecurityStamp = NEWID() WHERE RoleId = @rid", new { rid }, tx);
                var added = granted.Except(oldPerms, StringComparer.OrdinalIgnoreCase).ToList();
                var removed = oldPerms.Except(granted, StringComparer.OrdinalIgnoreCase).ToList();
                await _audit.LogAsync(roleId == 0 ? "Created role" : "Updated role permissions", "Roles", "R-" + rid,
                    removed.Count == 0 ? null : "Removed: " + string.Join(", ", removed), $"{name}" + (added.Count == 0 ? "" : " · Added: " + string.Join(", ", added)), tx: tx);
                return rid;
            });
            _perm.Invalidate();
            Flash("Role saved. Permission changes apply immediately.");
            return Redirect($"/admin/roles/{id}");
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex))
        {
            ModelState.AddModelError("Name", "A role with this name already exists.");
            return View("Form", model);
        }
    }

    [HttpPost("{id:int}/delete")]
    [RequirePermission("Roles.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await _db.QuerySingleAsync("SELECT Name, IsSystem, IsSuperAdmin, (SELECT COUNT(1) FROM dbo.StaffAccounts a WHERE a.RoleId = r.RoleId AND a.IsDeleted = 0) AS N FROM dbo.Roles r WHERE RoleId = @id AND IsDeleted = 0", new { id });
        if (r is null) return NotFound();
        if (r.Bool("IsSystem") || r.Bool("IsSuperAdmin")) { FlashError("Built-in roles can't be deleted."); return Redirect($"/admin/roles/{id}"); }
        if (r.Int("N") > 0) { FlashError("Move the staff in this role to another role first."); return Redirect($"/admin/roles/{id}"); }
        await _db.ExecuteAsync("DELETE FROM dbo.RolePermissions WHERE RoleId = @id; UPDATE dbo.Roles SET IsDeleted = 1 WHERE RoleId = @id", new { id });
        _perm.Invalidate();
        await _audit.LogAsync("Deleted role", "Roles", "R-" + id, r.Str("Name"), "Deleted");
        Flash("Role deleted.");
        return Redirect("/admin/roles");
    }
}
