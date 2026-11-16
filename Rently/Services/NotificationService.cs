using System.Net;
using System.Net.Mail;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public interface INotificationService
{
    /// <summary>Notifies a customer/member: in-app always, plus email/SMS when a template exists and preferences allow.</summary>
    Task NotifyUserAsync(int userId, string eventKey, string audience, IDictionary<string, string?> data, string? link = null, DbTx? tx = null);
    /// <summary>Notifies all active staff in-app and emails the configured admin recipients.</summary>
    Task NotifyAdminsAsync(string eventKey, IDictionary<string, string?> data, string? link = null, DbTx? tx = null);
    /// <summary>Queues a direct email (verification, password reset) regardless of preferences.</summary>
    Task QueueEmailAsync(string to, string eventKey, string audience, IDictionary<string, string?> data, DbTx? tx = null, string? lang = null);
    Task QueueSmsAsync(string to, string eventKey, string audience, IDictionary<string, string?> data, DbTx? tx = null, string? lang = null);
    Task<int> DispatchPendingAsync(CancellationToken ct);
}

public static partial class TemplateText
{
    [GeneratedRegex(@"\{\{\s*([a-zA-Z0-9_]+)\s*\}\}")]
    private static partial Regex Placeholder();
    /// <summary>Replaces {{key}} placeholders. Output is plain text; unknown placeholders become empty.</summary>
    public static string Render(string template, IDictionary<string, string?> data) =>
        Placeholder().Replace(template, m => data.TryGetValue(m.Groups[1].Value, out var v) ? v ?? "" : "");
}

public sealed class NotificationService : INotificationService
{
    private readonly IDb _db;
    private readonly ISettingsService _settings;
    private readonly IEmailSender _email;
    private readonly ISmsSender _sms;
    private readonly ILogger<NotificationService> _log;
    private readonly IConfiguration _cfg;

    public NotificationService(IDb db, ISettingsService settings, IEmailSender email, ISmsSender sms, ILogger<NotificationService> log, IConfiguration cfg)
    { _db = db; _settings = settings; _email = email; _sms = sms; _log = log; _cfg = cfg; }

    private Dictionary<string, string?> WithGlobals(IDictionary<string, string?> data)
    {
        var d = new Dictionary<string, string?>(data, StringComparer.OrdinalIgnoreCase)
        {
            ["site_name"] = _settings.Get(SettingKeys.SiteName),
            ["support_email"] = _settings.Get(SettingKeys.SupportEmail),
            ["site_url"] = (_cfg["Rently:PublicBaseUrl"] ?? "").TrimEnd('/'),
        };
        return d;
    }

    /// <summary>
    /// Values such as dates are formatted in the language of whoever triggered the event (an Arabic renter's booking
    /// formats "12 نوفمبر 2026"). Rewrite month names to the recipient's language so one message never mixes languages.
    /// </summary>
    private Dictionary<string, string?> ForLanguage(IDictionary<string, string?> data, string lang)
    {
        var full = _settings.Get(SettingKeys.DateFormat).Contains("MMMM", StringComparison.Ordinal);
        var en = full ? System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.MonthNames : System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames;
        var arf = Loc.Arabic.DateTimeFormat;
        var (from, to) = lang == "ar" ? (en, full ? arf.MonthNames : arf.AbbreviatedMonthNames) : (arf.MonthGenitiveNames, en);
        var alt = lang == "ar" ? Array.Empty<string>() : arf.MonthNames.Concat(arf.AbbreviatedMonthNames).ToArray();
        var d = new Dictionary<string, string?>(data, StringComparer.OrdinalIgnoreCase);
        foreach (var k in d.Keys.ToList())
        {
            var v = d[k];
            if (string.IsNullOrEmpty(v) || !v.Any(char.IsDigit)) continue;
            for (var i = 0; i < 12; i++)
            {
                foreach (var name in new[] { from[i] }.Concat(alt.Length == 26 ? new[] { alt[i], alt[13 + i] } : Array.Empty<string>()).Where(n => !string.IsNullOrEmpty(n)).Distinct())
                    v = Regex.Replace(v, @"(?<=\d\s)" + Regex.Escape(name) + @"(?=\s\d{4})", to[i]);
            }
            d[k] = v;
        }
        return d;
    }

