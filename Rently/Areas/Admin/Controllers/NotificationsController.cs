using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin;

[Route("admin/notifications")]
public sealed class NotificationsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    public NotificationsController(IDb db, IAuditService audit) { _db = db; _audit = audit; }

    public static readonly string[] Channels = { "Email", "SMS", "In-app" };
    public static readonly string[] Audiences = { "Customer", "Member", "Admin" };
    public static readonly (string Value, string Label)[] Languages = { ("en", "English"), ("ar", "Arabic") };
    /// <summary>Sample values for template previews, with money shown in the platform currency.</summary>
    public static Dictionary<string, string?> SampleFor(string currency) => Sample.ToDictionary(k => k.Key, k => k.Value?.Replace("{cur}", currency));
    public static readonly Dictionary<string, string?> Sample = new()
    {
        ["name"] = "Aisha", ["booking_ref"] = "BK-260123", ["item"] = "Sony A7 IV camera kit", ["pickup"] = "12 Nov 2026, 10:00", ["return"] = "15 Nov 2026, 18:00",
        ["amount"] = "{cur} 450.00", ["total"] = "{cur} 1,050.00", ["refund"] = "{cur} 420.00", ["reason"] = "Sample reason", ["link"] = "https://example.ae/link", ["site_name"] = "Rently",
        ["site_url"] = "https://example.ae", ["support_email"] = "hello@example.ae", ["code"] = "123456", ["payout_ref"] = "PO-1180", ["dispute_ref"] = "DS-1040", ["status"] = "Completed",
        ["reference"] = "FT2611120001", ["new_return"] = "16 Nov 2026, 18:00", ["type"] = "Damage", ["decision"] = "Deduct from deposit", ["released"] = "{cur} 300.00", ["deducted"] = "{cur} 200.00",
        ["from"] = "Khalid", ["preview"] = "Is it available this weekend?", ["rating"] = "5", ["headline"] = "Great camera", ["kind"] = "refund", ["applicant"] = "Omar", ["member"] = "Khalid", ["session"] = "cs_test_…", ["late_fee"] = "{cur} 40.00",
    };

    [HttpGet("")]
    [RequirePermission("Notifications.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Notification templates",
            Select = "SELECT t.TemplateId, t.EventKey, t.Channel, t.Audience, CASE t.Language WHEN N'ar' THEN N'Arabic' ELSE N'English' END AS LanguageName, t.Language, t.Name, t.Subject, t.Status, t.UpdatedUtc, t.UpdatedBy FROM dbo.NotificationTemplates t",
            Where = "t.IsDeleted = 0",
            Columns = new[]
            {
                new Col("Name", "Template", LinkFormat: "/admin/notifications/templates/{TemplateId}"), new Col("EventKey", "Event"), new Col("Channel", "Channel"), new Col("Audience", "Audience"), new Col("LanguageName", "Language"),
                new Col("Subject", "Subject / title", Sortable: false), new Col("Status", "Status", ColKind.Status), new Col("UpdatedUtc", "Updated", ColKind.DateTime), new Col("UpdatedBy", "By"),
            },
            SearchSql = new[] { "t.Name", "t.EventKey", "t.Subject", "t.Body" },
            Filters = new[] { new Filter("channel", "Channel", "t.Channel", Fin.Opts(Channels)), new Filter("audience", "Audience", "t.Audience", Fin.Opts(Audiences)), new Filter("language", "Language", "t.Language", new[] { ("en", "English"), ("ar", "Arabic") }) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("active", "Active", new[] { "Active" }), new StatusTab("draft", "Draft", new[] { "Draft" }) },
            DefaultSort = "x.EventKey ASC",
        };
        ViewData["Head"] = new PageHead("Notifications", "Email, SMS and in-app messages sent for each event. Only active templates are sent.",
            new[] { Fin.Home, new Crumb("Notifications") },
            Fin.Links(("New template", "/admin/notifications/templates/new", "primary"), ("Matrix", "/admin/notifications/matrix", "light"), ("Delivery log", "/admin/notifications/logs", "light"), ("My inbox", "/admin/notifications/inbox", "light")));
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search templates…", EmptyTitle = "No templates", EmptyIcon = "bell" };
        return ListPage(def, Fin.ListView, title: "Notification templates");
    }

    [HttpGet("templates/new")]
    [RequirePermission("Notifications.Create")]
    public IActionResult New() => View("~/Areas/Admin/Views/Notifications/Edit.cshtml", new Row { ["TemplateId"] = 0, ["Channel"] = "Email", ["Audience"] = "Customer", ["Language"] = "en", ["Status"] = "Draft" });

    [HttpGet("templates/{id:int}")]
    [RequirePermission("Notifications.View")]
    public async Task<IActionResult> Edit(int id)
    {
        var t = await _db.QuerySingleAsync("SELECT * FROM dbo.NotificationTemplates WHERE TemplateId = @id AND IsDeleted = 0", new { id });
        return t is null ? NotFound() : View("~/Areas/Admin/Views/Notifications/Edit.cshtml", t);
    }

    [HttpPost("templates/{id:int}")]
    [RequirePermission("Notifications.Edit")]
    public async Task<IActionResult> Save(int id, string? eventKey, string? channel, string? audience, string? name, string? subject, string? body, string? status, string? language)
    {
        language = language == "ar" ? "ar" : "en";
        eventKey = Validation.Clean(eventKey, 60); name = Validation.Clean(name, 120); subject = Validation.Clean(subject, 200); body = (body ?? "").Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(eventKey, "^[a-z0-9_.]{3,60}$")) ModelState.AddModelError("eventKey", "Event key uses lower-case letters, numbers, dots and underscores, e.g. booking.confirmed.");
        if (!Channels.Contains(channel)) ModelState.AddModelError("channel", "Choose a channel.");
        if (!Audiences.Contains(audience)) ModelState.AddModelError("audience", "Choose an audience.");
        if (name.Length < 3) ModelState.AddModelError("name", "Enter a template name.");
        if (channel == "Email" && subject.Length < 3) ModelState.AddModelError("subject", "Emails need a subject.");
        if (body.Length < 3) ModelState.AddModelError("body", "Write the message body.");
        if (body.Length > (channel == "SMS" ? 480 : 4000)) ModelState.AddModelError("body", channel == "SMS" ? "SMS messages must be 480 characters or fewer." : "The body must be 4,000 characters or fewer.");
        if (status is not ("Active" or "Draft")) status = "Draft";
        if (language == "ar" && audience == "Admin") ModelState.AddModelError("language", "Admin notifications are English only.");
        if (!ModelState.IsValid)
            return View("~/Areas/Admin/Views/Notifications/Edit.cshtml", new Row { ["TemplateId"] = id, ["EventKey"] = eventKey, ["Channel"] = channel, ["Audience"] = audience, ["Name"] = name, ["Subject"] = subject, ["Body"] = body, ["Status"] = status, ["Language"] = language });
        var by = User.DisplayName();
        if (id == 0)
        {
            if (!await Can("Notifications.Create")) return Forbid();
            id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, Status, UpdatedBy) OUTPUT INSERTED.TemplateId
                VALUES (@eventKey, @channel, @audience, @language, @name, @subject, @body, @status, @by)", new { eventKey, channel, audience, language, name, subject, body, status, by });
            await _audit.LogAsync("Created notification template", "Notifications", "T-" + id, null, $"{eventKey} / {channel} / {audience} / {language}");
        }
        else
        {
            var old = await _db.QuerySingleAsync("SELECT Subject, Body, Status FROM dbo.NotificationTemplates WHERE TemplateId = @id AND IsDeleted = 0", new { id });
            if (old is null) return NotFound();
            await _db.ExecuteAsync(@"UPDATE dbo.NotificationTemplates SET EventKey = @eventKey, Channel = @channel, Audience = @audience, Language = @language, Name = @name, Subject = @subject, Body = @body, Status = @status,
                UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE TemplateId = @id", new { id, eventKey, channel, audience, language, name, subject, body, status, by });
            await _audit.LogAsync("Edited notification template", "Notifications", "T-" + id, $"{old.Str("Status")}: {old.Str("Subject")}", $"{status}: {subject}");
        }
        Flash("Template saved.");
        return LocalRedirect($"/admin/notifications/templates/{id}");
    }

    [HttpPost("templates/{id:int}/delete")]
    [RequirePermission("Notifications.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.NotificationTemplates SET IsDeleted = 1, Status = N'Draft', UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE TemplateId = @id AND IsDeleted = 0", new { id, by = User.DisplayName() });
        if (n > 0) { await _audit.LogAsync("Deleted notification template", "Notifications", "T-" + id); Flash("Template deleted. That event will no longer send on this channel."); }
        return LocalRedirect("/admin/notifications");
    }

    [HttpGet("matrix")]
    [RequirePermission("Notifications.View")]
    public async Task<IActionResult> Matrix()
    {
        var rows = await _db.QueryAsync("SELECT TemplateId, EventKey, Channel, Audience, Language, Name, Status FROM dbo.NotificationTemplates WHERE IsDeleted = 0 ORDER BY EventKey, Audience, Channel, Language");
        ViewData["CanEdit"] = await Can("Notifications.Edit");
        return View("~/Areas/Admin/Views/Notifications/Matrix.cshtml", rows);
    }

    [HttpPost("templates/{id:int}/toggle")]
    [RequirePermission("Notifications.Edit")]
    public async Task<IActionResult> Toggle(int id, string? returnUrl)
    {
        var t = await _db.QuerySingleAsync("SELECT EventKey, Status FROM dbo.NotificationTemplates WHERE TemplateId = @id AND IsDeleted = 0", new { id });
        if (t is null) return NotFound();
        var next = t.Str("Status") == "Active" ? "Draft" : "Active";
        await _db.ExecuteAsync("UPDATE dbo.NotificationTemplates SET Status = @next, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE TemplateId = @id", new { id, next, by = User.DisplayName() });
        await _audit.LogAsync("Toggled notification template", "Notifications", "T-" + id, t.Str("Status"), next);
        Flash(next == "Active" ? "Message turned on." : "Message turned off.");
        return LocalRedirect(HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl! : "/admin/notifications/matrix");
    }

    [HttpPost("templates/{id:int}/test")]
    [RequirePermission("Notifications.Edit")]
    public async Task<IActionResult> TestTemplate(int id, string? to, [FromServices] IEmailSender email, [FromServices] ISmsSender sms, [FromServices] ISettingsService s)
    {
        var t = await _db.QuerySingleAsync("SELECT Channel, Subject, Body FROM dbo.NotificationTemplates WHERE TemplateId = @id AND IsDeleted = 0", new { id });
        if (t is null) return NotFound();
        var back = $"/admin/notifications/templates/{id}";
        to = (to ?? "").Trim();
        var channel = t.Str("Channel");
        var sample = SampleFor(s.Get(SettingKeys.Currency));
        var bodyText = TemplateText.Render(t.Str("Body"), sample);
        var subject = TemplateText.Render(t.Str("Subject"), sample);
        try
        {
            if (channel == "In-app") { FlashError("In-app templates can't be sent as a test. Use Email or SMS."); return LocalRedirect(back); }
            if (channel == "SMS")
            {
                if (!Validation.IsPhone(to)) { FlashError("Enter a valid mobile number."); return LocalRedirect(back); }
                await sms.SendAsync(Validation.NormalizePhone(to, CountryProfiles.For(s.Get(SettingKeys.OperatingCountry)).DialCode), bodyText, HttpContext.RequestAborted);
            }
            else
            {
                if (!Validation.IsEmail(to)) { FlashError("Enter a valid email address."); return LocalRedirect(back); }
                await email.SendAsync(to, subject.Length > 0 ? subject : $"{s.Get(SettingKeys.SiteName)} test", bodyText, HttpContext.RequestAborted);
            }
            await _audit.LogAsync("Sent template test", "Notifications", "T-" + id, null, to);
            Flash($"Test sent to {to} (sample data).");
        }
        catch (Exception ex) when (ex is System.Net.Mail.SmtpException or HttpRequestException or InvalidOperationException or IOException or TaskCanceledException or FormatException)
        {
            FlashError("Couldn't send: " + ex.Message);
        }
        return LocalRedirect(back);
    }

    [HttpGet("logs")]
    [RequirePermission("Notifications.View")]
    public async Task<IActionResult> Logs()
    {
        var def = new ListDef
        {
            Name = "Delivery log",
            Select = "SELECT d.DeliveryId, d.Channel, d.EventKey, d.Recipient, d.Audience, d.Subject, d.Status, d.Attempts, d.LastError, d.CreatedUtc, d.SentUtc FROM dbo.NotificationDeliveryLogs d",
            Columns = new[]
            {
                new Col("CreatedUtc", "Queued", ColKind.DateTime), new Col("Channel", "Channel"), new Col("EventKey", "Event"), new Col("Recipient", "Recipient"), new Col("Subject", "Subject", Sortable: false),
                new Col("Status", "Status", ColKind.Status), new Col("Attempts", "Attempts", ColKind.Number), new Col("LastError", "Last error", Sortable: false), new Col("SentUtc", "Sent", ColKind.DateTime),
            },
            SearchSql = new[] { "d.Recipient", "d.EventKey", "d.Subject" },
            Filters = new[] { new Filter("channel", "Channel", "d.Channel", Fin.Opts("Email", "SMS")) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("queued", "Queued", new[] { "Queued" }), new StatusTab("sent", "Sent", new[] { "Sent" }),
                new StatusTab("failed", "Failed", new[] { "Failed" }), new StatusTab("skipped", "Skipped", new[] { "Skipped" }) },
            DateSql = "d.CreatedUtc",
            DefaultSort = "x.CreatedUtc DESC",
        };
        ViewData["Head"] = new PageHead("Delivery log", "Every email and SMS Rently tries to send. Failed messages are retried up to 5 times automatically.",
            new[] { Fin.Home, new Crumb("Notifications", "/admin/notifications"), new Crumb("Delivery log") });
        var canEdit = await Can("Notifications.Edit");
        ViewData["Table"] = new TableOptions
        {
            SearchPlaceholder = "Search recipient or event…", EmptyTitle = "Nothing sent yet", EmptyIcon = "envelope",
            Actions = canEdit ? r => r.Str("Status") is "Failed" or "Skipped" ? Fin.PostButton(HttpContext, $"/admin/notifications/logs/{r.Long("DeliveryId")}/retry", "Retry") : Microsoft.AspNetCore.Html.HtmlString.Empty : null,
        };
        return await ListPage(def, Fin.ListView, title: "Delivery log");
    }

    [HttpPost("logs/{id:long}/retry")]
    [RequirePermission("Notifications.Edit")]
    public async Task<IActionResult> Retry(long id)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.NotificationDeliveryLogs SET Status = N'Queued', NextAttemptUtc = SYSUTCDATETIME(), Attempts = 0 WHERE DeliveryId = @id AND Status IN (N'Failed', N'Skipped')", new { id });
        if (n > 0) { await _audit.LogAsync("Re-queued notification", "Notifications", "D-" + id, "Failed", "Queued"); Flash("Message queued again. It will be sent within a minute."); }
        return LocalRedirect("/admin/notifications/logs?status=queued");
    }

    [HttpGet("inbox")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> Inbox()
    {
        var rows = await _db.QueryAsync("SELECT TOP 200 NotificationId, Title, Body, Link, IsRead, CreatedUtc FROM dbo.Notifications WHERE StaffId = @sid AND IsDeleted = 0 ORDER BY NotificationId DESC", new { sid = StaffId });
        return View("~/Areas/Admin/Views/Notifications/Inbox.cshtml", rows);
    }

    [HttpPost("inbox/read")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> MarkRead(long? id, [FromServices] ICommunityService community)
    {
        await community.MarkNotificationsReadAsync(null, StaffId, id);
        if (id is { } nid)
        {
            var link = await _db.ScalarAsync<string>("SELECT Link FROM dbo.Notifications WHERE NotificationId = @nid AND StaffId = @sid", new { nid, sid = StaffId });
            if (HtmlSanitizer.IsLocalUrl(link)) return LocalRedirect(link!);
        }
        return LocalRedirect("/admin/notifications/inbox");
    }

    /// <summary>Sends a test email or SMS directly (bypassing the queue) so configuration errors show immediately.</summary>
    [HttpPost("test")]
    [RequirePermission("Notifications.Edit")]
    public async Task<IActionResult> Test(string? channel, string? to, string? returnUrl, [FromServices] IEmailSender email, [FromServices] ISmsSender sms, [FromServices] ISettingsService s)
    {
        var back = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl! : "/admin/notifications";
        to = (to ?? "").Trim();
        try
        {
            if (channel == "SMS")
            {
                if (!Validation.IsPhone(to)) { FlashError("Enter a valid mobile number."); return LocalRedirect(back); }
                await sms.SendAsync(Validation.NormalizePhone(to, CountryProfiles.For(s.Get(SettingKeys.OperatingCountry)).DialCode), $"{s.Get(SettingKeys.SiteName)} test SMS sent at {DateTime.UtcNow:HH:mm} UTC.", HttpContext.RequestAborted);
            }
            else
            {
                if (!Validation.IsEmail(to)) { FlashError("Enter a valid email address."); return LocalRedirect(back); }
                await email.SendAsync(to, $"{s.Get(SettingKeys.SiteName)} test email", $"This is a test email from {s.Get(SettingKeys.SiteName)}.\nIf you received it, SMTP is configured correctly.\n\nSent by {User.DisplayName()}.", HttpContext.RequestAborted);
            }
            await _audit.LogAsync($"Sent test {(channel == "SMS" ? "SMS" : "email")}", "Notifications", null, null, to);
            Flash($"Test {(channel == "SMS" ? "SMS" : "email")} sent to {to}.");
        }
        catch (Exception ex) when (ex is System.Net.Mail.SmtpException or HttpRequestException or InvalidOperationException or IOException or TaskCanceledException or FormatException)
        {
            await _audit.LogAsync($"Test {(channel == "SMS" ? "SMS" : "email")} failed", "Notifications", null, null, ex.Message, "Failure");
            FlashError("Sending failed: " + ex.Message);
        }
        return LocalRedirect(back);
    }
}
