using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Memory;
using Rently.Data;

namespace Rently.Security;

public static class Perm
{
    public static readonly string[] Actions = { "View", "Create", "Edit", "Delete", "Approve", "Export" };

    /// <summary>Module code, label, is financial, is sensitive.</summary>
    public static readonly (string Code, string Label, bool Financial, bool Sensitive)[] Modules =
    {
        ("Dashboard", "Dashboard", false, false),
        ("Users", "Users", false, true),
        ("Members", "Members and applications", false, true),
        ("Staff", "Staff accounts", false, true),
        ("Roles", "Roles and permissions", false, true),
        ("Categories", "Categories", false, false),
        ("Listings", "Listings", false, false),
        ("Inventory", "Rently inventory", false, false),
        ("Locations", "Rently locations", false, false),
        ("Bookings", "Bookings", false, false),
        ("Operations", "Pickups, returns and late returns", false, false),
        ("Extensions", "Extensions", false, false),
        ("Disputes", "Disputes and claims", true, false),
        ("Payments", "Payments", true, false),
        ("Refunds", "Refunds", true, false),
        ("Deposits", "Security deposits", true, false),
        ("Commissions", "Commission", true, false),
        ("Earnings", "Member earnings", true, false),
        ("Payouts", "Payouts", true, false),
        ("Reviews", "Reviews and reports", false, false),
        ("Messages", "Messages", false, true),
        ("Notifications", "Notifications and templates", false, false),
        ("Cms", "Website content", false, false),
        ("Reports", "Reports and analytics", false, false),
        ("Settings", "Settings", false, false),
        ("AuditLogs", "Audit logs", false, true),
        ("Backup", "Backup and maintenance", false, false),
    };

    public static IEnumerable<string> All() => Modules.SelectMany(m => Actions.Select(a => m.Code + "." + a));
}

public interface IPermissionService
{
    Task<HashSet<string>> GetForRoleAsync(int roleId);
    Task<bool> HasAsync(System.Security.Claims.ClaimsPrincipal user, string permission);
    void Invalidate();
}

public sealed class PermissionService : IPermissionService
{
    private readonly IDb _db;
    private readonly IMemoryCache _cache;
    private static CancellationTokenSource _cts = new();
    public PermissionService(IDb db, IMemoryCache cache) { _db = db; _cache = cache; }

    public async Task<HashSet<string>> GetForRoleAsync(int roleId)
    {
        var key = "perm:" + roleId;
        if (_cache.TryGetValue(key, out HashSet<string>? set) && set is not null) return set;
        var rows = await _db.QueryAsync(@"SELECT p.Code FROM dbo.RolePermissions rp JOIN dbo.Permissions p ON p.PermissionId = rp.PermissionId
                                         JOIN dbo.Roles r ON r.RoleId = rp.RoleId WHERE rp.RoleId = @roleId AND r.IsDeleted = 0", new { roleId });
        set = rows.Select(r => r.Str("Code")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _cache.Set(key, set, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) }.AddExpirationToken(new Microsoft.Extensions.Primitives.CancellationChangeToken(_cts.Token)));
        return set;
    }

    public async Task<bool> HasAsync(System.Security.Claims.ClaimsPrincipal user, string permission)
    {
        if (!user.IsStaff()) return false;
        if (user.IsSuperAdmin()) return true;
        var module = permission.Split('.')[0];
        var def = Perm.Modules.FirstOrDefault(m => m.Code == module);
        if (def.Financial && user.RestrictFinancial()) return false;
        if (def.Sensitive && user.RestrictSensitive()) return false;
        return (await GetForRoleAsync(user.RoleId())).Contains(permission);
    }

    public void Invalidate()
    {
        var old = Interlocked.Exchange(ref _cts, new CancellationTokenSource());
        old.Cancel();
        old.Dispose();
    }
}

/// <summary>Server-side permission check for admin actions. Hiding a menu item is never the only protection.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    public string Permission { get; }
    public RequirePermissionAttribute(string permission) { Permission = permission; }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (!user.IsStaff()) { context.Result = new ChallengeResult(AuthConstants.AdminScheme); return; }
        var svc = context.HttpContext.RequestServices.GetRequiredService<IPermissionService>();
        if (!await svc.HasAsync(user, Permission))
        {
            var db = context.HttpContext.RequestServices.GetRequiredService<IDb>();
            try
            {
                await db.ExecuteAsync("INSERT INTO dbo.SecurityEvents (EventType, Subject, Ip, Path, Details) VALUES (N'AccessDenied', @s, @ip, @path, @d)",
                    new { s = user.Email(), ip = context.HttpContext.Connection.RemoteIpAddress?.ToString(), path = context.HttpContext.Request.Path.Value, d = "Missing " + Permission });
            }
            catch (DatabaseUnavailableException) { }
            context.Result = new ViewResult { ViewName = "~/Views/Error/AccessDenied.cshtml", StatusCode = 403 };
        }
    }
}
