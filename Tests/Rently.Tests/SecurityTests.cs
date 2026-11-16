using System.IO.Compression;
using System.Reflection;
using System.Text;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;
using Xunit;

namespace Rently.Tests;

public class StripeSignatureTests
{
    private const string Secret = "whsec_test_secret_value";
    private const string Payload = "{\"id\":\"evt_1\",\"type\":\"checkout.session.completed\"}";

    [Fact]
    public void Valid_signature_is_accepted()
    {
        var now = DateTimeOffset.UtcNow;
        var t = now.ToUnixTimeSeconds();
        var header = $"t={t},v1={StripeSignature.Compute(Payload, t, Secret)}";
        Assert.True(StripeSignature.Verify(Payload, header, Secret, now));
    }

    [Fact]
    public void Tampered_payload_is_rejected()
    {
        var now = DateTimeOffset.UtcNow; var t = now.ToUnixTimeSeconds();
        var header = $"t={t},v1={StripeSignature.Compute(Payload, t, Secret)}";
        Assert.False(StripeSignature.Verify(Payload.Replace("evt_1", "evt_2"), header, Secret, now));
    }

    [Fact]
    public void Wrong_secret_is_rejected()
    {
        var now = DateTimeOffset.UtcNow; var t = now.ToUnixTimeSeconds();
        var header = $"t={t},v1={StripeSignature.Compute(Payload, t, "whsec_other")}";
        Assert.False(StripeSignature.Verify(Payload, header, Secret, now));
    }

    [Fact]
    public void Old_timestamp_is_rejected_to_prevent_replay()
    {
        var now = DateTimeOffset.UtcNow; var t = now.AddMinutes(-10).ToUnixTimeSeconds();
        var header = $"t={t},v1={StripeSignature.Compute(Payload, t, Secret)}";
        Assert.False(StripeSignature.Verify(Payload, header, Secret, now));
    }

