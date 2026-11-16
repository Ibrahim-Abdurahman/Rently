using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Rently.Data;
using Rently.Services;

namespace Rently.Security;

public static class AuthConstants
{
    public const string SmartScheme = "Rently.Smart";
    public const string UserScheme = "Rently.User";
    public const string AdminScheme = "Rently.Admin";
    public const string CustomerPolicy = "Customer";
    public const string MemberPolicy = "Member";
    public const string StaffPolicy = "Staff";
    public const string ClaimKind = "rently:kind";      // user | staff
    public const string ClaimSession = "rently:sid";
    public const string ClaimStamp = "rently:stamp";
    public const string ClaimRoleId = "rently:roleid";
    public const string ClaimSuper = "rently:super";
    public const string ClaimRestrictFinancial = "rently:rf";
    public const string ClaimRestrictSensitive = "rently:rs";
}

public static class PrincipalExtensions
{
    public static bool IsUser(this ClaimsPrincipal p) => p.Identity?.IsAuthenticated == true && p.FindFirstValue(AuthConstants.ClaimKind) == "user";
    public static bool IsStaff(this ClaimsPrincipal p) => p.Identity?.IsAuthenticated == true && p.FindFirstValue(AuthConstants.ClaimKind) == "staff";
    public static int UserId(this ClaimsPrincipal p) => p.IsUser() && int.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    public static int StaffId(this ClaimsPrincipal p) => p.IsStaff() && int.TryParse(p.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    public static bool IsMember(this ClaimsPrincipal p) => p.IsUser() && p.IsInRole("Member");
    public static bool IsSuperAdmin(this ClaimsPrincipal p) => p.IsStaff() && p.FindFirstValue(AuthConstants.ClaimSuper) == "1";
    public static int RoleId(this ClaimsPrincipal p) => int.TryParse(p.FindFirstValue(AuthConstants.ClaimRoleId), out var id) ? id : 0;
    public static string DisplayName(this ClaimsPrincipal p) => p.FindFirstValue(ClaimTypes.Name) ?? "";
    public static string Email(this ClaimsPrincipal p) => p.FindFirstValue(ClaimTypes.Email) ?? "";
    public static Guid SessionId(this ClaimsPrincipal p) => Guid.TryParse(p.FindFirstValue(AuthConstants.ClaimSession), out var g) ? g : Guid.Empty;
    public static bool RestrictFinancial(this ClaimsPrincipal p) => p.FindFirstValue(AuthConstants.ClaimRestrictFinancial) == "1";
    public static bool RestrictSensitive(this ClaimsPrincipal p) => p.FindFirstValue(AuthConstants.ClaimRestrictSensitive) == "1";
}

/// <summary>
/// Runs on every authenticated request. The cookie is only a pointer to a server-side session row:
/// logout, password change, suspension or idle timeout revoke the row and the cookie stops working immediately.
/// </summary>
public static class SessionValidator
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext ctx)
    {
        var p = ctx.Principal;
        if (p is null) { ctx.RejectPrincipal(); return; }
        var sid = p.SessionId();
        if (sid == Guid.Empty) { ctx.RejectPrincipal(); return; }
        var sp = ctx.HttpContext.RequestServices;
        var db = sp.GetRequiredService<IDb>();
        var settings = sp.GetRequiredService<ISettingsService>();
        var isStaff = p.FindFirstValue(AuthConstants.ClaimKind) == "staff";
        Row? row;
        try
        {
            row = await db.QuerySingleAsync(isStaff
                ? @"SELECT s.SessionId, s.LastSeenUtc, s.ExpiresUtc, s.RevokedUtc, a.SecurityStamp, a.Status, a.IsDeleted, a.RoleId
                    FROM dbo.UserSessions s JOIN dbo.StaffAccounts a ON a.StaffId = s.StaffId WHERE s.SessionId = @sid"
                : @"SELECT s.SessionId, s.LastSeenUtc, s.ExpiresUtc, s.RevokedUtc, u.SecurityStamp, u.Status, u.IsDeleted, u.IsMember
                    FROM dbo.UserSessions s JOIN dbo.Users u ON u.UserId = s.UserId WHERE s.SessionId = @sid", new { sid });
        }
        catch (DatabaseUnavailableException) { ctx.RejectPrincipal(); return; }

        var now = DateTime.UtcNow;
        var idleMinutes = isStaff ? settings.GetInt(SettingKeys.AdminSessionTimeout, 30) : settings.GetInt(SettingKeys.CustomerSessionTimeout, 120);
        string? revoke = null;
        if (row is null || row.Has("RevokedUtc")) revoke = "revoked";
        else if (row.Bool("IsDeleted")) revoke = "deleted";
        else if (row.Date("ExpiresUtc") <= now) revoke = "expired";
        else if (row.Date("LastSeenUtc").AddMinutes(idleMinutes) <= now) revoke = "idle";
        else if (!string.Equals(row.Guid("SecurityStamp").ToString(), p.FindFirstValue(AuthConstants.ClaimStamp), StringComparison.OrdinalIgnoreCase)) revoke = "stamp";
        else if (isStaff ? row.Str("Status") != "Active" : row.Str("Status") is "Suspended" or "Blocked" or "Closed" or "Deactivated") revoke = "status";
        else if (isStaff && row.Int("RoleId") != p.RoleId()) revoke = "role";
        else if (!isStaff && row.Bool("IsMember") != p.IsMember()) { ctx.ShouldRenew = false; await RefreshUserPrincipalAsync(ctx, row.Bool("IsMember")); }

        if (revoke is not null)
        {
            if (row is not null && !row.Has("RevokedUtc"))
                await db.ExecuteAsync("UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = @r WHERE SessionId = @sid AND RevokedUtc IS NULL", new { sid, r = revoke });
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(isStaff ? AuthConstants.AdminScheme : AuthConstants.UserScheme);
            ctx.HttpContext.Items["SessionEnded"] = revoke;
            return;
        }
        // Throttle LastSeen writes to once a minute.
        if (row!.Date("LastSeenUtc") < now.AddMinutes(-1))
            await db.ExecuteAsync("UPDATE dbo.UserSessions SET LastSeenUtc = SYSUTCDATETIME() WHERE SessionId = @sid", new { sid });
    }

    private static Task RefreshUserPrincipalAsync(CookieValidatePrincipalContext ctx, bool isMember)
    {
        var id = (ClaimsIdentity)ctx.Principal!.Identity!;
        var claims = id.Claims.Where(c => !(c.Type == ClaimTypes.Role && c.Value == "Member")).ToList();
        if (isMember) claims.Add(new Claim(ClaimTypes.Role, "Member"));
        ctx.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, id.AuthenticationType)));
        ctx.ShouldRenew = true;
        return Task.CompletedTask;
    }
}

