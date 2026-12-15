using System.Globalization;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;

namespace Rently.Services;

public static class SettingKeys
{
    public const string SiteName = "site.name", Tagline = "site.tagline", SiteDescription = "site.description";
    public const string Currency = "currency.code", TimeZone = "region.timezone", DateFormat = "region.dateFormat", TimeFormat = "region.timeFormat";
    public const string MaintenanceMode = "maintenance.enabled", MaintenanceMessage = "maintenance.message";
    public const string LegalName = "brand.legalName", TradeLicence = "brand.tradeLicence", Trn = "brand.trn", Address = "brand.address",
        SupportEmail = "brand.supportEmail", SupportPhone = "brand.supportPhone", PrimaryColor = "brand.primaryColor", EmailFooter = "brand.emailFooter";
    // Theme & branding (QA F-06)
    public const string CustomTheme = "brand.customTheme", PrimaryDark = "brand.primaryDark", AccentColor = "brand.accentColor", FontStyle = "brand.fontStyle",
        LogoFileId = "brand.logoFileId", LogoDarkFileId = "brand.logoDarkFileId", FaviconFileId = "brand.faviconFileId", OgImageFileId = "brand.ogImageFileId";
    public const string RegEnabled = "reg.enabled", RequireEmailVerification = "reg.requireEmailVerification", RequireMobileVerification = "reg.requireMobileVerification", RequireIdForBooking = "reg.requireIdForBooking";
    public const string PwMinLength = "pw.minLength", PwUpperLower = "pw.upperLower", PwNumber = "pw.number", PwSymbol = "pw.symbol", PwBlockCommon = "pw.blockCommon";
    public const string MemberApplicationsEnabled = "member.applicationsEnabled", MemberRequireVerifiedId = "member.requireVerifiedId", MemberApprovalSlaHours = "member.approvalSlaHours", MemberOwnerReviews = "member.ownerReviews";
    public const string CustomerSessionTimeout = "session.customerIdleMinutes", AdminSessionTimeout = "session.adminIdleMinutes", CustomerAbsoluteHours = "session.customerAbsoluteHours", AdminAbsoluteHours = "session.adminAbsoluteHours";
    public const string LoginMaxAttempts = "login.maxAttempts", LoginLockoutMinutes = "login.lockoutMinutes", StaffPasswordExpiryDays = "staff.passwordExpiryDays", StaffIpAllowList = "staff.ipAllowList";
    public const string UploadMaxMb = "upload.maxMb";
    public const string ListingRequireApproval = "listing.requireApproval", ListingReapproveOnEdit = "listing.reapproveOnEdit", ListingMinImages = "listing.minImages", ListingMaxImages = "listing.maxImages";
    public const string BookingAllowInstant = "booking.allowInstant", OwnerResponseHours = "booking.ownerResponseHours", ReservationMinutes = "booking.reservationMinutes",
        BookingMaxDays = "booking.maxDays", BookingMinNoticeHours = "booking.minNoticeHours", BookingAdvanceDays = "booking.advanceDays";
    public const string ServiceFee = "pricing.serviceFee", VatRate = "pricing.vatRate", AllowDiscounts = "pricing.allowDiscounts", MaxDiscount = "pricing.maxDiscount", OperatingCountry = "pricing.operatingCountry";
    public const string DepositMin = "deposit.min", DepositMax = "deposit.max", DepositClaimWindowHours = "deposit.claimWindowHours", DepositAutoRelease = "deposit.autoRelease", DisputeDecisionDays = "dispute.decisionDays";
    public const string CancelFreeHours = "cancel.freeHours", CancelPartialPercent = "cancel.partialPercent", CancelRefundServiceFee = "cancel.refundServiceFee", CancelMemberCutoffHours = "cancel.memberCutoffHours",
        RefundProcessingText = "refund.processingText", RefundApprovalAbove = "refund.approvalAbove";
    public const string LateEnabled = "late.enabled", LateGraceMinutes = "late.graceMinutes", LateHourlyFee = "late.hourlyFee", LateDailyMax = "late.dailyMax", LateEscalateHours = "late.escalateHours";
    public const string Emirates = "locations.emirates", HideExactAddress = "locations.hideExactAddress";
    public const string PaymentMode = "payment.mode", StripePublishableKey = "stripe.publishableKey", StripeSecretKey = "stripe.secretKey", StripeWebhookSecret = "stripe.webhookSecret";
    public const string WhatsAppEnabled = "whatsapp.enabled", WhatsAppEndpoint = "whatsapp.endpoint", WhatsAppToken = "whatsapp.token", WhatsAppFrom = "whatsapp.from";
    public const string MapsProvider = "maps.provider", MapsApiKey = "maps.apiKey";
    public const string RecaptchaEnabled = "recaptcha.enabled", RecaptchaSiteKey = "recaptcha.siteKey", RecaptchaSecret = "recaptcha.secret";
    public const string AnalyticsProvider = "analytics.provider", AnalyticsId = "analytics.id";
    public const string PayoutMin = "payout.min", PayoutMax = "payout.max", PayoutHoldDaysAfterIbanChange = "payout.holdDaysAfterIbanChange", EarningAvailableAfterHours = "earning.availableAfterHours";
    public const string SmtpEnabled = "smtp.enabled", SmtpHost = "smtp.host", SmtpPort = "smtp.port", SmtpSsl = "smtp.ssl", SmtpUsername = "smtp.username", SmtpPassword = "smtp.password", SmtpFromName = "smtp.fromName", SmtpFromEmail = "smtp.fromEmail";
    public const string SmsEnabled = "sms.enabled", SmsEndpoint = "sms.endpoint", SmsApiKey = "sms.apiKey", SmsSenderId = "sms.senderId", SmsDailyLimit = "sms.dailyLimit";
    public const string PickupReminderHours = "notify.pickupReminderHours", ReturnReminderHours = "notify.returnReminderHours", SmsQuietStart = "notify.smsQuietStart", SmsQuietEnd = "notify.smsQuietEnd", AdminEmails = "notify.adminEmails";
    public const string BlockContacts = "messages.blockContacts";
    public const string SeoHomeTitle = "seo.homeTitle", SeoSitemap = "seo.sitemap", SeoRobots = "seo.robots";
}

