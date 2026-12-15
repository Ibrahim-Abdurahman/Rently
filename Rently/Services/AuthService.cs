using System.Security.Claims;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;

namespace Rently.Services;

public sealed record LoginResult(bool Ok, string? Error, ClaimsPrincipal? Principal, bool MustChangePassword = false);

public sealed class RegisterInput
{
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Country { get; set; } = "United Arab Emirates";
    public string? Emirate { get; set; }
    public string Password { get; set; } = "";
    public string ConfirmPassword { get; set; } = "";
    public bool AcceptTerms { get; set; }
    public bool Confirm18 { get; set; }
}

public interface IAuthService
{
    string? PasswordError(string? password, string? email);
    Task<(int UserId, Dictionary<string, string> Errors)> RegisterAsync(RegisterInput input);
    Task<LoginResult> LoginUserAsync(string email, string password, bool remember);
    Task<LoginResult> LoginStaffAsync(string email, string password);
    Task<ClaimsPrincipal?> RebuildUserPrincipalAsync(int userId, Guid sessionId);
    Task LogoutAsync(ClaimsPrincipal principal);
    Task RevokeSessionsAsync(int? userId, int? staffId, Guid? except, string reason);
    Task RequestPasswordResetAsync(string email, bool staff);
    Task<string?> ResetPasswordAsync(string token, string password);
    Task<bool> VerifyEmailAsync(string token);
    Task SendEmailVerificationAsync(int userId);
    Task<string?> SendMobileOtpAsync(int userId);
    Task<string?> VerifyMobileOtpAsync(int userId, string code);
    Task<string?> ChangeUserPasswordAsync(int userId, string current, string next, Guid keepSession);
    Task<string?> ChangeStaffPasswordAsync(int staffId, string current, string next, Guid keepSession);
    Task<(int StaffId, Dictionary<string, string> Errors)> CreateFirstAdminAsync(string fullName, string email, string password, string confirm);
}

