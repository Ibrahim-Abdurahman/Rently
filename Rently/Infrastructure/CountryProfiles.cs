namespace Rently.Infrastructure;

/// <summary>What changes about the platform when the operating country changes: default time zone, phone dial code,
/// what a first-level region is called (Emirate, State, Governorate…), the national identity document, and how bank
/// accounts are identified (IBAN vs. account number + routing/IFSC code). Countries and their tax/currency live in
/// dbo.TaxRates; this is the per-country presentation profile.</summary>
public sealed record CountryProfile(string Country, string TimeZone, string DialCode, string Region, string Regions, string IdDocument, bool UsesIban, string? BankCodeLabel);

public static class CountryProfiles
{
    public static readonly CountryProfile[] All =
    {
        new("United Arab Emirates", "Asia/Dubai",         "+971", "Emirate",      "Emirates",       "Emirates ID",                  true,  null),
        new("Saudi Arabia",         "Asia/Riyadh",        "+966", "Region",       "Regions",        "National ID / Iqama",          true,  null),
        new("Bahrain",              "Asia/Bahrain",       "+973", "Governorate",  "Governorates",   "CPR card",                     true,  null),
        new("Oman",                 "Asia/Muscat",        "+968", "Governorate",  "Governorates",   "Civil ID",                     true,  null),
        new("Qatar",                "Asia/Qatar",         "+974", "Municipality", "Municipalities", "Qatar ID",                     true,  null),
        new("Kuwait",               "Asia/Kuwait",        "+965", "Governorate",  "Governorates",   "Civil ID",                     true,  null),
        new("United States",        "America/New_York",   "+1",   "State",        "States",         "Driver's license or state ID", false, "Routing number"),
        new("United Kingdom",       "Europe/London",      "+44",  "Region",       "Regions",        "Driving licence or passport",  true,  "Sort code"),
        new("Eurozone",             "Europe/Paris",       "+33",  "Region",       "Regions",        "National ID card",             true,  null),
        new("India",                "Asia/Kolkata",       "+91",  "State",        "States",         "Aadhaar card",                 false, "IFSC code"),
        new("Bangladesh",           "Asia/Dhaka",         "+880", "Division",     "Divisions",      "National ID (NID)",            false, "Routing number"),
    };

    public static CountryProfile For(string? country)
    {
        var c = (country ?? "").Trim();
        return All.FirstOrDefault(p => string.Equals(p.Country, c, StringComparison.OrdinalIgnoreCase))
            ?? new CountryProfile(c, "UTC", "+", "Region", "Regions", "National ID", true, null);
    }

    /// <summary>Time zones offered on Settings → General (IANA ids; .NET resolves them on Windows via ICU, with the fallback below).</summary>
    public static readonly string[] TimeZones =
    {
        "Asia/Dubai", "Asia/Riyadh", "Asia/Qatar", "Asia/Bahrain", "Asia/Kuwait", "Asia/Muscat", "Asia/Kolkata", "Asia/Dhaka", "Asia/Karachi", "Asia/Singapore",
        "Europe/London", "Europe/Paris", "Europe/Berlin", "Europe/Istanbul", "Africa/Cairo",
        "America/New_York", "America/Chicago", "America/Denver", "America/Los_Angeles", "America/Toronto", "Australia/Sydney", "UTC",
    };

    public static readonly IReadOnlyDictionary<string, string> WindowsZoneIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Asia/Dubai"] = "Arabian Standard Time", ["Asia/Muscat"] = "Arabian Standard Time", ["Asia/Riyadh"] = "Arab Standard Time", ["Asia/Qatar"] = "Arab Standard Time",
        ["Asia/Bahrain"] = "Arab Standard Time", ["Asia/Kuwait"] = "Arab Standard Time", ["Asia/Kolkata"] = "India Standard Time", ["Asia/Dhaka"] = "Bangladesh Standard Time",
        ["Asia/Karachi"] = "Pakistan Standard Time", ["Asia/Singapore"] = "Singapore Standard Time", ["Europe/London"] = "GMT Standard Time", ["Europe/Paris"] = "Romance Standard Time",
        ["Europe/Berlin"] = "W. Europe Standard Time", ["Europe/Istanbul"] = "Turkey Standard Time", ["Africa/Cairo"] = "Egypt Standard Time", ["America/New_York"] = "Eastern Standard Time",
        ["America/Chicago"] = "Central Standard Time", ["America/Denver"] = "Mountain Standard Time", ["America/Los_Angeles"] = "Pacific Standard Time", ["America/Toronto"] = "Eastern Standard Time",
        ["Australia/Sydney"] = "AUS Eastern Standard Time", ["UTC"] = "UTC",
    };
}