public interface ISettingsService
{
    string Get(string key);
    int GetInt(string key, int fallback = 0);
    decimal GetDec(string key, decimal fallback = 0);
    bool GetBool(string key, bool fallback = false);
    string[] GetList(string key);
    /// <summary>Decrypted secret value. Never send this to a view.</summary>
    string? GetSecret(string key);
    bool HasSecret(string key);
    Task LoadAsync(CancellationToken ct = default);
    Task EnsureDefaultsAsync(CancellationToken ct = default);
    Task<bool> IsInitializedAsync();
    void MarkInitialized();
    /// <summary>Validates and saves the posted values for one settings page. Returns field errors (empty when saved).</summary>
    Task<Dictionary<string, string>> SavePageAsync(string pageKey, IDictionary<string, string?> form, string actor, int staffId, CancellationToken ct = default);
    decimal CurrentCommissionRate();
    TimeZoneInfo Zone { get; }
}

public sealed class SettingsService : ISettingsService
{
    private readonly IDb _db;
    private readonly ISecretProtector _protector;
    private readonly IServiceProvider _sp;
    private readonly ILogger<SettingsService> _log;
    private volatile Dictionary<string, (string? Value, bool Secret)> _values = new();
    private decimal _commission = 5m;
    private volatile bool _initialized;
    private DateTime _initCheckedUtc = DateTime.MinValue;
    private readonly object _initLock = new();
    private Task<bool>? _initCheck;
    private TimeZoneInfo _zone = ResolveZone("Asia/Dubai");

