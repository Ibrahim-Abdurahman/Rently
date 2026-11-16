using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rently.Data;
using Rently.Infrastructure;
using Xunit;

namespace Rently.Tests;

public class LocalizationTests
{
    private static string ArFolder() => Path.Combine(SettingsAndTemplatesTests.FindRepoRoot(), "Rently", "Resources", "ar");

    private static T WithCulture<T>(string culture, Func<T> f)
    {
        var old = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try { return f(); } finally { CultureInfo.CurrentUICulture = old; }
    }

    [Fact]
    public void Arabic_dictionary_files_are_valid_and_keep_placeholders()
    {
        var files = Directory.GetFiles(ArFolder(), "*.json");
        Assert.NotEmpty(files);
        foreach (var f in files)
        {
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!;
            foreach (var (k, v) in map)
            {
                var keyPh = Regex.Matches(k, @"\{\d\}").Select(m => m.Value).OrderBy(x => x).ToList();
                var valPh = Regex.Matches(v, @"\{\d\}").Select(m => m.Value).OrderBy(x => x).ToList();
                Assert.True(keyPh.SequenceEqual(valPh), $"{Path.GetFileName(f)}: placeholders differ for '{k}'");
                Assert.True(v.Trim().Length > 0, $"{Path.GetFileName(f)}: empty translation for '{k}'");
            }
        }
    }

    [Fact]
    public void Exact_text_is_translated_only_in_arabic()
    {
        var t = Loc.Load(ArFolder());
        Assert.Equal("مؤكد", WithCulture("ar-AE", () => t["Confirmed"]));
        Assert.Equal("Confirmed", WithCulture("en-GB", () => t["Confirmed"]));
    }

    [Fact]
    public void Missing_text_falls_back_to_english()
    {
        var t = Loc.Load(ArFolder());
        Assert.Equal("Some text nobody translated", WithCulture("ar-AE", () => t["Some text nobody translated"]));
    }

    [Fact]
    public void Server_messages_with_values_are_translated_by_pattern()
    {
        var t = Loc.Load(ArFolder());
        var s = WithCulture("ar-AE", () => t.Msg("Pickup must be at least 12 hours from now."));
        Assert.Contains("12", s);
        Assert.DoesNotContain("Pickup", s);
        var nested = WithCulture("ar-AE", () => t.Msg("This account is suspended. Contact support for help."));
        Assert.Contains("موقوف", nested);
    }

    [Fact]
    public void Format_fills_values_after_translation()
    {
        var t = Loc.Load(ArFolder());
        Assert.Equal("عرض 1–25 من 300", WithCulture("ar-AE", () => t.F("Showing {0}–{1} of {2}", 1, 25, 300)));
        Assert.Equal("Showing 1–25 of 300", WithCulture("en-GB", () => t.F("Showing {0}–{1} of {2}", 1, 25, 300)));
    }

    [Fact]
    public void Pick_uses_arabic_column_when_present()
    {
        var t = Loc.Load(ArFolder());
        var row = new Row { ["Name"] = "Cameras", ["NameAr"] = "الكاميرات" };
        var empty = new Row { ["Name"] = "Tools", ["NameAr"] = "  " };
        Assert.Equal("الكاميرات", WithCulture("ar-AE", () => t.Pick(row, "Name")));
        Assert.Equal("Cameras", WithCulture("en-GB", () => t.Pick(row, "Name")));
        Assert.Equal("Tools", WithCulture("ar-AE", () => t.Pick(empty, "Name")));
    }

    [Fact]
    public void Direction_and_language_follow_culture()
    {
        var t = Loc.Load(ArFolder());
        Assert.Equal("rtl", WithCulture("ar-AE", () => t.Dir));
        Assert.Equal("ar", WithCulture("ar-AE", () => t.Lang));
        Assert.Equal("ltr", WithCulture("en-GB", () => t.Dir));
    }

    [Fact]
    public void Booking_statuses_all_have_arabic()
    {
        var t = Loc.Load(ArFolder());
        foreach (var s in Rently.Services.BookingStatus.All) Assert.True(t.Has(s), "No Arabic for status " + s);
    }

    [Fact]
    public void Arabic_seed_and_rtl_assets_exist()
    {
        var root = SettingsAndTemplatesTests.FindRepoRoot();
        Assert.True(File.Exists(Path.Combine(root, "Database", "Seed", "02-Arabic.sql")));
        Assert.True(File.Exists(Path.Combine(root, "Rently", "wwwroot", "vendor", "bootstrap", "bootstrap.rtl.min.css")));
        Assert.True(File.Exists(Path.Combine(root, "Rently", "wwwroot", "css", "rtl.css")));
        Assert.True(File.Exists(Path.Combine(root, "Rently", "wwwroot", "fonts", "plex-arabic-400.woff2")));
    }
}