    [Fact]
    public void Any_matching_v1_signature_is_accepted_during_secret_rotation()
    {
        var now = DateTimeOffset.UtcNow; var t = now.ToUnixTimeSeconds();
        var header = $"t={t},v1=deadbeef,v1={StripeSignature.Compute(Payload, t, Secret)},v0=ignored";
        Assert.True(StripeSignature.Verify(Payload, header, Secret, now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("t=abc,v1=")]
    public void Malformed_headers_are_rejected(string? header) => Assert.False(StripeSignature.Verify(Payload, header, Secret, DateTimeOffset.UtcNow));
}

public class SanitizerTests
{
    [Fact]
    public void Script_tags_and_content_are_removed()
    {
        var s = HtmlSanitizer.Sanitize("<p>Hi</p><script>alert(1)</script><p>there</p>");
        Assert.DoesNotContain("script", s);
        Assert.DoesNotContain("alert", s);
        Assert.Contains("<p>Hi</p>", s);
    }

    [Fact]
    public void Event_handlers_and_styles_are_dropped()
    {
        var s = HtmlSanitizer.Sanitize("<p onclick=\"x()\" style=\"color:red\">a</p><img src=x onerror=alert(1)>");
        Assert.Equal("<p>a</p>", s);
    }

    [Theory]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>")]
    [InlineData("<a href=\"JaVaScRiPt:alert(1)\">x</a>")]
    [InlineData("<a href=\"java\tscript:alert(1)\">x</a>")]
    [InlineData("<a href=\"data:text/html;base64,AAAA\">x</a>")]
    [InlineData("<a href=\"//evil.example\">x</a>")]
    public void Dangerous_links_lose_their_href(string html)
    {
        var s = HtmlSanitizer.Sanitize(html);
        Assert.DoesNotContain("href", s);
        Assert.Contains(">x</a>", s);
    }

    [Fact]
    public void Safe_links_are_kept_and_external_ones_get_rel()
    {
        var s = HtmlSanitizer.Sanitize("<a href=\"https://rently.ae/p/terms\">Terms</a> <a href=\"/browse\">Browse</a>");
        Assert.Contains("href=\"https://rently.ae/p/terms\" rel=\"noopener nofollow\"", s);
        Assert.Contains("<a href=\"/browse\">Browse</a>", s);
    }

    [Fact]
    public void Text_is_encoded_and_unclosed_tags_are_closed()
    {
        var s = HtmlSanitizer.Sanitize("<ul><li>1 < 2 & \"q\"<li>b");
        Assert.Contains("1 &lt; 2 &amp; &quot;q&quot;", s);
        Assert.True(s.EndsWith("</li></ul>", StringComparison.Ordinal));
    }

    [Fact]
    public void Iframes_svg_and_comments_are_removed()
    {
        var s = HtmlSanitizer.Sanitize("<!-- c --><iframe src=x></iframe><svg><script>1</script></svg><h2>Ok</h2>");
        Assert.Equal("<h2>Ok</h2>", s);
    }

    [Theory]
    [InlineData("/customer", true)]
    [InlineData("/item/5?x=1", true)]
    [InlineData("//evil.com", false)]
    [InlineData("/\\evil.com", false)]
    [InlineData("https://evil.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    public void Return_urls_must_be_local(string url, bool ok) => Assert.Equal(ok, HtmlSanitizer.IsLocalUrl(url));
}

public class ValidationTests
{
    [Theory]
    [InlineData("AE070331234567890123456", true)]
    [InlineData("AE07 0331 2345 6789 0123 456", true)]
    [InlineData("AE080331234567890123456", false)]
    [InlineData("GB82WEST12345698765432", false)]
    [InlineData("AE07033123456789012345", false)]
    [InlineData("", false)]
    public void Uae_iban_checksum(string iban, bool ok) => Assert.Equal(ok, Validation.IsUaeIban(iban));

    [Theory]
    [InlineData("a@b.ae", true)]
    [InlineData("first.last+tag@rently.co.ae", true)]
    [InlineData("no-at-sign", false)]
    [InlineData("a@b", false)]
    [InlineData("<script>@x.com", false)]
    public void Email_format(string email, bool ok) => Assert.Equal(ok, Validation.IsEmail(email));

    [Theory]
    [InlineData("050 123 4567", "+971501234567")]
    [InlineData("+971 50 123 4567", "+971501234567")]
    [InlineData("971501234567", "+971501234567")]
    public void Phone_numbers_are_normalised(string input, string expected) => Assert.Equal(expected, Validation.NormalizePhone(input));

    [Fact]
    public void Password_policy_enforces_length_case_number_and_common_list()
    {
        Assert.NotNull(Passwords.Validate("Short1a", 10, true, true, false, true));
        Assert.NotNull(Passwords.Validate("alllowercase123", 10, true, true, false, true));
        Assert.NotNull(Passwords.Validate("NoNumbersHere", 10, true, true, false, true));
        Assert.NotNull(Passwords.Validate("password123", 8, false, false, false, true));
        Assert.Null(Passwords.Validate("Desert-Camping-2026", 10, true, true, false, true));
    }

    [Fact]
    public void Password_cannot_contain_email_name()
    {
        Assert.NotNull(Passwords.Validate("Khalid2026Secure", 10, true, true, false, true, "khalid@rently.ae"));
    }

    [Fact]
    public void Known_demo_passwords_are_blocked()
    {
        Assert.NotNull(Passwords.Validate("Admin@2026!", 8, true, true, true, true));
        Assert.NotNull(Passwords.Validate("Demo@2026", 8, true, true, true, true));
    }

    [Fact]
    public void Tokens_are_random_url_safe_and_hashes_are_stable()
    {
        var a = Tokens.NewToken(); var b = Tokens.NewToken();
        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 40);
        Assert.DoesNotContain("+", a); Assert.DoesNotContain("/", a); Assert.DoesNotContain("=", a);
        Assert.Equal(Tokens.Sha256("x"), Tokens.Sha256("x"));
        Assert.Equal(64, Tokens.Sha256("x").Length);
        Assert.Equal(6, Tokens.NewOtp().Length);
    }
}

public class FileAndExportTests
{
    [Fact]
    public void File_signatures_are_detected()
    {
        Assert.Equal("image/jpeg", FileStorage.DetectType(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }));
        Assert.Equal("image/png", FileStorage.DetectType(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }));
        Assert.Equal("image/webp", FileStorage.DetectType(Encoding.ASCII.GetBytes("RIFF1234WEBPVP8 ")));
        Assert.Equal("application/pdf", FileStorage.DetectType(Encoding.ASCII.GetBytes("%PDF-1.7")));
        Assert.Null(FileStorage.DetectType(Encoding.ASCII.GetBytes("<html>")));
        Assert.Null(FileStorage.DetectType(Encoding.ASCII.GetBytes("MZ\x90\x00")));
        Assert.Null(FileStorage.DetectType(Encoding.ASCII.GetBytes("GIF89a")));
    }

    [Fact]
    public void Polyglot_files_with_script_are_rejected()
    {
        var jpg = new byte[] { 0xFF, 0xD8, 0xFF }.Concat(Encoding.ASCII.GetBytes("....<script>alert(1)</script>")).ToArray();
        Assert.True(FileStorage.HasScriptMarkers(jpg, "image/jpeg"));
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 /OpenAction << /S /JavaScript /JS (app.alert(1)) >>");
        Assert.True(FileStorage.HasScriptMarkers(pdf, "application/pdf"));
        Assert.False(FileStorage.HasScriptMarkers(new byte[] { 0xFF, 0xD8, 0xFF, 0x00, 0x10 }, "image/jpeg"));
    }

    [Theory]
    [InlineData("=SUM(A1:A9)", "'=SUM(A1:A9)")]
    [InlineData("+cmd", "'+cmd")]
    [InlineData("@x", "'@x")]
    [InlineData("-12.50", "-12.50")]
    [InlineData("Normal", "Normal")]
    public void Csv_cells_are_protected_from_formula_injection(string input, string expected) => Assert.Equal(expected, ExportService.SafeCell(input));

    [Fact]
    public void Xlsx_is_a_valid_zip_with_workbook_and_sheet()
    {
        var svc = new ExportService(new FakeSettings());
        var bytes = svc.Xlsx("Bookings", new[] { "Ref", "Amount" }, new List<IReadOnlyList<string>> { new[] { "BK-1", "10.50" }, new[] { "=BAD()", "x" } });
        using var zip = new ZipArchive(new MemoryStream(bytes));
        Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
        var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        Assert.Contains("<v>10.50</v>", sheet);
        Assert.Contains("BK-1", sheet);
    }

    [Fact]
    public void Csv_has_bom_and_quotes()
    {
        var svc = new ExportService(new FakeSettings());
        var text = Encoding.UTF8.GetString(svc.Csv(new[] { "A" }, new List<IReadOnlyList<string>> { new[] { "x\"y" } }));
        Assert.Contains("\"x\"\"y\"", text);
    }
}

public class SettingsAndTemplatesTests
{
    [Fact]
    public void Template_placeholders_are_replaced_and_unknown_ones_removed()
    {
        var s = TemplateText.Render("Hi {{name}}, booking {{ booking_ref }} {{missing}}!", new Dictionary<string, string?> { ["name"] = "Aisha", ["booking_ref"] = "BK-1" });
        Assert.Equal("Hi Aisha, booking BK-1 !", s);
    }

