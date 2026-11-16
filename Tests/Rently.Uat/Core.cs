using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Microsoft.Data.SqlClient;

namespace Uat;

public sealed record Result(string Area, string Case, string Status, string Detail, string? Url);

/// <summary>Collects PASS / FAIL / WARN results and every unexpected HTTP outcome.</summary>
public static class Report
{
    public static readonly List<Result> All = new();
    static readonly object Gate = new();
    public static string Area = "General";
    public static void Add(string status, string @case, string detail = "", string? url = null)
    {
        lock (Gate) All.Add(new Result(Area, @case, status, detail, url));
        var color = status switch { "PASS" => ConsoleColor.Green, "FAIL" => ConsoleColor.Red, "WARN" => ConsoleColor.Yellow, _ => ConsoleColor.Gray };
        Console.ForegroundColor = color; Console.Write($"[{status}] "); Console.ResetColor();
        Console.WriteLine($"{Area} :: {@case}{(detail.Length > 0 ? " — " + detail : "")}{(url is null ? "" : "  (" + url + ")")}");
    }
    public static void Pass(string c, string d = "", string? u = null) => Add("PASS", c, d, u);
    public static void Fail(string c, string d = "", string? u = null) => Add("FAIL", c, d, u);
    public static void Warn(string c, string d = "", string? u = null) => Add("WARN", c, d, u);
    public static void Info(string c, string d = "", string? u = null) => Add("INFO", c, d, u);
    public static bool Check(bool ok, string c, string d = "", string? u = null) { Add(ok ? "PASS" : "FAIL", c, d, u); return ok; }

    public static void Save(string path)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(All, new JsonSerializerOptions { WriteIndented = true }));
        var g = All.GroupBy(r => r.Status).ToDictionary(x => x.Key, x => x.Count());
        Console.WriteLine($"\n=== {All.Count} checks: " + string.Join(", ", g.Select(kv => $"{kv.Key} {kv.Value}")) + $" — saved {path}");
    }
}

public sealed class Page
{
    public required int Status { get; init; }
    public required string Url { get; init; }
    public required string Html { get; init; }
    public required IDocument Doc { get; init; }
    public string Path => new Uri(Url).PathAndQuery;
    public string Title => Doc.Title ?? "";
    public bool IsErrorPage => Status >= 400 || new Uri(Url).AbsolutePath.StartsWith("/error", StringComparison.OrdinalIgnoreCase)
                               || Title.StartsWith("Something went wrong") || Title.StartsWith("Page not found") || Title.StartsWith("Access denied") || Title.StartsWith("Service temporarily unavailable") || Title.StartsWith("Your session has expired");
    public string? FlashOk => Doc.QuerySelector(".notice.success.flash")?.TextContent.Trim();
    public string? FlashError => Doc.QuerySelector(".notice.danger.flash")?.TextContent.Trim();
    public string? FormErrors
    {
        get
        {
            // Only validation summaries count as form errors; other red notices (e.g. "This rental is overdue") are information.
            var summaries = Doc.QuerySelectorAll(".notice.danger:not(.flash)").Where(n => n.TextContent.Contains("Check the form") || n.TextContent.Contains("fix the highlighted")).ToList();
            var items = summaries.SelectMany(n => n.QuerySelectorAll("li")).Select(e => e.TextContent.Trim()).ToList();
            var inv = Doc.QuerySelectorAll(".invalid-feedback").Select(e => e.TextContent.Trim()).Where(t => t.Length > 0).ToList();
            var summary = summaries.FirstOrDefault()?.TextContent.Trim();
            var all = items.Concat(inv).Distinct().ToList();
            if (all.Count == 0 && summary is { Length: > 0 }) all.Add(summary);
            return all.Count == 0 ? null : string.Join(" | ", all);
        }
    }
    public string Text => Doc.Body?.TextContent ?? "";
    public bool Contains(string s) => Html.Contains(s, StringComparison.OrdinalIgnoreCase);
    public string? Token => Doc.QuerySelector("input[name=__RequestVerificationToken]")?.GetAttribute("value");
    public IEnumerable<string> Links => Doc.QuerySelectorAll("a[href]").Select(a => a.GetAttribute("href")!).Where(h => h.StartsWith('/') && !h.StartsWith("//"));
    public string Outcome => FlashError is { } fe ? "flash-error: " + Short(fe) : FormErrors is { } fe2 ? "form-errors: " + Short(fe2) : FlashOk is { } ok ? "ok: " + Short(ok) : $"{Status} {Path} \"{Title}\"";
    public static string Short(string s) { s = Regex.Replace(s, @"\s+", " ").Trim(); return s.Length > 220 ? s[..220] + "…" : s; }
}

