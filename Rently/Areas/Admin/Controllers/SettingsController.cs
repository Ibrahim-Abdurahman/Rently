using System.Globalization;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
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
    private readonly ICurrencyService _currencies;
    public SettingsController(IDb db, ISettingsService s, IAuditService audit, ICurrencyService currencies) { _db = db; _s = s; _audit = audit; _currencies = currencies; }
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
            case "theme": ViewData["CanEdit"] = await Can("Settings.Edit"); return View(V + "Theme.cshtml", new SettingsPageModel { Page = page, Values = ThemeValues() });
            case "currencies":
                ViewData["CanEdit"] = await Can("Settings.Edit");
                ViewData["Currencies"] = await _db.QueryAsync("SELECT Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, IsActive, SortOrder, UpdatedUtc FROM dbo.Currencies ORDER BY SortOrder, Code");
                return View(V + "Currencies.cshtml", page);
            case "tax":
                ViewData["CanEdit"] = await Can("Settings.Edit");
                ViewData["TaxRates"] = await _db.QueryAsync("SELECT Country, NameAr, RatePercent, CurrencyCode, IsActive, SortOrder FROM dbo.TaxRates ORDER BY SortOrder, Country");
                ViewData["OperatingCountry"] = OperatingCountry();
                ViewData["Currencies"] = _currencies.Active;
                return View(V + "Tax.cshtml", page);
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
        var oldCurrency = _s.Get(SettingKeys.Currency);
        var oldCountry = _s.Get(SettingKeys.OperatingCountry);
        var oldZone = _s.Get(SettingKeys.TimeZone);
        var errors = await _s.SavePageAsync(key, form, User.DisplayName(), StaffId);
        if (errors.Count > 0)
        {
            foreach (var (k, v) in errors) ModelState.AddModelError(k, v);
            var shown = form.ToDictionary(kv => kv.Key, kv => SettingsCatalog.Field(kv.Key)?.Type == FieldType.Secret ? (_s.HasSecret(kv.Key) ? "set" : null) : kv.Value);
            ViewData["CanEdit"] = true;
            return View(V + "Page.cshtml", new SettingsPageModel { Page = page, Values = shown, Errors = errors });
        }
        if (key == "general")
        {
            var newCurrency = _s.Get(SettingKeys.Currency);
            var newCountry = _s.Get(SettingKeys.OperatingCountry);
            if (newCurrency != oldCurrency) await ApplyBaseCurrencyAsync(oldCurrency, newCurrency);
            if (newCountry != oldCountry)
            {
                await SyncOperatingVatAsync();
                await _audit.LogAsync("Changed operating country", "Settings", "general", oldCountry, newCountry);
                // The time zone follows the country unless the admin picked a different zone in the same save.
                if (_s.Get(SettingKeys.TimeZone) == oldZone) await FollowCountryTimeZoneAsync(newCountry);
            }
            if (newCurrency != oldCurrency)
            {
                Flash($"Platform currency changed from {oldCurrency} to {newCurrency}. Exchange rates were re-expressed in {newCurrency}. Review the amounts set in the platform currency: service fee, deposit limits, late fees, payout limits and the refund approval threshold.");
                return LocalRedirect("/admin/settings/general");
            }
        }
        Flash($"{page.Title} settings saved.");
        return LocalRedirect($"/admin/settings/{key}");
    }

    /// <summary>Make <paramref name="code"/> the base currency: it becomes 1.0 and every other rate is re-expressed in it
    /// (new rate = old rate / old rate of the new base). Stored amounts are not converted; they are read in the new currency.</summary>
    private async Task ApplyBaseCurrencyAsync(string oldCode, string code)
    {
        var pivot = await _db.ScalarAsync<decimal?>("SELECT RateToBase FROM dbo.Currencies WHERE Code = @code", new { code }) ?? 0m;
        if (pivot <= 0) pivot = 1m;
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync(@"UPDATE dbo.Currencies SET
                    RateToBase = CASE WHEN Code = @code THEN 1 ELSE CASE WHEN ROUND(RateToBase / @pivot, 6) < 0.000001 THEN 0.000001 ELSE ROUND(RateToBase / @pivot, 6) END END,
                    IsBase = CASE WHEN Code = @code THEN 1 ELSE 0 END,
                    IsActive = CASE WHEN Code = @code THEN 1 ELSE IsActive END,
                    UpdatedUtc = SYSUTCDATETIME()", new { code, pivot }, tx);
        });
        await _audit.LogAsync("Changed platform currency", "Settings", "general", oldCode, code);
        await _currencies.LoadAsync();
    }

    // ---------------- Theme & branding (QA F-06) ----------------

    private Dictionary<string, string?> ThemeValues() => new[]
    {
        SettingKeys.CustomTheme, SettingKeys.PrimaryColor, SettingKeys.PrimaryDark, SettingKeys.AccentColor, SettingKeys.FontStyle,
        SettingKeys.LogoFileId, SettingKeys.LogoDarkFileId, SettingKeys.FaviconFileId, SettingKeys.OgImageFileId,
    }.ToDictionary(k => k, k => (string?)_s.Get(k));

    [HttpPost("branding-theme/save")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> SaveTheme([FromServices] IFileStorage files)
    {
        var form = new Dictionary<string, string?>
        {
            [SettingKeys.CustomTheme] = Request.Form["brand.customTheme"].Contains("true") ? "true" : "false",
            [SettingKeys.PrimaryColor] = Request.Form[SettingKeys.PrimaryColor].ToString(),
            [SettingKeys.PrimaryDark] = Request.Form[SettingKeys.PrimaryDark].ToString(),
            [SettingKeys.AccentColor] = Request.Form[SettingKeys.AccentColor].ToString(),
            [SettingKeys.FontStyle] = Request.Form[SettingKeys.FontStyle].ToString(),
        };
        foreach (var (field, key) in new[] { ("logo", SettingKeys.LogoFileId), ("logoDark", SettingKeys.LogoDarkFileId), ("favicon", SettingKeys.FaviconFileId), ("ogImage", SettingKeys.OgImageFileId) })
        {
            var up = Request.Form.Files[field];
            if (Request.Form[key + ".clear"] == "1") form[key] = "";
            else if (up is { Length: > 0 })
            {
                try { form[key] = (await files.SaveAsync(up, "branding", false, null, StaffId)).FileId.ToString(); }
                catch (BusinessException ex) { FlashError($"{field}: {ex.Message}"); return LocalRedirect("/admin/settings/branding-theme"); }
            }
            else form[key] = _s.Get(key); // unchanged
        }
        var errors = await _s.SavePageAsync("branding-theme", form, User.DisplayName(), StaffId);
        if (errors.Count > 0) { FlashError(string.Join(" ", errors.Values)); return LocalRedirect("/admin/settings/branding-theme"); }
        Flash("Theme & branding saved.");
        return LocalRedirect("/admin/settings/branding-theme");
    }

    [HttpPost("branding-theme/reset")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> ResetTheme()
    {
        var form = new Dictionary<string, string?>
        {
            [SettingKeys.CustomTheme] = "false", [SettingKeys.PrimaryColor] = "#0B4A3F", [SettingKeys.PrimaryDark] = "#083A31",
            [SettingKeys.AccentColor] = "#D9A21B", [SettingKeys.FontStyle] = "Default",
            [SettingKeys.LogoFileId] = "", [SettingKeys.LogoDarkFileId] = "", [SettingKeys.FaviconFileId] = "", [SettingKeys.OgImageFileId] = "",
        };
        await _s.SavePageAsync("branding-theme", form, User.DisplayName(), StaffId);
        Flash("Theme reset to the Rently default.");
        return LocalRedirect("/admin/settings/branding-theme");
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

    [HttpPost("integrations/whatsapp-test")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> TestWhatsApp(string? to, [FromServices] IHttpClientFactory http)
    {
        const string back = "/admin/settings/integrations";
        to = (to ?? "").Trim();
        if (!Validation.IsPhone(to)) { FlashError($"Enter a valid mobile number in international format, starting with {CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry)).DialCode}."); return LocalRedirect(back); }
        var endpoint = _s.Get(SettingKeys.WhatsAppEndpoint);
        var token = _s.GetSecret(SettingKeys.WhatsAppToken);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(token))
        {
            FlashError("Add the WhatsApp endpoint and access token, then save, before sending a test.");
            return LocalRedirect(back);
        }
        var number = Validation.NormalizePhone(to, CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry)).DialCode).TrimStart('+');
        var payload = new { messaging_product = "whatsapp", to = number, type = "text", text = new { body = $"Test message from {_s.Get(SettingKeys.SiteName)}. If you received this, WhatsApp is configured correctly." } };
        try
        {
            var client = http.CreateClient("whatsapp");
            using var req = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json") };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await client.SendAsync(req, HttpContext.RequestAborted);
            if (res.IsSuccessStatusCode) { await _audit.LogAsync("Sent WhatsApp test", "Settings", "integrations", null, number); Flash($"WhatsApp test sent to {to}."); }
            else { var msg = $"WhatsApp API returned {(int)res.StatusCode}."; await _audit.LogAsync("WhatsApp test failed", "Settings", "integrations", null, msg, "Failure"); FlashError(msg + " Check the endpoint, token and that the number is allowed."); }
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException or UriFormatException)
        {
            FlashError("Couldn't reach WhatsApp: " + ex.Message);
        }
        return LocalRedirect(back);
    }

    // ---------------------------------------------------------------- Currencies and tax (F-07)
    private string OperatingCountry() => _s.Get(SettingKeys.OperatingCountry) is { Length: > 0 } c ? c : "United Arab Emirates";

    [HttpPost("currencies/save")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> SaveCurrency(string? code, string? nameEn, string? nameAr, string? symbol, int decimalPlaces, decimal rateToBase, int sortOrder)
    {
        const string back = "/admin/settings/currencies";
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length != 3 || !code.All(char.IsLetter)) { FlashError("Enter a 3-letter currency code, e.g. USD."); return LocalRedirect(back); }
        var nameEnC = Validation.Clean(nameEn, 60); var symbolC = Validation.Clean(symbol, 8);
        if (nameEnC.Length < 2) { FlashError("Enter the currency name."); return LocalRedirect(back); }
        if (symbolC.Length < 1) symbolC = code;
        if (decimalPlaces < 0 || decimalPlaces > 4) decimalPlaces = 2;
        if (rateToBase <= 0) { FlashError($"Enter an exchange rate greater than zero (how many {_currencies.Base.Code} one unit is worth)."); return LocalRedirect(back); }
        await _db.ExecuteAsync(@"MERGE dbo.Currencies AS t USING (SELECT @code AS Code) AS s ON t.Code = s.Code
            WHEN MATCHED THEN UPDATE SET NameEn=@nameEn, NameAr=@nameAr, Symbol=@symbol, DecimalPlaces=@dp, RateToBase=@rate, SortOrder=@sort, UpdatedUtc=SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT (Code,NameEn,NameAr,Symbol,DecimalPlaces,RateToBase,IsBase,IsActive,SortOrder,UpdatedUtc)
                VALUES (@code,@nameEn,@nameAr,@symbol,@dp,@rate,0,1,@sort,SYSUTCDATETIME());",
            new { code, nameEn = nameEnC, nameAr = Validation.Clean(nameAr, 60), symbol = symbolC, dp = (byte)decimalPlaces, rate = rateToBase, sort = sortOrder });
        await _audit.LogAsync("Saved currency", "Settings", code, null, "rate " + rateToBase.ToString(CultureInfo.InvariantCulture));
        await _currencies.LoadAsync();
        Flash($"Currency {code} saved.");
        return LocalRedirect(back);
    }

    [HttpPost("currencies/{code}/toggle")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> ToggleCurrency(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        var c = await _db.QuerySingleAsync("SELECT IsBase, IsActive FROM dbo.Currencies WHERE Code = @code", new { code });
        if (c is null) return NotFound();
        if (c.Bool("IsBase")) { FlashError("The base currency can't be turned off."); return LocalRedirect("/admin/settings/currencies"); }
        await _db.ExecuteAsync("UPDATE dbo.Currencies SET IsActive = CASE WHEN IsActive = 1 THEN 0 ELSE 1 END, UpdatedUtc = SYSUTCDATETIME() WHERE Code = @code", new { code });
        await _audit.LogAsync("Toggled currency", "Settings", code, c.Bool("IsActive") ? "Active" : "Off", c.Bool("IsActive") ? "Off" : "Active");
        await _currencies.LoadAsync();
        Flash("Currency updated.");
        return LocalRedirect("/admin/settings/currencies");
    }

    [HttpPost("tax/save")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> SaveTax(string? country, string? nameAr, decimal ratePercent, int sortOrder, string? currencyCode)
    {
        const string back = "/admin/settings/tax";
        var countryC = Validation.Clean(country, 60);
        if (countryC.Length < 2) { FlashError("Enter a country name."); return LocalRedirect(back); }
        if (ratePercent < 0 || ratePercent > 100) { FlashError("Enter a tax rate between 0 and 100."); return LocalRedirect(back); }
        var cur = _currencies.Find(currencyCode) ?? _currencies.Base;
        await _db.ExecuteAsync(@"MERGE dbo.TaxRates AS t USING (SELECT @country AS Country) AS s ON t.Country = s.Country
            WHEN MATCHED THEN UPDATE SET NameAr=@nameAr, RatePercent=@rate, SortOrder=@sort, CurrencyCode=@cur
            WHEN NOT MATCHED THEN INSERT (Country,NameAr,RatePercent,CurrencyCode,IsActive,SortOrder) VALUES (@country,@nameAr,@rate,@cur,1,@sort);",
            new { country = countryC, nameAr = Validation.Clean(nameAr, 60), rate = ratePercent, sort = sortOrder, cur = cur.Code });
        await _audit.LogAsync("Saved tax rate", "Settings", countryC, null, ratePercent.ToString(CultureInfo.InvariantCulture) + "% in " + cur.Code);
        await SyncOperatingVatAsync();
        Flash($"{countryC} saved: {cur.Code}, {ratePercent.ToString("0.##", CultureInfo.InvariantCulture)}% tax.");
        return LocalRedirect(back);
    }

    [HttpPost("tax/{country}/toggle")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> ToggleTax(string country)
    {
        var countryC = Validation.Clean(country, 60);
        var n = await _db.ExecuteAsync("UPDATE dbo.TaxRates SET IsActive = CASE WHEN IsActive = 1 THEN 0 ELSE 1 END WHERE Country = @country", new { country = countryC });
        if (n == 0) return NotFound();
        await SyncOperatingVatAsync();
        Flash("Tax rate updated.");
        return LocalRedirect("/admin/settings/tax");
    }

    [HttpPost("tax/operating")]
    [RequirePermission("Settings.Edit")]
    public async Task<IActionResult> SaveOperatingCountry(string? country)
    {
        var countryC = Validation.Clean(country, 60);
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.TaxRates WHERE Country = @country AND IsActive = 1", new { country = countryC }) == 0)
        { FlashError("Choose a country that has an active tax rate."); return LocalRedirect("/admin/settings/tax"); }
        await SetSettingAsync(SettingKeys.OperatingCountry, countryC, "pricing");
        await SyncOperatingVatAsync();
        await FollowCountryTimeZoneAsync(countryC);
        await _audit.LogAsync("Changed operating country", "Settings", "tax", null, countryC);
        Flash($"Operating country set to {countryC}. Checkout VAT now follows its rate.");
        return LocalRedirect("/admin/settings/tax");
    }

    // Mirror the operating country's active tax rate into pricing.vatRate so the pricing engine (unchanged) uses it.
    /// <summary>Set the display time zone to the operating country's default.</summary>
    private async Task FollowCountryTimeZoneAsync(string country)
    {
        var zone = CountryProfiles.For(country).TimeZone;
        if (_s.Get(SettingKeys.TimeZone) == zone) return;
        await SetSettingAsync(SettingKeys.TimeZone, zone, "region");
        await _audit.LogAsync("Time zone follows operating country", "Settings", "general", null, zone);
        await _s.LoadAsync();
    }

    private async Task SyncOperatingVatAsync()
    {
        var rate = await _db.ScalarAsync<decimal?>("SELECT RatePercent FROM dbo.TaxRates WHERE Country = @country AND IsActive = 1", new { country = OperatingCountry() });
        await SetSettingAsync(SettingKeys.VatRate, (rate ?? 0m).ToString(CultureInfo.InvariantCulture), "pricing");
        await _s.LoadAsync();
        await _currencies.LoadAsync(); // markets (countries) are cached with the currencies
    }

    private Task SetSettingAsync(string key, string value, string category) => _db.ExecuteAsync(
        @"MERGE dbo.SystemSettings AS t USING (SELECT @key AS [Key]) AS s ON t.[Key] = s.[Key]
          WHEN MATCHED THEN UPDATE SET Value=@value, UpdatedUtc=SYSUTCDATETIME(), UpdatedBy=@by
          WHEN NOT MATCHED THEN INSERT ([Key],Category,Value,IsSecret,UpdatedUtc,UpdatedBy) VALUES (@key,@cat,@value,0,SYSUTCDATETIME(),@by);",
        new { key, value, cat = category, by = User.DisplayName() });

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
            new { name, mobile = string.IsNullOrWhiteSpace(mobile) ? null : Validation.NormalizePhone(mobile, CountryProfiles.For(_s.Get(SettingKeys.OperatingCountry)).DialCode), job = Validation.Clean(jobTitle, 120) is { Length: > 0 } j ? j : null, photo, sid = StaffId });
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
