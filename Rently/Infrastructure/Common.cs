using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Rently.Services;

namespace Rently.Infrastructure;

public interface IClock { DateTime UtcNow { get; } }
public sealed class SystemClock : IClock { public DateTime UtcNow => DateTime.UtcNow; }

/// <summary>Thrown by services for business-rule failures. The message is safe to show to the user.</summary>
public sealed class BusinessException : Exception
{
    public BusinessException(string message) : base(message) { }
}

public static partial class Validation
{
    [GeneratedRegex(@"^[^@\s<>""']{1,64}@[^@\s<>""']+\.[A-Za-z]{2,}$")]
    private static partial Regex EmailRx();
    [GeneratedRegex(@"^\+?[0-9 ]{7,20}$")]
    private static partial Regex PhoneRx();
    [GeneratedRegex(@"^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$")]
    private static partial Regex IbanRx();
    [GeneratedRegex(@"^[A-Z0-9]{6,34}$")]
    private static partial Regex AccountNoRx();

    public static bool IsEmail(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256 && EmailRx().IsMatch(s.Trim());
    public static bool IsPhone(string? s) => !string.IsNullOrWhiteSpace(s) && PhoneRx().IsMatch(s.Trim());
    /// <summary>Digits only, in international form. A local number starting with 0 gets the operating country's dial code.</summary>
    public static string NormalizePhone(string s, string dialCode = "+971")
    {
        var d = new string(s.Where(c => char.IsDigit(c) || c == '+').ToArray());
        var cc = dialCode.TrimStart('+');
        if (d.StartsWith("00", StringComparison.Ordinal)) d = "+" + d[2..];
        else if (d.StartsWith("0", StringComparison.Ordinal) && cc.Length > 0) d = "+" + cc + d[1..];
        else if (cc.Length > 0 && d.StartsWith(cc, StringComparison.Ordinal)) d = "+" + d;
        return d;
    }
    public static string NormalizeEmail(string s) => s.Trim().ToLowerInvariant();
    public static string NormalizeIban(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>IBAN (any country): ISO 13616 shape and mod-97 check.</summary>
    public static bool IsIban(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var iban = NormalizeIban(raw);
        if (!IbanRx().IsMatch(iban)) return false;
        var re = iban[4..] + iban[..4];
        var mod = 0;
        foreach (var ch in re)
        {
            var v = char.IsLetter(ch) ? (ch - 'A' + 10).ToString(CultureInfo.InvariantCulture) : ch.ToString();
            foreach (var digit in v) mod = (mod * 10 + (digit - '0')) % 97;
        }
        return mod == 1;
    }

    /// <summary>Null when the IBAN is valid, otherwise a message that says what is actually wrong (format vs check digits).</summary>
    public static string? UaeIbanError(string? raw) => BankAccountError(raw, true);

    /// <summary>Validates the payout account identifier for the operating country: an IBAN where the country uses IBANs,
    /// otherwise a plain account number (6–34 letters or digits).</summary>
    public static string? BankAccountError(string? raw, bool usesIban)
    {
        if (string.IsNullOrWhiteSpace(raw)) return usesIban ? "Enter your IBAN." : "Enter your account number.";
        var v = NormalizeIban(raw);
        if (!usesIban) return AccountNoRx().IsMatch(v) ? null : "Enter a valid account number (6–34 letters or digits).";
        if (!IbanRx().IsMatch(v)) return "Enter a valid IBAN: country code, two check digits, then your account identifier (e.g. AE07 0331 2345 6789 0123 456).";
        return IsIban(raw) ? null : "This IBAN's check digits don't match. Check it against your bank statement.";
    }

    public static string Clean(string? s, int max) { var t = (s ?? "").Trim(); return t.Length > max ? t[..max] : t; }
}

/// <summary>Formatting helpers used by views, PDFs and emails. Values are stored in UTC and shown in the configured time zone.</summary>
public sealed class Fmt
{
    private readonly ISettingsService _s;
    private readonly ICurrencyService _cur;
    public Fmt(ISettingsService s, ICurrencyService cur) { _s = s; _cur = cur; }
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The platform (base) currency code, e.g. "AED". Listing prices and the ledger are in it.</summary>
    public string Currency => _s.Get(SettingKeys.Currency);
    /// <summary>Symbol of the platform currency as shown to people, e.g. "AED", "$", "₹".</summary>
    public string Symbol => (_cur.Find(Currency) ?? _cur.Base).Symbol;
    /// <summary>One money format for the whole product: the currency's symbol, then the amount at the currency's precision.</summary>
    public string Money(decimal v, string? currency = null) => _cur.FormatNative(v, currency ?? Currency);
    public string MoneyShort(decimal v)
    {
        var c = _cur.Find(Currency) ?? _cur.Base;
        return c.Symbol + " " + (v == Math.Round(v) ? v.ToString("#,##0", Inv) : v.ToString("#,##0." + new string('0', c.DecimalPlaces), Inv));
    }
    /// <summary>Operating country and its presentation profile (region label, ID document, dial code, bank account style).</summary>
    public string Country => _s.Get(SettingKeys.OperatingCountry) is { Length: > 0 } c ? c : "United Arab Emirates";
    public CountryProfile Profile => CountryProfiles.For(Country);
    public string Region => Profile.Region;
    public string Regions => Profile.Regions;
    public string IdDoc => Profile.IdDocument;
    public string Dial => Profile.DialCode;
    /// <summary>Document type names are stored generically ("National ID (front)"); show the country's document name.</summary>
    public string DocLabel(string? stored) => (stored ?? "").Replace("National ID", IdDoc).Replace("Emirates ID", Country == "United Arab Emirates" ? "Emirates ID" : IdDoc);
    public System.DateTime Local(System.DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(System.DateTime.SpecifyKind(utc, DateTimeKind.Utc), _s.Zone);
    public System.DateTime ToUtc(System.DateTime local) => TimeZoneInfo.ConvertTimeToUtc(System.DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _s.Zone);
    private static CultureInfo DateCulture => Loc.IsArabic ? Loc.Arabic : Inv;
    public string Date(System.DateTime? utc) => utc is null || utc == System.DateTime.MinValue ? "—" : Local(utc.Value).ToString(_s.Get(SettingKeys.DateFormat), DateCulture);
    public string Time(System.DateTime? utc) => utc is null || utc == System.DateTime.MinValue ? "—" : Local(utc.Value).ToString(_s.Get(SettingKeys.TimeFormat), DateCulture);
    public string DateTime(System.DateTime? utc) => utc is null || utc == System.DateTime.MinValue ? "—" : Date(utc) + ", " + Time(utc);
    public string Percent(decimal v) => v.ToString("0.##", Inv) + "%";
    public string Ago(System.DateTime utc)
    {
        var d = System.DateTime.UtcNow - utc;
        var t = Loc.Current;
        if (d.TotalMinutes < 1) return t["just now"];
        if (d.TotalHours < 1) return t.F("{0} min ago", (int)d.TotalMinutes);
        if (d.TotalDays < 1) return t.F("{0} h ago", (int)d.TotalHours);
        if (d.TotalDays < 30) return t.F("{0} d ago", (int)d.TotalDays);
        return Date(utc);
    }
    public static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");
}

/// <summary>Status badge colours, shared by views and exports.</summary>
public static class Tone
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase);
    static Tone()
    {
        void Add(string tone, params string[] labels) { foreach (var l in labels) Map[l] = tone; }
        Add("success", "Active", "Approved", "Published", "Paid", "Completed", "Confirmed", "Verified", "Released", "Successful", "Resolved", "Returned", "Collected", "Sent", "Refunded", "Available", "Ready for Pickup", "Active Rental", "Open", "Healthy", "Live");
        Add("warning", "Pending", "Pending Approval", "Pending Owner Approval", "Pending Payment", "Pending verification", "Info requested", "Under Review", "Extension Requested", "Return Due", "Cancellation Requested", "Refund Pending", "Draft", "Held", "Scheduled", "Requested", "Partially refunded", "Reported", "Queued", "Test", "Sandbox", "In review", "Refundable", "On hold");
        Add("danger", "Rejected", "Suspended", "Blocked", "Failed", "Overdue", "Disputed", "Cancelled", "Damaged", "Missing", "Expired", "Disabled", "Deducted", "Partially deducted", "Hidden", "Closed");
        Add("info", "Processing", "Temporarily Unavailable", "Unavailable", "Maintenance", "Archived", "Deactivated", "Skipped", "Customer", "Member");
    }
    public static string Of(string? label) => label is not null && Map.TryGetValue(label, out var t) ? t : "neutral";
}
