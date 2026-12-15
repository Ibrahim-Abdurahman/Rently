using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using Rently.Data;

namespace Rently.Areas.Member;

public sealed class SpecRow { public string? Name { get; set; } public string? Value { get; set; } }
public sealed class ChargeRow { public string? Name { get; set; } public decimal? Amount { get; set; } public string? Basis { get; set; } }

/// <summary>Posted listing form (create and edit).</summary>
public sealed class ListingForm
{
    public int ListingId { get; set; }
    public string? Name { get; set; }
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public int CategoryId { get; set; }
    public int? SubcategoryId { get; set; }
    public string? Condition { get; set; }
    public string? Description { get; set; }
    public decimal? DailyPrice { get; set; }
    public decimal? WeeklyPrice { get; set; }
    public decimal? MonthlyPrice { get; set; }
    public decimal? Discount3Days { get; set; }
    public decimal? Discount7Days { get; set; }
    public decimal? Discount28Days { get; set; }
    public decimal? Deposit { get; set; }
    public decimal? ReplacementValue { get; set; }
    public int MinDays { get; set; } = 1;
    public int MaxDays { get; set; } = 30;
    public int MinNoticeHours { get; set; } = 12;
    public int BufferHours { get; set; }
    public string PickupFrom { get; set; } = "09:00";
    public string PickupTo { get; set; } = "21:00";
    public string ReturnFrom { get; set; } = "09:00";
    public string ReturnTo { get; set; } = "20:00";
    public bool InstantBooking { get; set; } = true;
    public string CancellationPolicy { get; set; } = "Moderate";
    public int GraceMinutes { get; set; } = 60;
    public decimal? LateFeeHourly { get; set; }
    public decimal? LateFeeDailyMax { get; set; }
    public int? MemberLocationId { get; set; }
    public string? PickupInstructions { get; set; }
    public string? ReturnInstructions { get; set; }
    public string? RentalTerms { get; set; }
    public string? DamageTerms { get; set; }
    public string? ExtraInstructions { get; set; }
    public List<SpecRow> Specs { get; set; } = new();
    public List<ChargeRow> Charges { get; set; } = new();
    /// <summary>Existing image ids → sort order.</summary>
    public Dictionary<int, int> ImageOrder { get; set; } = new();
    public List<int> DeleteImages { get; set; } = new();
    public string? Submit { get; set; }
}

public sealed class ListingFormPage
{
    public required ListingForm Form { get; init; }
    public string Status { get; init; } = "Draft";
    public List<Row> Categories { get; init; } = new();
    public List<Row> Subcategories { get; init; } = new();
    public List<Row> Locations { get; init; } = new();
    public List<Row> Images { get; init; } = new();
    public bool Suspended { get; init; }
}

public sealed class LocationForm
{
    public int MemberLocationId { get; set; }
    public string? Name { get; set; }
    public string? Address { get; set; }
    public string? PublicArea { get; set; }
    public string? Emirate { get; set; }
    public string? Instructions { get; set; }
    public bool IsDefault { get; set; }
}

public sealed class BankForm
{
    public string? BankName { get; set; }
    public string? AccountHolder { get; set; }
    public string? Iban { get; set; }
    public string? BankCode { get; set; }
    public string? CurrentPassword { get; set; }
}

public sealed class ProfileForm
{
    public string? DisplayName { get; set; }
    public string? Bio { get; set; }
    public string? PublicArea { get; set; }
    public string? Emirate { get; set; }
}

public static class MemberSupport
{
    public static readonly string[] Conditions = { "Like new", "Excellent", "Very good", "Good", "Fair" };
    public static readonly string[] Policies = { "Flexible", "Moderate", "Strict" };
    public static readonly string[] ReturnConditions = { "Good", "Minor wear", "Damaged", "Missing parts" };

    public static async Task<string> ProfileStatusAsync(IDb db, int userId) =>
        await db.ScalarAsync<string>("SELECT Status FROM dbo.MemberProfiles WHERE UserId = @userId", new { userId }) ?? "Missing";

    public static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();

    /// <summary>Cut + allow-list sanitise for owner-authored rich-text fields, keeping null when empty.</summary>
    public static string? RichCut(string? s, int max)
    {
        var c = Cut(s, max);
        if (c is null) return null;
        var h = Rently.Security.HtmlSanitizer.Sanitize(c);
        return h.Length == 0 ? null : h;
    }

    public static TimeSpan? ParseTime(string? s) =>
        TimeSpan.TryParseExact(s, new[] { @"hh\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out var t) ? t : null;

    public static string HourMin(string s) => s.Length >= 5 ? s[..5] : s;

    public static string Ago(int hours) => hours <= 0 ? "now" : hours < 24 ? $"{hours} h" : $"{hours / 24} d";

    public static string MaskIban(string last4) => "•••• " + last4;

    /// <summary>A one-button POST form with anti-forgery token and optional confirm/reason dialog (handled by site.js).</summary>
    public static IHtmlContent PostButton(IHtmlHelper html, string url, string label, string css, string? confirm = null, bool danger = false, string? reasonLabel = null, int reasonMin = 5, string? icon = null)
    {
        var w = new StringWriter();
        html.AntiForgeryToken().WriteTo(w, System.Text.Encodings.Web.HtmlEncoder.Default);
        static string E(string? s) => WebUtility.HtmlEncode(Rently.Infrastructure.Loc.Current.Msg(s ?? ""));
        var attrs = confirm is null ? "" : $" data-confirm=\"{E(confirm)}\"" + (danger ? " data-danger" : "") + (reasonLabel is null ? "" : $" data-reason=\"{E(reasonLabel)}\" data-reason-min=\"{reasonMin}\"");
        var ic = icon is null ? "" : $"<i class=\"bi bi-{E(icon)}\"></i> ";
        return new HtmlString($"<form method=\"post\" action=\"{E(url)}\" class=\"d-inline\"{attrs}>{w}<button type=\"submit\" class=\"btn {E(css)}\">{ic}{E(label)}</button></form>");
    }

    public static string FirstName(string full) => (full ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
}
