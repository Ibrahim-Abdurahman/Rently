using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Customer;

[Route("customer")]
public sealed class AccountPagesController : CustomerBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuthService _auth;
    private readonly IFileStorage _files;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly ISecretProtector _protector;

    public AccountPagesController(IDb db, ISettingsService s, IAuthService auth, IFileStorage files, IAuditService audit, INotificationService notify, ISecretProtector protector)
    { _db = db; _s = s; _auth = auth; _files = files; _audit = audit; _notify = notify; _protector = protector; }

    private Task<Row?> Me() => _db.QuerySingleAsync(@"SELECT UserId, FullName, Email, Mobile, Country, Emirate, DateOfBirth, PreferredLanguage, ProfileFileId, EmailVerified, MobileVerified,
        IdentityVerified, IsMember, Status, CreatedUtc, ClosureRequestedUtc FROM dbo.Users WHERE UserId = @uid", new { uid = UserId });

    // ---------------- Profile ----------------
    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        var me = await Me();
        if (me is null) return NotFound();
        ViewData["Title"] = "Profile";
        return View(new ProfileVm { User = me, Emirates = _s.GetList(SettingKeys.Emirates), SmsEnabled = _s.GetBool(SettingKeys.SmsEnabled) });
    }

    [HttpPost("profile")]
    public async Task<IActionResult> Profile(string? fullName, string? mobile, string? emirate, string? dateOfBirth, string? preferredLanguage, IFormFile? photo)
    {
        var me = await Me();
        if (me is null) return NotFound();
        var name = Validation.Clean(fullName, 120);
        var profile = CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry));
        if (name.Length < 3 || !name.Contains(' ')) ModelState.AddModelError("FullName", "Enter your first and last name.");
        if (!Validation.IsPhone(mobile)) ModelState.AddModelError("Mobile", $"Enter a valid mobile number in international format, starting with {profile.DialCode}.");
        var emirates = _s.GetList(SettingKeys.Emirates);
        if (!string.IsNullOrEmpty(emirate) && !emirates.Contains(emirate)) ModelState.AddModelError("Emirate", $"Choose a valid {profile.Region.ToLowerInvariant()}.");
        DateTime? dob = null;
        if (!string.IsNullOrWhiteSpace(dateOfBirth))
        {
            if (!DateTime.TryParseExact(dateOfBirth, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) ModelState.AddModelError("DateOfBirth", "Enter a valid date of birth.");
            else if (d > DateTime.UtcNow.Date.AddYears(-18)) ModelState.AddModelError("DateOfBirth", "You must be 18 or older to use Rently.");
            else if (d < new DateTime(1900, 1, 1)) ModelState.AddModelError("DateOfBirth", "Enter a valid date of birth.");
            else dob = d;
        }
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Profile";
            return View(new ProfileVm { User = me, Emirates = emirates, SmsEnabled = _s.GetBool(SettingKeys.SmsEnabled) });
        }
        var normMobile = Validation.NormalizePhone(mobile!, profile.DialCode);
        var mobileChanged = normMobile != me.Str("Mobile");
        try
        {
            Guid? photoId = null;
            if (photo is { Length: > 0 }) photoId = (await _files.SaveAsync(photo, "profile", false, UserId, null)).FileId;
            var lang = preferredLanguage == "ar" ? "ar" : "en";
            await _db.ExecuteAsync(@"UPDATE dbo.Users SET FullName = @name, Mobile = @mobile, Emirate = @emirate, DateOfBirth = @dob, PreferredLanguage = @lang,
                MobileVerified = CASE WHEN @changed = 1 THEN 0 ELSE MobileVerified END, ProfileFileId = COALESCE(@photoId, ProfileFileId),
                UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @name WHERE UserId = @uid",
                new { name, mobile = normMobile, emirate = string.IsNullOrEmpty(emirate) ? null : emirate, dob, lang, changed = mobileChanged, photoId, uid = UserId });
            Response.Cookies.Append(Loc.Cookie, lang, new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps });
            await _audit.LogAsync("Updated profile", "Users", "U-" + UserId, null, mobileChanged ? "Mobile changed" : null);
            Flash(mobileChanged ? "Profile saved. Please verify your new mobile number." : "Profile saved.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return LocalRedirect("/customer/profile");
    }

    [HttpPost("profile/send-otp")]
    public async Task<IActionResult> SendOtp()
    {
        var err = await _auth.SendMobileOtpAsync(UserId);
        if (err is null) { Flash("We've sent a 6-digit code to your mobile."); TempData["otp-sent"] = "1"; }
        else FlashError(err);
        return LocalRedirect("/customer/profile#mobile");
    }

    [HttpPost("profile/verify-mobile")]
    public async Task<IActionResult> VerifyMobile(string? code)
    {
        var err = await _auth.VerifyMobileOtpAsync(UserId, code ?? "");
        if (err is null) Flash("Your mobile number is verified.");
        else { FlashError(err); TempData["otp-sent"] = "1"; }
        return LocalRedirect("/customer/profile#mobile");
    }

    // ---------------- Verification ----------------
    [HttpGet("verification")]
    public async Task<IActionResult> Verification()
    {
        ViewData["Documents"] = await _db.QueryAsync("SELECT DocumentId, DocType, FileId, Status, ExpiryDate, ReviewNote, ReviewedUtc, CreatedUtc FROM dbo.UserDocuments WHERE UserId = @uid AND IsDeleted = 0 ORDER BY DocumentId DESC", new { uid = UserId });
        ViewData["Me"] = await Me();
        ViewData["Title"] = "Verification";
        return View();
    }

    [HttpPost("verification")]
    public async Task<IActionResult> Upload(string? docType, string? expiry, IFormFile? file)
    {
        const string back = "/customer/verification";
        if (docType is null || !CustomerLists.DocTypes.Contains(docType)) { FlashError("Choose the document type."); return LocalRedirect(back); }
        DateTime? exp = null;
        if (docType != "Selfie")
        {
            if (!DateTime.TryParseExact(expiry, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var e)) { FlashError("Enter the document's expiry date."); return LocalRedirect(back); }
            if (e <= DateTime.UtcNow.Date) { FlashError("This document has expired. Upload a valid one."); return LocalRedirect(back); }
            exp = e;
        }
        if (file is null || file.Length == 0) { FlashError("Choose a file to upload."); return LocalRedirect(back); }
        var pending = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.UserDocuments WHERE UserId = @uid AND Status = N'Under Review' AND IsDeleted = 0", new { uid = UserId });
        if (pending >= 10) { FlashError("You have several documents waiting for review. Please wait for a decision."); return LocalRedirect(back); }
        try
        {
            var sf = await _files.SaveAsync(file, "document", true, UserId, null, allowPdf: true);
            await _db.ExecuteAsync("INSERT INTO dbo.UserDocuments (UserId, DocType, FileId, ExpiryDate) VALUES (@uid, @docType, @fid, @exp)",
                new { uid = UserId, docType, fid = sf.FileId, exp });
            await _audit.LogAsync("Uploaded identity document", "Users", "U-" + UserId, null, docType);
            Flash($"{docType} uploaded. Our team will review it, usually within one working day.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return LocalRedirect(back);
    }

    // ---------------- Security ----------------
    [HttpGet("security")]
    public async Task<IActionResult> Security()
    {
        var me = await Me();
        ViewData["Title"] = "Security";
        return View(new SecurityVm
        {
            User = me,
            CurrentSession = User.SessionId(),
            Sessions = await _db.QueryAsync("SELECT SessionId, CreatedUtc, LastSeenUtc, ExpiresUtc, Ip, UserAgent FROM dbo.UserSessions WHERE UserId = @uid AND RevokedUtc IS NULL AND ExpiresUtc > SYSUTCDATETIME() ORDER BY LastSeenUtc DESC", new { uid = UserId }),
            Attempts = await _db.QueryAsync("SELECT TOP 20 Ip, Succeeded, Reason, CreatedUtc FROM dbo.LoginAttempts WHERE Email = @email AND IsStaff = 0 ORDER BY Id DESC", new { email = Validation.NormalizeEmail(me?.Str("Email") ?? "") }),
        });
    }

    [HttpPost("security/password")]
    public async Task<IActionResult> ChangePassword(string? currentPassword, string? newPassword, string? confirmPassword)
    {
        if (newPassword != confirmPassword) { FlashError("The new passwords don't match."); return LocalRedirect("/customer/security"); }
        var err = await _auth.ChangeUserPasswordAsync(UserId, currentPassword ?? "", newPassword ?? "", User.SessionId());
        if (err is null) Flash("Password changed. You've been signed out on your other devices.");
        else FlashError(err);
        return LocalRedirect("/customer/security");
    }

    [HttpPost("security/sessions/{sid:guid}/revoke")]
    public async Task<IActionResult> RevokeSession(Guid sid)
    {
        if (sid == User.SessionId()) { FlashError("To end this session, log out."); return LocalRedirect("/customer/security"); }
        var n = await _db.ExecuteAsync("UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = N'revoked by user' WHERE SessionId = @sid AND UserId = @uid AND RevokedUtc IS NULL", new { sid, uid = UserId });
        if (n > 0) { await _audit.LogAsync("Signed out a device", "Users", "U-" + UserId); Flash("That device has been signed out."); }
        return LocalRedirect("/customer/security");
    }

    [HttpPost("security/sessions/revoke-others")]
    public async Task<IActionResult> RevokeOthers()
    {
        await _auth.RevokeSessionsAsync(UserId, null, User.SessionId(), "signed out by user");
        await _audit.LogAsync("Signed out all other devices", "Users", "U-" + UserId);
        Flash("You've been signed out everywhere else.");
        return LocalRedirect("/customer/security");
    }

    [HttpPost("security/close")]
    public async Task<IActionResult> RequestClosure(string? reason, string? confirm)
    {
        if (confirm != "CLOSE") { FlashError("Type CLOSE to confirm."); return LocalRedirect("/customer/security"); }
        var active = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.Bookings WHERE (RenterUserId = @uid OR OwnerUserId = @uid)
            AND Status IN (N'Pending Payment', N'Pending Owner Approval', N'Confirmed', N'Ready for Pickup', N'Collected', N'Active Rental', N'Extension Requested', N'Return Due', N'Overdue', N'Returned', N'Disputed', N'Cancellation Requested', N'Refund Pending')",
            new { uid = UserId });
        if (active > 0) { FlashError("You have bookings in progress. You can close your account once they're completed and settled."); return LocalRedirect("/customer/security"); }
        await _db.ExecuteAsync("UPDATE dbo.Users SET ClosureRequestedUtc = SYSUTCDATETIME(), ClosureReason = @reason WHERE UserId = @uid", new { reason = Validation.Clean(reason, 300), uid = UserId });
        await _audit.LogAsync("Requested account closure", "Users", "U-" + UserId, null, Validation.Clean(reason, 300));
        Flash("We've received your request. Our team will close your account and confirm by email.");
        return LocalRedirect("/customer/security");
    }

    // ---------------- Notification settings ----------------
    [HttpGet("settings")]
    public async Task<IActionResult> Settings()
    {
        var prefs = await _db.QueryAsync("SELECT EventKey, Email, Sms, InApp FROM dbo.NotificationPreferences WHERE UserId = @uid", new { uid = UserId });
        ViewData["Title"] = "Notification settings";
        ViewData["SmsEnabled"] = _s.GetBool(SettingKeys.SmsEnabled);
        return View(prefs);
    }

    [HttpPost("settings")]
    public async Task<IActionResult> SaveSettings()
    {
        var form = Request.Form;
        await _db.InTransactionAsync(async tx =>
        {
            foreach (var (key, _) in CustomerLists.PreferenceEvents)
            {
                bool email = form.ContainsKey("email:" + key), sms = form.ContainsKey("sms:" + key), inApp = form.ContainsKey("inapp:" + key);
                await _db.ExecuteAsync(@"MERGE dbo.NotificationPreferences AS t USING (SELECT @uid AS UserId, @key AS EventKey) AS s ON t.UserId = s.UserId AND t.EventKey = s.EventKey
                    WHEN MATCHED THEN UPDATE SET Email = @email, Sms = @sms, InApp = @inApp
                    WHEN NOT MATCHED THEN INSERT (UserId, EventKey, Email, Sms, InApp) VALUES (@uid, @key, @email, @sms, @inApp);", new { uid = UserId, key, email, sms, inApp }, tx);
            }
        });
        await _audit.LogAsync("Updated notification preferences", "Users", "U-" + UserId);
        Flash("Notification settings saved. Security and account emails are always sent.");
        return LocalRedirect("/customer/settings");
    }

    // ---------------- Become a member ----------------
    private async Task<BecomeMemberVm> MemberVm(Dictionary<string, string?>? form = null) => new()
    {
        Application = await _db.QuerySingleAsync("SELECT TOP 1 * FROM dbo.MemberApplications WHERE UserId = @uid ORDER BY ApplicationId DESC", new { uid = UserId }),
        Enabled = _s.GetBool(SettingKeys.MemberApplicationsEnabled, true),
        Emirates = _s.GetList(SettingKeys.Emirates),
        Form = form ?? new(),
        IdentityVerified = await _db.ScalarAsync<bool>("SELECT IdentityVerified FROM dbo.Users WHERE UserId = @uid", new { uid = UserId }),
    };

    [HttpGet("become-member")]
    public async Task<IActionResult> BecomeMember()
    {
        if (User.IsMember()) return LocalRedirect("/member");
        ViewData["Title"] = "Become a member";
        return View(await MemberVm());
    }

    [HttpPost("become-member")]
    public async Task<IActionResult> Apply()
    {
        if (User.IsMember()) return LocalRedirect("/member");
        var f = Request.Form.ToDictionary(k => k.Key, k => (string?)k.Value.ToString());
        string V(string k) => f.TryGetValue(k, out var v) ? (v ?? "").Trim() : "";
        var vm = await MemberVm(f);
        if (!vm.Enabled) { FlashError("Member applications are closed at the moment."); return LocalRedirect("/customer/become-member"); }
        if (vm.Application?.Str("Status") is "Pending" or "Info requested") { FlashError("You already have an application in review."); return LocalRedirect("/customer/become-member"); }

        var display = Validation.Clean(V("DisplayName"), 60);
        if (display.Length < 3) ModelState.AddModelError("DisplayName", "Enter a display name (3–60 characters).");
        var bio = Validation.Clean(V("Bio"), 600);
        if (bio.Length < 20) ModelState.AddModelError("Bio", "Tell renters a little about yourself (at least 20 characters).");
        var address = Validation.Clean(V("PickupAddress"), 300);
        if (address.Length < 8) ModelState.AddModelError("PickupAddress", "Enter your pickup address.");
        var emirate = V("Emirate");
        var profile = CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry));
        if (!vm.Emirates.Contains(emirate)) ModelState.AddModelError("Emirate", $"Choose your {profile.Region.ToLowerInvariant()}.");
        var area = Validation.Clean(V("PublicArea"), 80);
        if (area.Length < 2) ModelState.AddModelError("PublicArea", "Enter the area shown publicly, e.g. JLT.");
        var idType = V("IdType");
        if (idType is not ("National ID" or "Emirates ID" or "Passport")) ModelState.AddModelError("IdType", "Choose an ID type.");
        var idNumber = new string(V("IdNumber").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (idNumber.Length < 6 || idNumber.Length > 20) ModelState.AddModelError("IdNumber", "Enter your ID number.");
        if (!DateTime.TryParseExact(V("IdExpiry"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var idExpiry) || idExpiry <= DateTime.UtcNow.Date)
            ModelState.AddModelError("IdExpiry", "Enter a future expiry date for your ID.");
        var bank = Validation.Clean(V("BankName"), 60);
        if (bank.Length < 2) ModelState.AddModelError("BankName", "Enter your bank name.");
        var holder = Validation.Clean(V("AccountHolder"), 120);
        if (holder.Length < 3) ModelState.AddModelError("AccountHolder", "Enter the account holder name.");
        var iban = Validation.NormalizeIban(V("Iban"));
        if (Validation.BankAccountError(iban, profile.UsesIban) is { } ibanError) ModelState.AddModelError("Iban", ibanError);
        var bankCode = Validation.Clean(V("BankCode"), 20);
        if (!profile.UsesIban && bankCode.Length < 4) ModelState.AddModelError("BankCode", $"Enter your bank's {profile.BankCodeLabel?.ToLowerInvariant() ?? "bank code"}.");
        if (V("AcceptPolicy") != "true") ModelState.AddModelError("AcceptPolicy", "Accept the member listing policy to continue.");
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Become a member";
            return View("BecomeMember", vm);
        }
        var appId = await _db.InTransactionAsync(async tx =>
        {
            var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.MemberApplications (UserId, DisplayName, Bio, PickupAddress, Emirate, PublicArea, IdType, IdNumberLast4, IdNumberHash, IdExpiry,
                BankName, AccountHolder, IbanEncrypted, IbanLast4, BankCode) OUTPUT INSERTED.ApplicationId
                VALUES (@uid, @display, @bio, @address, @emirate, @area, @idType, @last4, @hash, @idExpiry, @bank, @holder, @ibanEnc, @ibanLast4, @bankCode)",
                new { uid = UserId, display, bio, address, emirate, area, idType, last4 = idNumber[^4..], hash = Tokens.Sha256(idNumber), idExpiry, bank, holder,
                      ibanEnc = _protector.Protect(iban), ibanLast4 = iban[^4..], bankCode = bankCode.Length > 0 ? bankCode : null }, tx);
            await _audit.LogAsync("Applied to become a member", "Members", "MA-" + id, null, display, tx: tx);
            await _notify.NotifyAdminsAsync("member.application_received", new Dictionary<string, string?> { ["applicant"] = User.DisplayName() }, "/admin/members/applications", tx);
            return id;
        });
        Flash("Application submitted. We'll review it and let you know, usually within a day.");
        return LocalRedirect("/customer/become-member");
    }

    [HttpPost("become-member/reply")]
    public async Task<IActionResult> Reply(string? reply)
    {
        var text = Validation.Clean(reply, 1000);
        if (text.Length < 5) { FlashError("Write your reply."); return LocalRedirect("/customer/become-member"); }
        var n = await _db.ExecuteAsync(@"UPDATE dbo.MemberApplications SET ApplicantReply = @text, Status = N'Pending'
            WHERE ApplicationId = (SELECT TOP 1 ApplicationId FROM dbo.MemberApplications WHERE UserId = @uid ORDER BY ApplicationId DESC) AND Status = N'Info requested'", new { text, uid = UserId });
        if (n == 0) { FlashError("Your application isn't waiting for information."); return LocalRedirect("/customer/become-member"); }
        await _audit.LogAsync("Replied to member application request", "Members", "U-" + UserId);
        await _notify.NotifyAdminsAsync("member.application_received", new Dictionary<string, string?> { ["applicant"] = User.DisplayName() + " (reply)" }, "/admin/members/applications");
        Flash("Thanks – your reply has been sent and your application is back in review.");
        return LocalRedirect("/customer/become-member");
    }
}