/// <summary>A browser-like session: cookies, antiforgery tokens, redirects, its own client IP (via X-Forwarded-For from loopback).</summary>
public sealed class Web
{
    static readonly HtmlParser Parser = new();
    static int _ipSeed = 10;
    public static string Base = "https://localhost:57150";
    public string Name { get; }
    readonly HttpClient _http;
    string _ip;
    public Page? Last { get; private set; }

    public Web(string name)
    {
        Name = name;
        var h = new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = true, MaxAutomaticRedirections = 10,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        _http = new HttpClient(h) { BaseAddress = new Uri(Base), Timeout = TimeSpan.FromSeconds(120) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("RentlyUAT/1.0");
        _ip = NextIp();
    }
    static string NextIp() { var n = Interlocked.Increment(ref _ipSeed); return $"10.77.{n / 250}.{n % 250 + 1}"; }

    async Task<HttpResponseMessage> Send(Func<HttpRequestMessage> make)
    {
        for (var attempt = 0; ; attempt++)
        {
            var req = make();
            req.Headers.TryAddWithoutValidation("X-Forwarded-For", _ip);
            if (Last is not null) req.Headers.Referrer = new Uri(Last.Url); // browsers send the page the form was on
            var res = await _http.SendAsync(req);
            if (res.StatusCode != HttpStatusCode.TooManyRequests || attempt >= 3) return res;
            _ip = NextIp(); // simulate a different client instead of waiting a minute
        }
    }

    async Task<Page> ToPage(HttpResponseMessage res)
    {
        var html = res.Content.Headers.ContentType?.MediaType is "text/html" or null ? await res.Content.ReadAsStringAsync() : "";
        var p = new Page { Status = (int)res.StatusCode, Url = res.RequestMessage!.RequestUri!.ToString(), Html = html, Doc = await Parser.ParseDocumentAsync(html) };
        Last = p;
        return p;
    }

    public async Task<Page> Get(string path) => await ToPage(await Send(() => new HttpRequestMessage(HttpMethod.Get, path)));

    public async Task<(int Status, string ContentType, long Length, string? FileName)> Download(string path)
    {
        var res = await Send(() => new HttpRequestMessage(HttpMethod.Get, path));
        var bytes = await res.Content.ReadAsByteArrayAsync();
        return ((int)res.StatusCode, res.Content.Headers.ContentType?.MediaType ?? "", bytes.LongLength, res.Content.Headers.ContentDisposition?.FileNameStar ?? res.Content.Headers.ContentDisposition?.FileName);
    }

    public async Task<(int Status, string Body)> GetText(string path)
    {
        var res = await Send(() => new HttpRequestMessage(HttpMethod.Get, path));
        return ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
    }

    /// <summary>GETs <paramref name="formPage"/> for the antiforgery token, then POSTs <paramref name="fields"/> to <paramref name="action"/>.</summary>
    public async Task<Page> Post(string formPage, string action, IEnumerable<(string Key, string? Value)> fields, IEnumerable<(string Field, string FilePath)>? files = null)
    {
        var page = await Get(formPage);
        return await PostWithToken(page.Token, action, fields, files);
    }

    public async Task<Page> PostWithToken(string? token, string action, IEnumerable<(string Key, string? Value)> fields, IEnumerable<(string Field, string FilePath)>? files = null)
    {
        var list = fields.Where(f => f.Value is not null).Select(f => (f.Key, f.Value!)).ToList();
        if (token is not null) list.Add(("__RequestVerificationToken", token));
        return await ToPage(await Send(() =>
        {
            HttpContent content;
            if (files is null || !files.Any()) content = new FormUrlEncodedContent(list.Select(x => new KeyValuePair<string, string>(x.Item1, x.Item2)));
            else
            {
                var mp = new MultipartFormDataContent();
                foreach (var (k, v) in list) mp.Add(new StringContent(v), k);
                foreach (var (field, path) in files)
                {
                    var fc = new ByteArrayContent(File.ReadAllBytes(path));
                    fc.Headers.ContentType = new MediaTypeHeaderValue(path.EndsWith(".png") ? "image/png" : path.EndsWith(".pdf") ? "application/pdf" : "image/jpeg");
                    mp.Add(fc, field, System.IO.Path.GetFileName(path));
                }
                content = mp;
            }
            return new HttpRequestMessage(HttpMethod.Post, action) { Content = content };
        }));
    }

    public async Task<bool> Login(string email, string password, bool staff = false, bool report = true)
    {
        var path = staff ? "/admin/login" : "/account/login";
        var p = await Post(path, path, new[] { ("email", (string?)email), ("password", password) });
        var ok = !p.Path.StartsWith(path, StringComparison.OrdinalIgnoreCase) && !p.IsErrorPage;
        if (report) Report.Check(ok, $"Login {email}", ok ? "landed on " + p.Path : p.Outcome, p.Path);
        return ok;
    }
}

public static class Db
{
    public static string Cs = "Server=localhost;Database=Rently;Trusted_Connection=True;TrustServerCertificate=True";
    public static async Task<List<Dictionary<string, object?>>> Rows(string sql, object? args = null)
    {
        await using var c = new SqlConnection(Cs); await c.OpenAsync();
        await using var cmd = new SqlCommand("SET QUOTED_IDENTIFIER ON; " + sql, c);
        if (args is not null) foreach (var p in args.GetType().GetProperties()) cmd.Parameters.AddWithValue("@" + p.Name, p.GetValue(args) ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        var list = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync()) { var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase); for (var i = 0; i < r.FieldCount; i++) d[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i); list.Add(d); }
        return list;
    }
    public static async Task<T?> Scalar<T>(string sql, object? args = null)
    {
        var rows = await Rows(sql, args);
        if (rows.Count == 0 || rows[0].Values.First() is null) return default;
        var v = rows[0].Values.First()!; var t = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)Convert.ChangeType(v, t, System.Globalization.CultureInfo.InvariantCulture);
    }
    public static async Task<int> Exec(string sql, object? args = null)
    {
        await using var c = new SqlConnection(Cs); await c.OpenAsync();
        await using var cmd = new SqlCommand("SET QUOTED_IDENTIFIER ON; " + sql, c);
        if (args is not null) foreach (var p in args.GetType().GetProperties()) cmd.Parameters.AddWithValue("@" + p.Name, p.GetValue(args) ?? DBNull.Value);
        return await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>Reads a form exactly as a browser would submit it (current values, checked boxes, selected options), so tests change only what they mean to.</summary>
public static class Forms
{
    public static IElement? Find(Page p, string action) =>
        p.Doc.QuerySelectorAll("form").FirstOrDefault(f => string.Equals(f.GetAttribute("action"), action, StringComparison.OrdinalIgnoreCase))
        ?? p.Doc.QuerySelectorAll("form").FirstOrDefault(f => (f.GetAttribute("action") ?? "").Split('?')[0].Equals(action.Split('?')[0], StringComparison.OrdinalIgnoreCase));

    public static List<(string Key, string? Value)> Read(Page p, string action)
    {
        var form = Find(p, action) ?? throw new InvalidOperationException($"No form posting to {action} on {p.Path}");
        var list = new List<(string, string?)>();
        foreach (var el in form.QuerySelectorAll("input, select, textarea"))
        {
            var name = el.GetAttribute("name");
            if (string.IsNullOrEmpty(name) || el.HasAttribute("disabled") || name == "__RequestVerificationToken") continue; // the token is added by the poster
            var type = (el.GetAttribute("type") ?? "").ToLowerInvariant();
            switch (el.LocalName)
            {
                case "input" when type is "checkbox" or "radio":
                    if (el.HasAttribute("checked")) list.Add((name, el.GetAttribute("value") ?? "on"));
                    break;
                case "input" when type is "file" or "submit" or "button" or "image" or "reset":
                    break;
                case "input":
                    list.Add((name, el.GetAttribute("value") ?? ""));
                    break;
                case "select":
                    var opts = el.QuerySelectorAll("option").ToList();
                    var sel = opts.Where(o => o.HasAttribute("selected")).ToList();
                    if (el.HasAttribute("multiple")) foreach (var o in sel) list.Add((name, o.GetAttribute("value") ?? o.TextContent));
                    else { var o = sel.FirstOrDefault() ?? opts.FirstOrDefault(); if (o is not null) list.Add((name, o.GetAttribute("value") ?? o.TextContent)); }
                    break;
                case "textarea":
                    list.Add((name, el.TextContent));
                    break;
            }
        }
        return list;
    }

    /// <summary>Replaces every value of each overridden key (null removes the key; an array sets repeated values).</summary>
    public static List<(string Key, string? Value)> With(this List<(string Key, string? Value)> f, params (string Key, object? Value)[] overrides)
    {
        foreach (var (k, v) in overrides)
        {
            f.RemoveAll(x => x.Key == k);
            if (v is string[] many) foreach (var m in many) f.Add((k, m));
            else if (v is not null) f.Add((k, Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)));
        }
        return f;
    }
}