    /// <summary>Template in the requested language (customers/members can choose Arabic), falling back to English. Admin templates are English.</summary>
    private async Task<Row?> Template(string eventKey, string channel, string audience, DbTx? tx, string? lang = null)
    {
        lang = audience == "Admin" ? "en" : lang ?? (Loc.IsArabic ? "ar" : "en");
        return await _db.QuerySingleAsync(@"SELECT TOP 1 Subject, Body FROM dbo.NotificationTemplates
                                     WHERE EventKey = @eventKey AND Channel = @channel AND Audience = @audience AND Status = N'Active' AND IsDeleted = 0
                                     ORDER BY CASE WHEN Language = @lang THEN 0 ELSE 1 END, CASE WHEN Language = N'en' THEN 0 ELSE 1 END",
            new { eventKey, channel, audience, lang }, tx);
    }

    public async Task NotifyUserAsync(int userId, string eventKey, string audience, IDictionary<string, string?> data, string? link = null, DbTx? tx = null)
    {
        var user = await _db.QuerySingleAsync("SELECT FullName, Email, Mobile, EmailVerified, MobileVerified, PreferredLanguage FROM dbo.Users WHERE UserId = @userId", new { userId }, tx);
        if (user is null) return;
        var lang = user.Str("PreferredLanguage") == "ar" ? "ar" : "en";
        var d = ForLanguage(WithGlobals(data), lang);
        d.TryAdd("name", user.Str("FullName").Split(' ')[0]);
        var pref = await _db.QuerySingleAsync("SELECT Email, Sms, InApp FROM dbo.NotificationPreferences WHERE UserId = @userId AND EventKey = @eventKey", new { userId, eventKey }, tx);
        var inApp = await Template(eventKey, "In-app", audience, tx, lang);
        if (pref is null || pref.Bool("InApp"))
        {
            var title = inApp is not null ? TemplateText.Render(inApp.Str("Subject").Length > 0 ? inApp.Str("Subject") : inApp.Str("Body"), d) : eventKey.Replace('.', ' ');
            var body = inApp is not null ? TemplateText.Render(inApp.Str("Body"), d) : "";
            await _db.ExecuteAsync(@"INSERT INTO dbo.Notifications (UserId, Audience, EventKey, Title, Body, Link) VALUES (@userId, @audience, @eventKey, @title, @body, @link)",
                new { userId, audience, eventKey, title = Cut(title, 200), body = Cut(body, 2000), link }, tx);
        }
        if (pref is null || pref.Bool("Email")) await QueueEmailAsync(user.Str("Email"), eventKey, audience, d, tx, lang);
        if ((pref is null || pref.Bool("Sms")) && user.Bool("MobileVerified")) await QueueSmsAsync(user.Str("Mobile"), eventKey, audience, d, tx, lang);
    }