    [Fact]
    public void Catalog_keys_are_unique()
    {
        var keys = SettingsCatalog.AllFields().Select(f => f.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
    }

    [Fact]
    public void Every_setting_in_the_catalog_has_a_code_constant_so_it_has_a_consumer()
    {
        var constants = typeof(SettingKeys).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        foreach (var f in SettingsCatalog.AllFields()) Assert.True(constants.Contains(f.Key), "No SettingKeys constant for " + f.Key);
        foreach (var c in constants) Assert.NotNull(SettingsCatalog.Field(c));
    }

    [Fact]
    public void Every_setting_constant_is_read_somewhere_in_the_application()
    {
        var root = FindRepoRoot();
        var sources = Directory.GetFiles(Path.Combine(root, "Rently"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs") || f.EndsWith(".cshtml")) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .Select(File.ReadAllText).ToList();
        foreach (var f in typeof(SettingKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            Assert.True(sources.Any(s => s.Contains("SettingKeys." + f.Name)), "Setting has no consumer: " + f.Name);
    }

    [Fact]
    public void Commission_default_is_five_percent_in_seed()
    {
        var root = FindRepoRoot();
        var seed = File.ReadAllText(Path.Combine(root, "Database", "Seed", "01-Seed.sql"));
        Assert.Contains("VALUES (5.00, N'All'", seed);
    }

    [Theory]
    [InlineData("pw.minLength", "7", false)]
    [InlineData("pw.minLength", "12", true)]
    [InlineData("pw.minLength", "abc", false)]
    [InlineData("pricing.vatRate", "5.5", true)]
    [InlineData("pricing.vatRate", "31", false)]
    [InlineData("payment.mode", "Live", true)]
    [InlineData("payment.mode", "Production", false)]
    [InlineData("brand.primaryColor", "#0b4a3f", true)]
    [InlineData("brand.primaryColor", "red;}", false)]
    [InlineData("sms.endpoint", "http://insecure.example", false)]
    [InlineData("sms.endpoint", "https://sms.example/send", true)]
    [InlineData("locations.emirates", "Dubai|Sharjah", true)]
    [InlineData("locations.emirates", "Dubai|Atlantis", false)]
    public void Settings_values_are_validated(string key, string value, bool ok)
    {
        var (_, error) = SettingsService.Normalize(SettingsCatalog.Field(key)!, value);
        Assert.Equal(ok, error is null);
    }

    [Fact]
    public void Message_contact_details_are_masked_before_confirmation()
    {
        var s = CommunityService.MaskContacts("Call me on +971 50 123 4567 or mail me@x.ae");
        Assert.DoesNotContain("4567", s);
        Assert.DoesNotContain("me@x.ae", s);
    }

    [Fact]
    public void Permissions_cover_every_module_and_action()
    {
        Assert.Equal(Perm.Modules.Length * Perm.Actions.Length, Perm.All().Count());
        var root = FindRepoRoot();
        var seed = File.ReadAllText(Path.Combine(root, "Database", "Seed", "01-Seed.sql"));
        foreach (var p in Perm.All()) Assert.Contains("N'" + p + "'", seed);
    }

    internal static string FindRepoRoot()
    {
        var d = new DirectoryInfo(Path.GetDirectoryName(typeof(SettingsAndTemplatesTests).Assembly.Location)!);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "Database"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Repository root not found");
    }
}

internal sealed class FakeSettings : ISettingsService
{
    public string Get(string key) => SettingsCatalog.Field(key)?.Default ?? "";
    public int GetInt(string key, int fallback = 0) => int.TryParse(Get(key), out var i) ? i : fallback;
    public decimal GetDec(string key, decimal fallback = 0) => decimal.TryParse(Get(key), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : fallback;
    public bool GetBool(string key, bool fallback = false) => bool.TryParse(Get(key), out var b) ? b : fallback;
    public string[] GetList(string key) => Get(key).Split('|');
    public string? GetSecret(string key) => null;
    public bool HasSecret(string key) => false;
    public Task LoadAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task EnsureDefaultsAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task<bool> IsInitializedAsync() => Task.FromResult(true);
    public void MarkInitialized() { }
    public Task<Dictionary<string, string>> SavePageAsync(string pageKey, IDictionary<string, string?> form, string actor, int staffId, CancellationToken ct = default) => Task.FromResult(new Dictionary<string, string>());
    public decimal CurrentCommissionRate() => 5m;
    public TimeZoneInfo Zone => TimeZoneInfo.CreateCustomTimeZone("GST", TimeSpan.FromHours(4), "GST", "GST");
}

public class FormattingTests
{
    [Fact]
    public void Money_and_dates_use_settings_and_gulf_time()
    {
        var f = new Fmt(new FakeSettings());
        Assert.Equal("AED 1,234.50", f.Money(1234.5m));
        Assert.Equal("10 Nov 2026", f.Date(new DateTime(2026, 11, 9, 21, 0, 0, DateTimeKind.Utc))); // 01:00 GST next day
        Assert.Equal(new DateTime(2026, 11, 10, 6, 0, 0), f.ToUtc(new DateTime(2026, 11, 10, 10, 0, 0)));
    }

    [Fact]
    public void Status_tones_are_mapped()
    {
        Assert.Equal("success", Tone.Of("Confirmed"));
        Assert.Equal("danger", Tone.Of("Overdue"));
        Assert.Equal("warning", Tone.Of("Pending Payment"));
        Assert.Equal("neutral", Tone.Of("Something else"));
    }
}