public static class Passwords
{
    private const int WorkFactor = 12;
    public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);
    public static bool Verify(string password, string hash)
    {
        try { return BCrypt.Net.BCrypt.Verify(password, hash); }
        catch (Exception) { return false; }
    }

    /// <summary>A hash of a random value, used to keep login timing equal when the account does not exist.</summary>
    public static readonly string DummyHash = Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)));

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password123", "12345678", "123456789", "1234567890", "qwerty123", "qwertyuiop", "11111111", "iloveyou",
        "admin123", "administrator", "welcome1", "welcome123", "letmein1", "abc12345", "passw0rd", "p@ssw0rd", "rently123", "rently2026",
        "dubai123", "uae12345", "changeme", "football1", "sunshine1", "princess1", "trustno1", "Admin@123", "Admin@2026!", "Demo@2026"
    };

    /// <summary>Validates a password against the configured policy. Returns an error message or null.</summary>
    public static string? Validate(string? pw, int minLength, bool upperLower, bool number, bool symbol, bool blockCommon, string? email = null)
    {
        if (string.IsNullOrEmpty(pw)) return "Enter a password.";
        if (pw.Length < minLength) return $"Use at least {minLength} characters.";
        if (pw.Length > 128) return "Use 128 characters or fewer.";
        if (upperLower && (!pw.Any(char.IsUpper) || !pw.Any(char.IsLower))) return "Include upper and lower case letters.";
        if (number && !pw.Any(char.IsDigit)) return "Include at least one number.";
        if (symbol && pw.All(char.IsLetterOrDigit)) return "Include at least one symbol.";
        if (blockCommon && Common.Contains(pw)) return "This password is too common. Choose another.";
        if (!string.IsNullOrEmpty(email) && pw.Contains(email.Split('@')[0], StringComparison.OrdinalIgnoreCase) && email.Split('@')[0].Length >= 4)
            return "Don't include your email name in the password.";
        return null;
    }
}

public static class Tokens
{
    /// <summary>URL-safe random token (256 bits).</summary>
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static string NewOtp() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    public static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    public static bool FixedEquals(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