public sealed class AuthService : IAuthService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly IHttpContextAccessor _http;
    private readonly IConfiguration _cfg;

    public AuthService(IDb db, ISettingsService s, IAuditService audit, INotificationService notify, IHttpContextAccessor http, IConfiguration cfg)
    { _db = db; _s = s; _audit = audit; _notify = notify; _http = http; _cfg = cfg; }

    private string? Ip => _http.HttpContext?.Connection.RemoteIpAddress?.ToString();
    private string? Ua => _http.HttpContext?.Request.Headers.UserAgent.ToString() is { } ua ? (ua.Length > 300 ? ua[..300] : ua) : null;
    private string BaseUrl => (_cfg["Rently:PublicBaseUrl"] ?? "").TrimEnd('/');

    public string? PasswordError(string? password, string? email) =>
        Passwords.Validate(password, _s.GetInt(SettingKeys.PwMinLength, 10), _s.GetBool(SettingKeys.PwUpperLower, true), _s.GetBool(SettingKeys.PwNumber, true),
            _s.GetBool(SettingKeys.PwSymbol), _s.GetBool(SettingKeys.PwBlockCommon, true), email);

    public async Task<(int UserId, Dictionary<string, string> Errors)> RegisterAsync(RegisterInput m)
    {
        var e = new Dictionary<string, string>();
        if (!_s.GetBool(SettingKeys.RegEnabled, true)) { e[""] = "Registration is closed at the moment."; return (0, e); }
        m.FullName = Validation.Clean(m.FullName, 120);
        m.Email = Validation.Clean(m.Email, 256);
        if (m.FullName.Length < 3 || !m.FullName.Contains(' ')) e[nameof(m.FullName)] = "Enter your first and last name.";
        if (!Validation.IsEmail(m.Email)) e[nameof(m.Email)] = "Enter a valid email address.";
        var profile = CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry));
        if (!Validation.IsPhone(m.Mobile)) e[nameof(m.Mobile)] = $"Enter a valid mobile number in international format, starting with {profile.DialCode}.";
        if (string.IsNullOrWhiteSpace(m.Country) || m.Country.Length > 60) e[nameof(m.Country)] = "Choose your country.";
        // Validate against the same configurable list the registration dropdown shows (not the built-in default list).
        if (m.Emirate is { Length: > 0 } && !_s.GetList(SettingKeys.Emirates).Contains(m.Emirate)) e[nameof(m.Emirate)] = $"Choose a valid {profile.Region.ToLowerInvariant()}.";
        if (PasswordError(m.Password, m.Email) is { } pe) e[nameof(m.Password)] = pe;
        if (m.Password != m.ConfirmPassword) e[nameof(m.ConfirmPassword)] = "Passwords don't match.";
        if (!m.AcceptTerms) e[nameof(m.AcceptTerms)] = "Accept the terms and privacy policy to continue.";
        if (!m.Confirm18) e[nameof(m.Confirm18)] = "You must be 18 or older to rent.";
        if (e.Count > 0) return (0, e);

        var norm = Validation.NormalizeEmail(m.Email);
        try
        {
            var id = await _db.InTransactionAsync(async tx =>
            {
                var uid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Users (Email, EmailNormalized, PasswordHash, FullName, Mobile, Country, Emirate, Status, PasswordChangedUtc, CreatedBy, PreferredLanguage)
                                                      OUTPUT INSERTED.UserId VALUES (@Email, @norm, @hash, @FullName, @mobile, @Country, @Emirate, N'Active', SYSUTCDATETIME(), N'Self registration', @lang)",
                    new { m.Email, norm, hash = Passwords.Hash(m.Password), m.FullName, mobile = Validation.NormalizePhone(m.Mobile, profile.DialCode), m.Country, Emirate = string.IsNullOrEmpty(m.Emirate) ? null : m.Emirate, lang = Loc.IsArabic ? "ar" : "en" }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.UserRoles (UserId, Role) VALUES (@uid, N'Customer')", new { uid }, tx);
                await _db.ExecuteAsync(@"INSERT INTO dbo.AuditLogs (ActorType, ActorId, ActorName, Action, Module, RecordRef, Ip) VALUES (N'User', @uid, @name, N'Registered account', N'Users', @rec, @ip)",
                    new { uid, name = m.FullName, rec = "U-" + uid, ip = Ip }, tx);
                return uid;
            });
            await SendEmailVerificationAsync(id);
            return (id, e);
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex))
        {
            // Same message whether or not the address exists elsewhere in the flow; the login page offers password reset.
            e[nameof(m.Email)] = "An account with this email already exists. Log in or reset your password.";
            return (0, e);
        }
    }

    public async Task SendEmailVerificationAsync(int userId)
    {
        var u = await _db.QuerySingleAsync("SELECT Email, FullName, EmailVerified FROM dbo.Users WHERE UserId = @userId", new { userId });
        if (u is null || u.Bool("EmailVerified")) return;
        var token = Tokens.NewToken();
        await _db.ExecuteAsync(@"UPDATE dbo.UserTokens SET UsedUtc = SYSUTCDATETIME() WHERE UserId = @userId AND Purpose = N'EmailVerify' AND UsedUtc IS NULL;
                                 INSERT INTO dbo.UserTokens (UserId, Purpose, TokenHash, ExpiresUtc) VALUES (@userId, N'EmailVerify', @hash, DATEADD(HOUR, 48, SYSUTCDATETIME()))",
            new { userId, hash = Tokens.Sha256(token) });
        await _notify.QueueEmailAsync(u.Str("Email"), "account.verify_email", "Customer",
            new Dictionary<string, string?> { ["name"] = u.Str("FullName").Split(' ')[0], ["link"] = $"{BaseUrl}/account/verify-email?token={Uri.EscapeDataString(token)}" });
    }

    public async Task<bool> VerifyEmailAsync(string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100) return false;
        var row = await _db.QuerySingleAsync(@"SELECT Id, UserId FROM dbo.UserTokens WHERE TokenHash = @h AND Purpose = N'EmailVerify' AND UsedUtc IS NULL AND ExpiresUtc > SYSUTCDATETIME()",
            new { h = Tokens.Sha256(token) });
        if (row is null) return false;
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.UserTokens SET UsedUtc = SYSUTCDATETIME() WHERE Id = @id", new { id = row.Long("Id") }, tx);
            await _db.ExecuteAsync("UPDATE dbo.Users SET EmailVerified = 1, UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @uid", new { uid = row.Int("UserId") }, tx);
        });
        await _audit.LogSystemAsync("Email verified", "Users", "U-" + row.Int("UserId"));
        return true;
    }

    public async Task<string?> SendMobileOtpAsync(int userId)
    {
        if (!_s.GetBool(SettingKeys.SmsEnabled)) return "SMS is not available at the moment. Contact support to verify your mobile number.";
        var recent = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.UserTokens WHERE UserId = @userId AND Purpose = N'MobileOtp' AND CreatedUtc > DATEADD(MINUTE, -10, SYSUTCDATETIME())", new { userId });
        if (recent >= 3) return "Too many codes requested. Try again in 10 minutes.";
        var u = await _db.QuerySingleAsync("SELECT Mobile FROM dbo.Users WHERE UserId = @userId", new { userId });
        if (u is null) return "Account not found.";
        var code = Tokens.NewOtp();
        await _db.ExecuteAsync(@"UPDATE dbo.UserTokens SET UsedUtc = SYSUTCDATETIME() WHERE UserId = @userId AND Purpose = N'MobileOtp' AND UsedUtc IS NULL;
                                 INSERT INTO dbo.UserTokens (UserId, Purpose, TokenHash, ExpiresUtc) VALUES (@userId, N'MobileOtp', @h, DATEADD(MINUTE, 10, SYSUTCDATETIME()))",
            new { userId, h = Tokens.Sha256(userId + ":" + code) });
        await _notify.QueueSmsAsync(u.Str("Mobile"), "account.mobile_otp", "Customer", new Dictionary<string, string?> { ["code"] = code });
        return null;
    }

    public async Task<string?> VerifyMobileOtpAsync(int userId, string code)
    {
        var row = await _db.QuerySingleAsync(@"SELECT TOP 1 Id, TokenHash, Attempts FROM dbo.UserTokens WHERE UserId = @userId AND Purpose = N'MobileOtp' AND UsedUtc IS NULL AND ExpiresUtc > SYSUTCDATETIME() ORDER BY Id DESC", new { userId });
        if (row is null) return "The code has expired. Request a new one.";
        if (row.Int("Attempts") >= 5) return "Too many wrong attempts. Request a new code.";
        if (!Tokens.FixedEquals(row.Str("TokenHash"), Tokens.Sha256(userId + ":" + (code ?? "").Trim())))
        {
            await _db.ExecuteAsync("UPDATE dbo.UserTokens SET Attempts = Attempts + 1 WHERE Id = @id", new { id = row.Long("Id") });
            return "That code isn't right.";
        }
        await _db.ExecuteAsync("UPDATE dbo.UserTokens SET UsedUtc = SYSUTCDATETIME() WHERE Id = @id; UPDATE dbo.Users SET MobileVerified = 1 WHERE UserId = @userId", new { id = row.Long("Id"), userId });
        await _audit.LogAsync("Mobile verified", "Users", "U-" + userId);
        return null;
    }

    private async Task<bool> IsLockedOrCountAsync(string norm, bool staff)
    {
        var table = staff ? "dbo.StaffAccounts" : "dbo.Users";
        var locked = await _db.ScalarAsync<int>($"SELECT COUNT(1) FROM {table} WHERE EmailNormalized = @norm AND LockoutEndUtc > SYSUTCDATETIME()", new { norm });
        return locked > 0;
    }

    private async Task RecordAttemptAsync(string email, bool staff, bool ok, string reason)
    {
        await _db.ExecuteAsync("INSERT INTO dbo.LoginAttempts (Email, IsStaff, Ip, Succeeded, Reason) VALUES (@email, @staff, @ip, @ok, @reason)",
            new { email = email.Length > 256 ? email[..256] : email, staff, ip = Ip, ok, reason });
    }

    private async Task FailAsync(string norm, bool staff)
    {
        var table = staff ? "dbo.StaffAccounts" : "dbo.Users";
        var max = _s.GetInt(SettingKeys.LoginMaxAttempts, 5);
        var minutes = _s.GetInt(SettingKeys.LoginLockoutMinutes, 15);
        await _db.ExecuteAsync($@"UPDATE {table} SET FailedLoginCount = FailedLoginCount + 1,
                                  LockoutEndUtc = CASE WHEN FailedLoginCount + 1 >= @max THEN DATEADD(MINUTE, @minutes, SYSUTCDATETIME()) ELSE LockoutEndUtc END
                                  WHERE EmailNormalized = @norm", new { norm, max, minutes });
    }

    private async Task<Guid> CreateSessionAsync(int? userId, int? staffId, int absoluteHours)
    {
        var sid = Guid.NewGuid();
        await _db.ExecuteAsync(@"INSERT INTO dbo.UserSessions (SessionId, UserId, StaffId, ExpiresUtc, Ip, UserAgent) VALUES (@sid, @userId, @staffId, DATEADD(HOUR, @h, SYSUTCDATETIME()), @ip, @ua)",
            new { sid, userId, staffId, h = absoluteHours, ip = Ip, ua = Ua });
        return sid;
    }

    public async Task<LoginResult> LoginUserAsync(string email, string password, bool remember)
    {
        const string generic = "Email or password is incorrect.";
        var norm = Validation.NormalizeEmail(email ?? "");
        if (!Validation.IsEmail(norm) || string.IsNullOrEmpty(password)) return new(false, generic, null);
        if (await IsLockedOrCountAsync(norm, false))
        {
            await RecordAttemptAsync(norm, false, false, "Locked");
            return new(false, "Too many failed attempts. Try again later or reset your password.", null);
        }
        var u = await _db.QuerySingleAsync("SELECT UserId, PasswordHash, FullName, Email, Status, IsMember, SecurityStamp, IsDeleted FROM dbo.Users WHERE EmailNormalized = @norm", new { norm });
        var ok = Passwords.Verify(password, u?.Str("PasswordHash") ?? Passwords.DummyHash);
        if (u is null || !ok || u.Bool("IsDeleted"))
        {
            if (u is not null) await FailAsync(norm, false);
            await RecordAttemptAsync(norm, false, false, u is null ? "Unknown" : "Password");
            await _audit.SecurityEventAsync("LoginFailed", norm);
            return new(false, generic, null);
        }
        var status = u.Str("Status");
        if (status is "Suspended" or "Blocked" or "Closed" or "Deactivated")
        {
            await RecordAttemptAsync(norm, false, false, status);
            return new(false, status == "Closed" ? "This account has been closed." : "This account is " + status.ToLowerInvariant() + ". Contact support for help.", null);
        }
        await _db.ExecuteAsync("UPDATE dbo.Users SET FailedLoginCount = 0, LockoutEndUtc = NULL, LastLoginUtc = SYSUTCDATETIME() WHERE UserId = @id", new { id = u.Int("UserId") });
        await RecordAttemptAsync(norm, false, true, "OK");
        var hours = _s.GetInt(SettingKeys.CustomerAbsoluteHours, 168);
        var sid = await CreateSessionAsync(u.Int("UserId"), null, hours);
        await _audit.LogSystemAsync("Logged in", "Users", "U-" + u.Int("UserId"), null, "Session " + sid.ToString()[..8]);
        return new(true, null, BuildUser(u, sid));
    }

    private static ClaimsPrincipal BuildUser(Row u, Guid sid)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Int("UserId").ToString()),
            new(ClaimTypes.Name, u.Str("FullName")),
            new(ClaimTypes.Email, u.Str("Email")),
            new(AuthConstants.ClaimKind, "user"),
            new(AuthConstants.ClaimSession, sid.ToString()),
            new(AuthConstants.ClaimStamp, u.Guid("SecurityStamp").ToString()),
            new(ClaimTypes.Role, "Customer"),
        };
        if (u.Bool("IsMember")) claims.Add(new Claim(ClaimTypes.Role, "Member"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthConstants.UserScheme));
    }

    public async Task<ClaimsPrincipal?> RebuildUserPrincipalAsync(int userId, Guid sessionId)
    {
        var u = await _db.QuerySingleAsync("SELECT UserId, FullName, Email, IsMember, SecurityStamp FROM dbo.Users WHERE UserId = @userId", new { userId });
        return u is null ? null : BuildUser(u, sessionId);
    }

    public async Task<LoginResult> LoginStaffAsync(string email, string password)
    {
        const string generic = "Email or password is incorrect.";
        var norm = Validation.NormalizeEmail(email ?? "");
        if (!Validation.IsEmail(norm) || string.IsNullOrEmpty(password)) return new(false, generic, null);
        var allow = _s.Get(SettingKeys.StaffIpAllowList).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (allow.Length > 0 && !allow.Contains(Ip ?? ""))
        {
            await RecordAttemptAsync(norm, true, false, "IP not allowed");
            await _audit.SecurityEventAsync("AdminLoginBlockedIp", norm, Ip);
            return new(false, "Admin access is not allowed from this network.", null);
        }
        if (await IsLockedOrCountAsync(norm, true))
        {
            await RecordAttemptAsync(norm, true, false, "Locked");
            return new(false, "Too many failed attempts. Try again later.", null);
        }
        var a = await _db.QuerySingleAsync(@"SELECT a.StaffId, a.PasswordHash, a.FullName, a.Email, a.Status, a.SecurityStamp, a.IsDeleted, a.RoleId, a.MustChangePassword,
                                             a.PasswordChangedUtc, a.RestrictFinancial AS SRF, a.RestrictSensitive AS SRS, r.IsSuperAdmin, r.RestrictFinancial AS RRF, r.RestrictSensitive AS RRS, r.Name AS RoleName
                                             FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE a.EmailNormalized = @norm", new { norm });
        var ok = Passwords.Verify(password, a?.Str("PasswordHash") ?? Passwords.DummyHash);
        if (a is null || !ok || a.Bool("IsDeleted"))
        {
            if (a is not null) await FailAsync(norm, true);
            await RecordAttemptAsync(norm, true, false, a is null ? "Unknown" : "Password");
            await _audit.SecurityEventAsync("AdminLoginFailed", norm);
            return new(false, generic, null);
        }
        if (a.Str("Status") != "Active")
        {
            await RecordAttemptAsync(norm, true, false, "Disabled");
            return new(false, "This staff account is disabled.", null);
        }
        await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET FailedLoginCount = 0, LockoutEndUtc = NULL, LastLoginUtc = SYSUTCDATETIME() WHERE StaffId = @id", new { id = a.Int("StaffId") });
        await RecordAttemptAsync(norm, true, true, "OK");
        var sid = await CreateSessionAsync(null, a.Int("StaffId"), _s.GetInt(SettingKeys.AdminAbsoluteHours, 12));
        var expiryDays = _s.GetInt(SettingKeys.StaffPasswordExpiryDays, 90);
        var mustChange = a.Bool("MustChangePassword") || (expiryDays > 0 && a.DateOrNull("PasswordChangedUtc") is { } changed && changed.AddDays(expiryDays) < DateTime.UtcNow);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, a.Int("StaffId").ToString()),
            new(ClaimTypes.Name, a.Str("FullName")),
            new(ClaimTypes.Email, a.Str("Email")),
            new(ClaimTypes.Role, a.Str("RoleName")),
            new(AuthConstants.ClaimKind, "staff"),
            new(AuthConstants.ClaimSession, sid.ToString()),
            new(AuthConstants.ClaimStamp, a.Guid("SecurityStamp").ToString()),
            new(AuthConstants.ClaimRoleId, a.Int("RoleId").ToString()),
            new(AuthConstants.ClaimSuper, a.Bool("IsSuperAdmin") ? "1" : "0"),
            new(AuthConstants.ClaimRestrictFinancial, a.Bool("SRF") || a.Bool("RRF") ? "1" : "0"),
            new(AuthConstants.ClaimRestrictSensitive, a.Bool("SRS") || a.Bool("RRS") ? "1" : "0"),
            new("rently:mustchange", mustChange ? "1" : "0"),
        };
        await _db.ExecuteAsync(@"INSERT INTO dbo.AuditLogs (ActorType, ActorId, ActorName, Action, Module, RecordRef, Ip, UserAgent) VALUES (N'Admin', @id, @name, N'Admin login', N'Security', @rec, @ip, @ua)",
            new { id = a.Int("StaffId"), name = a.Str("FullName"), rec = "S-" + a.Int("StaffId"), ip = Ip, ua = Ua });
        return new(true, null, new ClaimsPrincipal(new ClaimsIdentity(claims, AuthConstants.AdminScheme)), mustChange);
    }

    public async Task LogoutAsync(ClaimsPrincipal principal)
    {
        var sid = principal.SessionId();
        if (sid == Guid.Empty) return;
        await _db.ExecuteAsync("UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = N'logout' WHERE SessionId = @sid AND RevokedUtc IS NULL", new { sid });
        await _audit.LogAsync("Logged out", principal.IsStaff() ? "Security" : "Users");
    }

    public Task RevokeSessionsAsync(int? userId, int? staffId, Guid? except, string reason) =>
        _db.ExecuteAsync(@"UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = @reason
                           WHERE RevokedUtc IS NULL AND ((@userId IS NOT NULL AND UserId = @userId) OR (@staffId IS NOT NULL AND StaffId = @staffId)) AND (@except IS NULL OR SessionId <> @except)",
            new { userId, staffId, except, reason });

    public async Task RequestPasswordResetAsync(string email, bool staff)
    {
        var norm = Validation.NormalizeEmail(email ?? "");
        if (!Validation.IsEmail(norm)) return;
        var recent = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.UserTokens t LEFT JOIN dbo.Users u ON u.UserId = t.UserId LEFT JOIN dbo.StaffAccounts a ON a.StaffId = t.StaffId
                                                  WHERE (u.EmailNormalized = @norm OR a.EmailNormalized = @norm) AND t.Purpose IN (N'PasswordReset', N'StaffPasswordReset') AND t.CreatedUtc > DATEADD(HOUR, -1, SYSUTCDATETIME())", new { norm });
        if (recent >= 3) return; // silently rate limited; response is identical
        var row = staff
            ? await _db.QuerySingleAsync("SELECT StaffId AS Id, FullName, Email FROM dbo.StaffAccounts WHERE EmailNormalized = @norm AND IsDeleted = 0 AND Status = N'Active'", new { norm })
            : await _db.QuerySingleAsync("SELECT UserId AS Id, FullName, Email FROM dbo.Users WHERE EmailNormalized = @norm AND IsDeleted = 0 AND Status NOT IN (N'Blocked', N'Closed')", new { norm });
        if (row is null) { await _audit.SecurityEventAsync("PasswordResetUnknownEmail", norm); return; }
        var token = Tokens.NewToken();
        await _db.ExecuteAsync(staff
            ? "INSERT INTO dbo.UserTokens (StaffId, Purpose, TokenHash, ExpiresUtc) VALUES (@id, N'StaffPasswordReset', @h, DATEADD(MINUTE, 30, SYSUTCDATETIME()))"
            : "INSERT INTO dbo.UserTokens (UserId, Purpose, TokenHash, ExpiresUtc) VALUES (@id, N'PasswordReset', @h, DATEADD(MINUTE, 60, SYSUTCDATETIME()))",
            new { id = row.Int("Id"), h = Tokens.Sha256(token) });
        var path = staff ? "/admin/reset-password" : "/account/reset-password";
        await _notify.QueueEmailAsync(row.Str("Email"), "account.password_reset", staff ? "Admin" : "Customer",
            new Dictionary<string, string?> { ["name"] = row.Str("FullName").Split(' ')[0], ["link"] = $"{BaseUrl}{path}?token={Uri.EscapeDataString(token)}" });
    }

    public async Task<string?> ResetPasswordAsync(string token, string password)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 100) return "This reset link is invalid or has expired.";
        var t = await _db.QuerySingleAsync(@"SELECT t.Id, t.UserId, t.StaffId, COALESCE(u.Email, a.Email) AS Email FROM dbo.UserTokens t
                                             LEFT JOIN dbo.Users u ON u.UserId = t.UserId LEFT JOIN dbo.StaffAccounts a ON a.StaffId = t.StaffId
                                             WHERE t.TokenHash = @h AND t.Purpose IN (N'PasswordReset', N'StaffPasswordReset') AND t.UsedUtc IS NULL AND t.ExpiresUtc > SYSUTCDATETIME()",
            new { h = Tokens.Sha256(token) });
        if (t is null) return "This reset link is invalid or has expired.";
        if (PasswordError(password, t.Str("Email")) is { } pe) return pe;
        var hash = Passwords.Hash(password);
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.UserTokens SET UsedUtc = SYSUTCDATETIME() WHERE Id = @id", new { id = t.Long("Id") }, tx);
            if (t.IntOrNull("UserId") is { } uid)
                await _db.ExecuteAsync("UPDATE dbo.Users SET PasswordHash = @hash, PasswordChangedUtc = SYSUTCDATETIME(), SecurityStamp = NEWID(), FailedLoginCount = 0, LockoutEndUtc = NULL WHERE UserId = @uid", new { hash, uid }, tx);
            else
                await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET PasswordHash = @hash, PasswordChangedUtc = SYSUTCDATETIME(), MustChangePassword = 0, SecurityStamp = NEWID(), FailedLoginCount = 0, LockoutEndUtc = NULL WHERE StaffId = @sid", new { hash, sid = t.Int("StaffId") }, tx);
        });
        await RevokeSessionsAsync(t.IntOrNull("UserId"), t.IntOrNull("StaffId"), null, "password reset");
        await _audit.LogSystemAsync("Password reset completed", t.Has("UserId") ? "Users" : "Staff", t.Has("UserId") ? "U-" + t.Int("UserId") : "S-" + t.Int("StaffId"));
        return null;
    }

    public async Task<string?> ChangeUserPasswordAsync(int userId, string current, string next, Guid keepSession)
    {
        var u = await _db.QuerySingleAsync("SELECT PasswordHash, Email FROM dbo.Users WHERE UserId = @userId", new { userId });
        if (u is null || !Passwords.Verify(current ?? "", u.Str("PasswordHash"))) return "Your current password is incorrect.";
        if (PasswordError(next, u.Str("Email")) is { } pe) return pe;
        if (Passwords.Verify(next, u.Str("PasswordHash"))) return "Choose a password you haven't used here before.";
        await _db.ExecuteAsync("UPDATE dbo.Users SET PasswordHash = @h, PasswordChangedUtc = SYSUTCDATETIME() WHERE UserId = @userId", new { h = Passwords.Hash(next), userId });
        await RevokeSessionsAsync(userId, null, keepSession, "password changed");
        await _audit.LogAsync("Changed password", "Users", "U-" + userId);
        return null;
    }

    public async Task<string?> ChangeStaffPasswordAsync(int staffId, string current, string next, Guid keepSession)
    {
        var a = await _db.QuerySingleAsync("SELECT PasswordHash, Email FROM dbo.StaffAccounts WHERE StaffId = @staffId", new { staffId });
        if (a is null || !Passwords.Verify(current ?? "", a.Str("PasswordHash"))) return "Your current password is incorrect.";
        if (PasswordError(next, a.Str("Email")) is { } pe) return pe;
        if (Passwords.Verify(next, a.Str("PasswordHash"))) return "Choose a new password.";
        await _db.ExecuteAsync("UPDATE dbo.StaffAccounts SET PasswordHash = @h, PasswordChangedUtc = SYSUTCDATETIME(), MustChangePassword = 0 WHERE StaffId = @staffId", new { h = Passwords.Hash(next), staffId });
        await RevokeSessionsAsync(null, staffId, keepSession, "password changed");
        await _audit.LogAsync("Changed own password", "Staff", "S-" + staffId);
        return null;
    }

    public async Task<(int StaffId, Dictionary<string, string> Errors)> CreateFirstAdminAsync(string fullName, string email, string password, string confirm)
    {
        var e = new Dictionary<string, string>();
        fullName = Validation.Clean(fullName, 120);
        if (fullName.Length < 3) e["FullName"] = "Enter your full name.";
        if (!Validation.IsEmail(email)) e["Email"] = "Enter a valid email address.";
        // Setup always enforces a strong policy, regardless of saved settings.
        if (Passwords.Validate(password, 12, true, true, true, true, email) is { } pe) e["Password"] = pe;
        if (password != confirm) e["ConfirmPassword"] = "Passwords don't match.";
        if (e.Count > 0) return (0, e);
        var id = await _db.InTransactionAsync(async tx =>
        {
            var exists = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.StaffAccounts a WITH (UPDLOCK, HOLDLOCK) JOIN dbo.Roles r ON r.RoleId = a.RoleId WHERE r.IsSuperAdmin = 1", null, tx);
            if (exists > 0) throw new BusinessException("Setup has already been completed.");
            var roleId = await _db.ScalarAsync<int>("SELECT RoleId FROM dbo.Roles WHERE IsSuperAdmin = 1 AND IsDeleted = 0", null, tx);
            if (roleId == 0) throw new BusinessException("The Super Admin role is missing. Run Database/Seed/01-Seed.sql first.");
            var sid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.StaffAccounts (Email, EmailNormalized, FullName, PasswordHash, RoleId, Status, PasswordChangedUtc, JobTitle)
                                                  OUTPUT INSERTED.StaffId VALUES (@email, @norm, @fullName, @hash, @roleId, N'Active', SYSUTCDATETIME(), N'Administrator')",
                new { email = email.Trim(), norm = Validation.NormalizeEmail(email), fullName, hash = Passwords.Hash(password), roleId }, tx);
            await _db.ExecuteAsync("UPDATE dbo.SetupState SET IsInitialized = 1, InitializedUtc = SYSUTCDATETIME() WHERE Id = 1", null, tx);
            await _db.ExecuteAsync(@"INSERT INTO dbo.AuditLogs (ActorType, ActorId, ActorName, Action, Module, RecordRef, Ip) VALUES (N'System', NULL, N'Setup', N'First administrator created', N'Security', @rec, @ip)",
                new { rec = "S-" + sid, ip = Ip }, tx);
            return sid;
        }, System.Data.IsolationLevel.Serializable);
        _s.MarkInitialized();
        return (id, e);
    }
}
