using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;
using Rently.Data;

namespace Rently.Infrastructure;

/// <summary>
/// English → Arabic translations for the public website and the customer and member portals.
/// The admin panel is English only. Keys are the English text; Arabic lives in Resources/ar/*.json.
/// Keys may contain {0}, {1}… placeholders; such keys also translate server messages that were
/// formatted with values (e.g. "The minimum rental for this item is {0} day(s).").
/// Missing keys fall back to English, so nothing ever shows a blank or a key name.
/// </summary>
public sealed class Loc
{
    public const string Cookie = "rently.lang";
    public static readonly CultureInfo Arabic = CultureInfo.GetCultureInfo("ar-AE");
    public static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");
    public static Loc Current { get; private set; } = new(new Dictionary<string, string>());

    private readonly Dictionary<string, string> _ar;
    private readonly List<(Regex Pattern, string Template)> _patterns = new();

    private Loc(Dictionary<string, string> ar)
    {
        _ar = ar;
        foreach (var (k, v) in ar)
        {
            if (!k.Contains("{0}", StringComparison.Ordinal)) continue;
            var rx = "^" + Regex.Replace(Regex.Escape(k), @"\\\{(\d)}", m => $"(?<p{m.Groups[1].Value}>.+?)") + "$";
            _patterns.Add((new Regex(rx, RegexOptions.Compiled | RegexOptions.Singleline), v));
        }
        // Most specific first: patterns with more fixed text win over short generic ones.
        _patterns.Sort((a, b) => Regex.Replace(b.Pattern.ToString(), @"\(\?<p\d>\.\+\?\)", "").Length.CompareTo(Regex.Replace(a.Pattern.ToString(), @"\(\?<p\d>\.\+\?\)", "").Length));
    }

    public static Loc Load(string folder)
    {
        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Directory.Exists(folder))
            foreach (var file in Directory.GetFiles(folder, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) ?? new();
                foreach (var (k, v) in map) if (!string.IsNullOrWhiteSpace(v)) dict[k] = v;
            }
        Current = new Loc(dict);
        return Current;
    }

    public static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
    public string Lang => IsArabic ? "ar" : "en";
    public string Dir => IsArabic ? "rtl" : "ltr";
    public int Count => _ar.Count;
    public bool Has(string key) => _ar.ContainsKey(key);

    /// <summary>Translate fixed English text.</summary>
    public string this[string en] => IsArabic && _ar.TryGetValue(en, out var ar) ? ar : en;

    /// <summary>Translate a format string, then fill {0}, {1}… (values are not translated).</summary>
    public string F(string en, params object?[] args) => string.Format(CultureInfo.CurrentCulture, this[en], args);

    /// <summary>Translate a message that may already contain values (flash messages, validation errors).</summary>
    public string Msg(string? text)
    {
        if (string.IsNullOrEmpty(text) || !IsArabic) return text ?? "";
        if (_ar.TryGetValue(text, out var exact)) return exact;
        foreach (var (rx, template) in _patterns)
        {
            var m = rx.Match(text);
            if (!m.Success) continue;
            return Regex.Replace(template, @"\{(\d)\}", g => m.Groups["p" + g.Groups[1].Value] is { Success: true } grp ? Msg(grp.Value) : g.Value);
        }
        return text;
    }

    /// <summary>Picks the Arabic column (e.g. NameAr) when Arabic is active and it has a value.</summary>
    public string Pick(Row r, string column)
    {
        if (IsArabic && r.Has(column + "Ar") && r.Str(column + "Ar").Trim().Length > 0) return r.Str(column + "Ar");
        return r.Str(column);
    }

    public HtmlString Raw(string en) => new(System.Net.WebUtility.HtmlEncode(this[en]));
}

/// <summary>
/// Chooses the language for each request. The admin area is always English. Elsewhere the "rently.lang" cookie wins,
/// then the browser's Accept-Language (Arabic if preferred), else English.
/// </summary>
public sealed class LanguageMiddleware
{
    private readonly RequestDelegate _next;
    public LanguageMiddleware(RequestDelegate next) { _next = next; }

    public Task Invoke(HttpContext ctx)
    {
        var arabic = false;
        if (!ctx.Request.Path.StartsWithSegments("/admin") && !ctx.Request.Path.StartsWithSegments("/setup"))
        {
            var c = ctx.Request.Cookies[Loc.Cookie];
            if (c is "ar" or "en") arabic = c == "ar";
            else
            {
                var al = ctx.Request.Headers.AcceptLanguage.ToString();
                arabic = al.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
            }
        }
        var culture = arabic ? Loc.Arabic : Loc.English;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; // numbers/money stay Western digits everywhere
        return _next(ctx);
    }
}
