using System.Security;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

[AllowAnonymous]
public sealed class PagesController : AppController
{
    public static readonly string[] Topics = { "Booking question", "Payment or refund", "Becoming a member", "Report a problem", "Partnership", "Other" };

    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly INotificationService _notify;
    private readonly IConfiguration _cfg;
    public PagesController(IDb db, ISettingsService s, INotificationService notify, IConfiguration cfg) { _db = db; _s = s; _notify = notify; _cfg = cfg; }

    [HttpGet("/p/{slug}")]
    public async Task<IActionResult> Page(string slug)
    {
        if (slug.Length > 80) return NotFound();
        var p = await _db.QuerySingleAsync(@"SELECT Slug, Title, Intro, Body, TitleAr, IntroAr, BodyAr, MetaTitle, MetaDescription, FooterColumn, UpdatedUtc FROM dbo.WebsitePages
                                             WHERE Slug = @slug AND IsDeleted = 0 AND (Status = N'Published' OR (Status = N'Scheduled' AND PublishAtUtc <= SYSUTCDATETIME()))", new { slug });
        if (p is null) return NotFound();
        var ar = Loc.IsArabic && p.Str("TitleAr").Length > 0;
        ViewData["Title"] = ar ? p.Str("TitleAr") : p.StrOrNull("MetaTitle")?.Replace(" | Rently", "") ?? p.Str("Title");
        ViewData["Description"] = ar ? Loc.Current.Pick(p, "Intro") : p.StrOrNull("MetaDescription") ?? p.StrOrNull("Intro");
        ViewData["Related"] = await _db.QueryAsync("SELECT Slug, Title, TitleAr FROM dbo.WebsitePages WHERE IsDeleted = 0 AND Status = N'Published' AND FooterColumn = @col AND Slug <> @slug ORDER BY Title",
            new { col = p.Str("FooterColumn"), slug });
        return View(p);
    }

    [HttpGet("/help")]
    public async Task<IActionResult> Help(string? q)
    {
        q = Validation.Clean(q, 100);
        var args = new Dictionary<string, object?>();
        var sql = "SELECT Category, Question, Answer, QuestionAr, AnswerAr FROM dbo.Faq WHERE IsDeleted = 0 AND Status = N'Published'";
        if (q.Length > 0)
        {
            args["q"] = "%" + q.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
            sql += " AND (Question LIKE @q OR Answer LIKE @q OR QuestionAr LIKE @q OR AnswerAr LIKE @q)";
        }
        ViewData["Title"] = "Help centre";
        ViewData["Q"] = q;
        ViewData["Intro"] = await _db.QuerySingleAsync("SELECT Intro, Body, IntroAr, BodyAr FROM dbo.WebsitePages WHERE Slug = N'help-centre' AND Status = N'Published' AND IsDeleted = 0");
        return View(await _db.QueryAsync(sql + " ORDER BY Category, SortOrder", args));
    }

    [HttpGet("/contact")]
    public IActionResult Contact()
    {
        ViewData["Title"] = "Contact us";
        var input = new ContactInput();
        if (User.IsUser()) { input.Name = User.DisplayName(); input.Email = User.Email(); }
        return View(input);
    }

    [HttpPost("/contact"), EnableRateLimiting("write")]
    public async Task<IActionResult> Contact(ContactInput m)
    {
        ViewData["Title"] = "Contact us";
        m.Name = Validation.Clean(m.Name, 120); m.Email = Validation.Clean(m.Email, 256); m.Body = Validation.Clean(m.Body, 2000);
        m.Mobile = Validation.Clean(m.Mobile, 30); m.BookingRef = Validation.Clean(m.BookingRef, 20).ToUpperInvariant();
        if (m.Name.Length < 2) ModelState.AddModelError(nameof(m.Name), "Enter your name.");
        if (!Validation.IsEmail(m.Email)) ModelState.AddModelError(nameof(m.Email), "Enter a valid email address.");
        if (m.Mobile.Length > 0 && !Validation.IsPhone(m.Mobile)) ModelState.AddModelError(nameof(m.Mobile), "Enter a valid mobile number or leave it empty.");
        if (!Topics.Contains(m.Topic)) ModelState.AddModelError(nameof(m.Topic), "Choose a topic.");
        if (m.BookingRef.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(m.BookingRef, "^BK-[0-9]{1,10}$")) ModelState.AddModelError(nameof(m.BookingRef), "Booking references look like BK-260123.");
        if (m.Body.Length < 10) ModelState.AddModelError(nameof(m.Body), "Write at least 10 characters.");
        if (!ModelState.IsValid) return View(m);
        var id = await _db.ScalarAsync<int>(@"INSERT INTO dbo.ContactMessages (Name, Email, Mobile, Topic, BookingRef, Body) OUTPUT INSERTED.MessageId
                                              VALUES (@Name, @Email, @mobile, @Topic, @bref, @Body)",
            new { m.Name, m.Email, mobile = m.Mobile.Length > 0 ? m.Mobile : null, m.Topic, bref = m.BookingRef.Length > 0 ? m.BookingRef : null, m.Body });
        await _notify.NotifyAdminsAsync("contact.received", new Dictionary<string, string?> { ["name"] = m.Name, ["topic"] = m.Topic }, "/admin/cases");
        Flash(Loc.Current.F("Thanks, {0}. We've received your message (ref C-{1}) and will reply to {2}.", m.Name.Split(' ')[0], id, m.Email));
        return LocalRedirect("/contact");
    }

    [HttpGet("/become-a-member")]
    public async Task<IActionResult> BecomeMember()
    {
        ViewData["Title"] = "Become a member";
        ViewData["Policy"] = await _db.QuerySingleAsync("SELECT Intro, IntroAr FROM dbo.WebsitePages WHERE Slug = N'member-listing-policy' AND Status = N'Published' AND IsDeleted = 0");
        return View();
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        if (!_s.GetBool(SettingKeys.SeoSitemap, true)) return NotFound();
        var b = (_cfg["Rently:PublicBaseUrl"] ?? "").TrimEnd('/');
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        void U(string path, DateTime? mod = null) =>
            sb.Append("<url><loc>").Append(SecurityElement.Escape(b + path)).Append("</loc>")
              .Append(mod is { } m ? "<lastmod>" + m.ToString("yyyy-MM-dd") + "</lastmod>" : "").Append("</url>\n");
        foreach (var p in new[] { "/", "/browse", "/categories", "/help", "/contact", "/become-a-member" }) U(p);
        foreach (var r in await _db.QueryAsync("SELECT Slug, UpdatedUtc FROM dbo.WebsitePages WHERE IsDeleted = 0 AND Status = N'Published'")) U("/p/" + Uri.EscapeDataString(r.Str("Slug")), r.Date("UpdatedUtc"));
        foreach (var r in await _db.QueryAsync("SELECT Slug FROM dbo.Categories WHERE IsDeleted = 0 AND Status = N'Active'")) U("/c/" + Uri.EscapeDataString(r.Str("Slug")));
        foreach (var r in await _db.QueryAsync("SELECT TOP 45000 l.ListingId, COALESCE(l.UpdatedUtc, l.CreatedUtc) AS M FROM dbo.Listings l LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId WHERE" + CatalogQuery.Visible))
            U("/item/" + r.Int("ListingId"), r.Date("M"));
        sb.Append("</urlset>");
        return Content(sb.ToString(), "application/xml", Encoding.UTF8);
    }

    [HttpGet("/robots.txt")]
    public IActionResult Robots()
    {
        var text = _s.Get(SettingKeys.SeoRobots).Replace("\r\n", "\n").TrimEnd();
        if (_s.GetBool(SettingKeys.SeoSitemap, true)) text += "\n\nSitemap: " + (_cfg["Rently:PublicBaseUrl"] ?? "").TrimEnd('/') + "/sitemap.xml";
        return Content(text + "\n", "text/plain", Encoding.UTF8);
    }
}