/// <summary>Follows every same-site link reachable from a start page (staying under a prefix) and flags error pages.</summary>
public static class Crawler
{
    static readonly Regex Skip = new(@"logout|export=|/files/|\.(css|js|png|jpg|webp|ico|pdf|svg)(\?|$)|/receipt|/statement|/qr|/download|/lang", RegexOptions.IgnoreCase);
    public static async Task<HashSet<string>> Run(Web w, string start, string prefix, int max = 600)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(); queue.Enqueue(start);
        var pagesPerPattern = new Dictionary<string, int>();
        var bad = 0;
        while (queue.Count > 0 && seen.Count < max)
        {
            var path = queue.Dequeue();
            var norm = path.Split('#')[0];
            if (!seen.Add(norm)) continue;
            // Visit at most 3 pages per route pattern (e.g. /item/{n}) and skip deep paging/sorting variations.
            var pattern = Regex.Replace(norm.Split('?')[0], @"/\d+", "/{n}") + (norm.Contains("page=") || norm.Contains("sort=") ? "?paged" : "");
            pagesPerPattern[pattern] = pagesPerPattern.GetValueOrDefault(pattern) + 1;
            if (pagesPerPattern[pattern] > 3) continue;
            var p = await w.Get(norm);
            if (p.IsErrorPage || p.Status >= 400)
            {
                bad++;
                Report.Fail("Page loads: " + norm, $"{p.Status} → {p.Path} \"{p.Title}\"", norm);
                continue;
            }
            foreach (var l in p.Links)
            {
                var link = WebUtility.HtmlDecode(l);
                if (Skip.IsMatch(link)) continue;
                if (!link.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (!seen.Contains(link.Split('#')[0])) queue.Enqueue(link);
            }
        }
        Report.Check(bad == 0, $"Crawl {prefix} as {w.Name}", $"{seen.Count} URLs visited, {bad} failing");
        return seen;
    }
}