    public SettingsService(IDb db, ISecretProtector protector, IServiceProvider sp, ILogger<SettingsService> log)
    {
        _db = db; _protector = protector; _sp = sp; _log = log;
    }

    public TimeZoneInfo Zone => _zone;

    private static TimeZoneInfo ResolveZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception)
        {
            // Older Windows without ICU can't resolve IANA ids: use the Windows id for the zones we offer, else UTC.
            if (CountryProfiles.WindowsZoneIds.TryGetValue(id, out var win)) { try { return TimeZoneInfo.FindSystemTimeZoneById(win); } catch (Exception) { } }
            return TimeZoneInfo.Utc;
        }
    }

    public string Get(string key)
    {
        if (_values.TryGetValue(key, out var v) && !v.Secret) return v.Value ?? "";
        return SettingsCatalog.Field(key)?.Default ?? "";
    }
    public int GetInt(string key, int fallback = 0) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;
    public decimal GetDec(string key, decimal fallback = 0) => decimal.TryParse(Get(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : fallback;
    public bool GetBool(string key, bool fallback = false) => bool.TryParse(Get(key), out var b) ? b : fallback;
    public string[] GetList(string key) => Get(key).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    public string? GetSecret(string key) => _values.TryGetValue(key, out var v) && v.Secret ? _protector.Unprotect(v.Value) : null;
    public bool HasSecret(string key) => _values.TryGetValue(key, out var v) && v.Secret && !string.IsNullOrEmpty(v.Value);
    public decimal CurrentCommissionRate() => _commission;

    public async Task LoadAsync(CancellationToken ct = default)
    {
        var rows = await _db.QueryAsync("SELECT [Key], Value, IsSecret FROM dbo.SystemSettings", null, null, ct);
        _values = rows.ToDictionary(r => r.Str("Key"), r => (r.StrOrNull("Value"), r.Bool("IsSecret")), StringComparer.OrdinalIgnoreCase);
        _commission = await _db.ScalarAsync<decimal?>(@"SELECT TOP 1 Rate FROM dbo.CommissionRates WHERE EffectiveFromUtc <= SYSUTCDATETIME()
                                                         AND (EffectiveToUtc IS NULL OR EffectiveToUtc > SYSUTCDATETIME()) ORDER BY EffectiveFromUtc DESC", null, null, ct) ?? 5m;
        _zone = ResolveZone(Get(SettingKeys.TimeZone));
    }

    public async Task EnsureDefaultsAsync(CancellationToken ct = default)
    {
        foreach (var f in SettingsCatalog.AllFields())
        {
            await _db.ExecuteAsync(@"IF NOT EXISTS (SELECT 1 FROM dbo.SystemSettings WHERE [Key] = @k)
                                     INSERT INTO dbo.SystemSettings ([Key], Category, Value, IsSecret, UpdatedBy) VALUES (@k, @c, @v, @s, N'System')",
                new { k = f.Key, c = SettingsCatalog.Category(f.Key), v = f.Type == FieldType.Secret ? null : f.Default, s = f.Type == FieldType.Secret }, null, ct);
        }
        await LoadAsync(ct);
    }

    public Task<bool> IsInitializedAsync()
    {
        if (_initialized) return Task.FromResult(true);
        lock (_initLock)
        {
            // Callers that arrive while a check is still running (e.g. at start-up on a slow database) share its result
            // instead of being told "not set up" and redirected to /setup.
            if (_initCheck is { } running && (!running.IsCompleted || DateTime.UtcNow - _initCheckedUtc < TimeSpan.FromSeconds(3))) return running;
            return _initCheck = CheckInitializedAsync();
        }
    }

    private async Task<bool> CheckInitializedAsync()
    {
        try
        {
            var n = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.StaffAccounts a JOIN dbo.Roles r ON r.RoleId = a.RoleId
                                                 WHERE r.IsSuperAdmin = 1 AND a.IsDeleted = 0 AND a.Status = N'Active'");
            _initialized = n > 0;
            return _initialized;
        }
        finally { _initCheckedUtc = DateTime.UtcNow; }
    }

    public void MarkInitialized() => _initialized = true;

    public async Task<Dictionary<string, string>> SavePageAsync(string pageKey, IDictionary<string, string?> form, string actor, int staffId, CancellationToken ct = default)
    {
        var page = SettingsCatalog.Page(pageKey) ?? throw new ArgumentException("Unknown settings page.");
        var errors = new Dictionary<string, string>();
        var changes = new List<(SettingField F, string? Old, string? New)>();
        foreach (var f in page.Sections.SelectMany(s => s.Fields))
        {
            form.TryGetValue(f.Key, out var raw);
            raw = raw?.Trim();
            if (f.Type == FieldType.Secret)
            {
                if (string.IsNullOrEmpty(raw)) continue; // empty = keep existing secret
                if (raw.Length > f.MaxLength) { errors[f.Key] = $"{f.Label} is too long."; continue; }
                changes.Add((f, HasSecret(f.Key) ? "(set)" : "(empty)", _protector.Protect(raw)));
                continue;
            }
            var (value, error) = Normalize(f, raw);
            if (error is not null) { errors[f.Key] = error; continue; }
            var old = Get(f.Key);
            if (!string.Equals(old, value, StringComparison.Ordinal)) changes.Add((f, old, value));
        }
        // Cross-field checks
        if (pageKey == "listings" && Val("listing.minImages") > Val("listing.maxImages")) errors["listing.minImages"] = "Minimum photos can't be more than the maximum.";
        if (pageKey == "deposits" && Val("deposit.min") > Val("deposit.max")) errors["deposit.min"] = "Minimum deposit can't be more than the maximum.";
        if (pageKey == "payouts" && Val("payout.min") > Val("payout.max")) errors["payout.min"] = "Minimum payout can't be more than the maximum.";
        if (pageKey == "payment-gateway")
        {
            var mode = Pick("payment.mode");
            var sk = form.TryGetValue("stripe.secretKey", out var skRaw) && !string.IsNullOrWhiteSpace(skRaw) ? skRaw.Trim() : GetSecret("stripe.secretKey");
            if (mode is "Test" or "Live" && string.IsNullOrEmpty(sk)) errors["stripe.secretKey"] = "Enter the Stripe secret key before switching to " + mode + ".";
            else if (mode == "Live" && sk is not null && !sk.StartsWith("sk_live_", StringComparison.Ordinal) && !sk.StartsWith("rk_live_", StringComparison.Ordinal)) errors["stripe.secretKey"] = "Live mode needs a live key (sk_live_…).";
            else if (mode == "Test" && sk is not null && !sk.StartsWith("sk_test_", StringComparison.Ordinal) && !sk.StartsWith("rk_test_", StringComparison.Ordinal)) errors["stripe.secretKey"] = "Test mode needs a test key (sk_test_…).";
            var wh = form.TryGetValue("stripe.webhookSecret", out var whRaw) && !string.IsNullOrWhiteSpace(whRaw) ? whRaw : GetSecret("stripe.webhookSecret");
            if (mode is "Test" or "Live" && string.IsNullOrEmpty(wh)) errors["stripe.webhookSecret"] = "Enter the webhook signing secret. Payments are only confirmed by verified webhooks.";
        }
        if (errors.Count > 0) return errors;

        if (changes.Count > 0)
        {
            await _db.InTransactionAsync(async tx =>
            {
                foreach (var (f, old, value) in changes)
                {
                    await _db.ExecuteAsync("UPDATE dbo.SystemSettings SET Value = @v, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE [Key] = @k",
                        new { k = f.Key, v = value, by = actor }, tx, ct);
                    var shownOld = f.Type == FieldType.Secret ? old : Trunc(old);
                    var shownNew = f.Type == FieldType.Secret ? "(updated)" : Trunc(value);
                    await _db.ExecuteAsync("INSERT INTO dbo.SettingHistory ([Key], OldValue, NewValue, ChangedBy) VALUES (@k, @o, @n, @by)",
                        new { k = f.Key, o = shownOld, n = shownNew, by = actor }, tx, ct);
                    await _db.ExecuteAsync(@"INSERT INTO dbo.AuditLogs (ActorType, ActorId, ActorName, Action, Module, RecordRef, OldValue, NewValue)
                                             VALUES (N'Admin', @id, @by, @a, N'Settings', @k, @o, @n)",
                        new { id = staffId, by = actor, a = "Changed setting: " + f.Label, k = f.Key, o = shownOld, n = shownNew }, tx, ct);
                }
            }, System.Data.IsolationLevel.ReadCommitted, ct);
            await LoadAsync(ct);
        }
        return errors;

        decimal Val(string key) => decimal.TryParse(Pick(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0;
        string Pick(string key) => changes.FirstOrDefault(c => c.F.Key == key).New ?? Get(key);
    }

    private static string? Trunc(string? s) => s is null ? null : s.Length > 300 ? s[..300] + "…" : s;

    /// <summary>Validates and normalises a posted value for its field type.</summary>
    public static (string? Value, string? Error) Normalize(SettingField f, string? raw)
    {
        switch (f.Type)
        {
            case FieldType.Bool:
                return (raw is "true" or "on" ? "true" : "false", null);
            case FieldType.Int:
                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return (null, $"Enter a whole number for {f.Label.ToLowerInvariant()}.");
                if (f.Min is { } mn && i < mn || f.Max is { } mx && i > mx) return (null, $"{f.Label} must be between {f.Min} and {f.Max}.");
                return (i.ToString(CultureInfo.InvariantCulture), null);
            case FieldType.Decimal:
                if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)) return (null, $"Enter a number for {f.Label.ToLowerInvariant()}.");
                if (f.Min is { } dmn && d < dmn || f.Max is { } dmx && d > dmx) return (null, $"{f.Label} must be between {f.Min} and {f.Max}.");
                return (Math.Round(d, 2).ToString(CultureInfo.InvariantCulture), null);
            case FieldType.Select:
                if (!SettingsCatalog.OptionsFor(f).Contains(raw)) return (null, $"Choose a valid option for {f.Label.ToLowerInvariant()}.");
                return (raw, null);
            case FieldType.Multi:
                var parts = (raw ?? "").Split(new[] { '|', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (f.Options is not null && parts.Any(p => !f.Options.Contains(p))) return (null, $"Invalid choice for {f.Label.ToLowerInvariant()}.");
                if (parts.Length == 0) return (null, $"Choose at least one option for {f.Label.ToLowerInvariant()}.");
                return (string.Join("|", parts.Distinct()), null);
            case FieldType.Email:
                if (string.IsNullOrEmpty(raw)) return f.Required ? (null, $"Enter {f.Label.ToLowerInvariant()}.") : ("", null);
                if (!Validation.IsEmail(raw)) return (null, $"Enter a valid email for {f.Label.ToLowerInvariant()}.");
                return (raw, null);
            case FieldType.Url:
                if (string.IsNullOrEmpty(raw)) return ("", null);
                if (!Uri.TryCreate(raw, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return (null, $"{f.Label} must be an https:// address.");
                return (raw, null);
            case FieldType.Color:
                if (raw is null || raw.Length != 7 || raw[0] != '#' || !raw[1..].All(Uri.IsHexDigit)) return (null, "Enter a colour like #0B4A3F.");
                return (raw.ToUpperInvariant(), null);
            default:
                if (string.IsNullOrEmpty(raw)) return f.Required ? (null, $"Enter {f.Label.ToLowerInvariant()}.") : ("", null);
                if (raw.Length > f.MaxLength) return (null, $"{f.Label} must be {f.MaxLength} characters or fewer.");
                return (raw.Replace("\r\n", "\n"), null);
        }
    }
}