    public async Task NotifyAdminsAsync(string eventKey, IDictionary<string, string?> data, string? link = null, DbTx? tx = null)
    {
        var d = ForLanguage(WithGlobals(data), "en");
        var t = await Template(eventKey, "In-app", "Admin", tx);
        var title = t is not null ? TemplateText.Render(t.Str("Subject").Length > 0 ? t.Str("Subject") : t.Str("Body"), d) : eventKey;
        var body = t is not null ? TemplateText.Render(t.Str("Body"), d) : "";
        await _db.ExecuteAsync(@"INSERT INTO dbo.Notifications (StaffId, Audience, EventKey, Title, Body, Link)
                                 SELECT StaffId, N'Admin', @eventKey, @title, @body, @link FROM dbo.StaffAccounts WHERE Status = N'Active' AND IsDeleted = 0",
            new { eventKey, title = Cut(title, 200), body = Cut(body, 2000), link }, tx);
        foreach (var to in _settings.Get(SettingKeys.AdminEmails).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Validation.IsEmail))
            await QueueEmailAsync(to, eventKey, "Admin", d, tx);
    }

    public async Task QueueEmailAsync(string to, string eventKey, string audience, IDictionary<string, string?> data, DbTx? tx = null, string? lang = null)
    {
        var t = await Template(eventKey, "Email", audience, tx, lang);
        if (t is null) return;
        var d = ForLanguage(data.ContainsKey("site_name") ? data : WithGlobals(data), audience == "Admin" ? "en" : lang ?? (Loc.IsArabic ? "ar" : "en"));
        var body = TemplateText.Render(t.Str("Body"), d) + "\n\n—\n" + _settings.Get(SettingKeys.EmailFooter);
        await _db.ExecuteAsync(@"INSERT INTO dbo.NotificationDeliveryLogs (Channel, EventKey, Recipient, Audience, Subject, Body, Status)
                                 VALUES (N'Email', @eventKey, @to, @audience, @subject, @body, N'Queued')",
            new { eventKey, to, audience, subject = Cut(TemplateText.Render(t.Str("Subject"), d), 200), body = Cut(body, 4000) }, tx);
    }

    public async Task QueueSmsAsync(string to, string eventKey, string audience, IDictionary<string, string?> data, DbTx? tx = null, string? lang = null)
    {
        var t = await Template(eventKey, "SMS", audience, tx, lang);
        if (t is null) return;
        var d = ForLanguage(data.ContainsKey("site_name") ? data : WithGlobals(data), audience == "Admin" ? "en" : lang ?? (Loc.IsArabic ? "ar" : "en"));
        await _db.ExecuteAsync(@"INSERT INTO dbo.NotificationDeliveryLogs (Channel, EventKey, Recipient, Audience, Body, Status)
                                 VALUES (N'SMS', @eventKey, @to, @audience, @body, N'Queued')",
            new { eventKey, to, audience, body = Cut(TemplateText.Render(t.Str("Body"), d), 480) }, tx);
    }

    public async Task<int> DispatchPendingAsync(CancellationToken ct)
    {
        var rows = await _db.QueryAsync(@"SELECT TOP 50 DeliveryId, Channel, Recipient, Subject, Body, Attempts FROM dbo.NotificationDeliveryLogs
                                          WHERE Status = N'Queued' AND NextAttemptUtc <= SYSUTCDATETIME() ORDER BY DeliveryId", null, null, ct);
        var sent = 0;
        foreach (var r in rows)
        {
            var id = r.Long("DeliveryId");
            var channel = r.Str("Channel");
            try
            {
                if (channel == "Email")
                {
                    if (!_settings.GetBool(SettingKeys.SmtpEnabled)) { await Mark(id, "Skipped", "Email sending is turned off in settings."); continue; }
                    await _email.SendAsync(r.Str("Recipient"), r.Str("Subject"), r.Str("Body"), ct);
                }
                else
                {
                    if (!_settings.GetBool(SettingKeys.SmsEnabled)) { await Mark(id, "Skipped", "SMS sending is turned off in settings."); continue; }
                    var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _settings.Zone).Hour;
                    int qs = _settings.GetInt(SettingKeys.SmsQuietStart, 22), qe = _settings.GetInt(SettingKeys.SmsQuietEnd, 8);
                    var quiet = qs > qe ? local >= qs || local < qe : local >= qs && local < qe;
                    if (quiet)
                    {
                        var hoursToEnd = (qe - local + 24) % 24;
                        await _db.ExecuteAsync("UPDATE dbo.NotificationDeliveryLogs SET NextAttemptUtc = DATEADD(HOUR, @h, SYSUTCDATETIME()) WHERE DeliveryId = @id", new { id, h = Math.Max(1, hoursToEnd) }, null, ct);
                        continue;
                    }
                    var today = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.NotificationDeliveryLogs WHERE Channel = N'SMS' AND Status = N'Sent' AND SentUtc >= CAST(SYSUTCDATETIME() AS date)", null, null, ct);
                    if (today >= _settings.GetInt(SettingKeys.SmsDailyLimit, 2000)) { await _db.ExecuteAsync("UPDATE dbo.NotificationDeliveryLogs SET NextAttemptUtc = DATEADD(HOUR, 1, SYSUTCDATETIME()) WHERE DeliveryId = @id", new { id }, null, ct); continue; }
                    await _sms.SendAsync(r.Str("Recipient"), r.Str("Body"), ct);
                }
                await _db.ExecuteAsync("UPDATE dbo.NotificationDeliveryLogs SET Status = N'Sent', SentUtc = SYSUTCDATETIME(), Attempts = Attempts + 1, LastError = NULL WHERE DeliveryId = @id", new { id }, null, ct);
                sent++;
            }
            catch (Exception ex) when (ex is SmtpException or HttpRequestException or InvalidOperationException or IOException or TaskCanceledException)
            {
                var attempts = r.Int("Attempts") + 1;
                _log.LogWarning(ex, "Delivery {Id} via {Channel} failed (attempt {Attempt})", id, channel, attempts);
                await _db.ExecuteAsync(@"UPDATE dbo.NotificationDeliveryLogs SET Attempts = @attempts, LastError = @err,
                                         Status = CASE WHEN @attempts >= 5 THEN N'Failed' ELSE N'Queued' END,
                                         NextAttemptUtc = DATEADD(MINUTE, @delay, SYSUTCDATETIME()) WHERE DeliveryId = @id",
                    new { id, attempts, err = Cut(ex.Message, 400), delay = attempts * attempts * 2 }, null, ct);
            }
        }
        return sent;

        Task Mark(long id, string status, string note) =>
            _db.ExecuteAsync("UPDATE dbo.NotificationDeliveryLogs SET Status = @status, LastError = @note WHERE DeliveryId = @id", new { id, status, note }, null, ct);
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;
}

public interface IEmailSender { Task SendAsync(string to, string subject, string body, CancellationToken ct); }
public interface ISmsSender { Task SendAsync(string to, string text, CancellationToken ct); }

/// <summary>Plain-text email over SMTP with settings from the database (password decrypted only at send time).</summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly ISettingsService _s;
    public SmtpEmailSender(ISettingsService s) { _s = s; }

    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var host = _s.Get(SettingKeys.SmtpHost);
        if (string.IsNullOrWhiteSpace(host)) throw new InvalidOperationException("SMTP host is not configured.");
        using var msg = new MailMessage(new MailAddress(_s.Get(SettingKeys.SmtpFromEmail), _s.Get(SettingKeys.SmtpFromName)), new MailAddress(to))
        {
            Subject = subject.Replace('\r', ' ').Replace('\n', ' '),
            Body = body,
            IsBodyHtml = false,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
        };
        var reply = _s.Get(SettingKeys.SupportEmail);
        if (Validation.IsEmail(reply)) msg.ReplyToList.Add(reply);
        using var client = new SmtpClient(host, _s.GetInt(SettingKeys.SmtpPort, 587)) { EnableSsl = _s.GetBool(SettingKeys.SmtpSsl, true), DeliveryMethod = SmtpDeliveryMethod.Network, Timeout = 20000 };
        var user = _s.Get(SettingKeys.SmtpUsername);
        if (!string.IsNullOrEmpty(user)) client.Credentials = new NetworkCredential(user, _s.GetSecret(SettingKeys.SmtpPassword) ?? "");
        await client.SendMailAsync(msg, ct);
    }
}

/// <summary>Generic JSON HTTP SMS gateway: POST {to, from, text} with a bearer API key.</summary>
public sealed class HttpSmsSender : ISmsSender
{
    private readonly ISettingsService _s;
    private readonly IHttpClientFactory _f;
    public HttpSmsSender(ISettingsService s, IHttpClientFactory f) { _s = s; _f = f; }

    public async Task SendAsync(string to, string text, CancellationToken ct)
    {
        var endpoint = _s.Get(SettingKeys.SmsEndpoint);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("SMS endpoint is not configured.");
        var client = _f.CreateClient("sms");
        using var req = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { to, from = _s.Get(SettingKeys.SmsSenderId), text }), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _s.GetSecret(SettingKeys.SmsApiKey) ?? "");
        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"SMS gateway returned {(int)res.StatusCode}.");
    }
}
