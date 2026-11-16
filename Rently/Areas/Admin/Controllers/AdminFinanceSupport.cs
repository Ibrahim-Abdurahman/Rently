using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Html;
using Rently.Data;
using Rently.Models;

namespace Rently.Areas.Admin;

/// <summary>A detail page model: one main row plus named related lists.</summary>
public sealed class FinDetail
{
    public required Row Main { get; init; }
    public Dictionary<string, List<Row>> Lists { get; init; } = new();
    public List<Row> L(string key) => Lists.TryGetValue(key, out var l) ? l : new List<Row>();
}

/// <summary>HTML helpers for the finance/content/system admin pages (Fork E).</summary>
public static class Fin
{
    public const string ListView = "~/Areas/Admin/Views/Audit/GenericList.cshtml";
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public static Crumb Home => new("Dashboard", "/admin");

    public static IHtmlContent Kpis(params IHtmlContent[] items)
    {
        var b = new HtmlContentBuilder();
        b.AppendHtml("<div class=\"kpi-strip mb-3\">");
        foreach (var i in items) b.AppendHtml(i);
        b.AppendHtml("</div>");
        return b;
    }

    public static IHtmlContent Links(params (string Label, string Href, string Css)[] links) =>
        new HtmlString(string.Concat(links.Select(l => $"<a class=\"btn btn-{E(l.Css)}\" href=\"{E(l.Href)}\">{E(l.Label)}</a> ")));

    /// <summary>A POST button with antiforgery token (for table row actions).</summary>
    public static IHtmlContent PostButton(HttpContext ctx, string action, string label, string css = "light", string? confirm = null, string? reason = null)
    {
        var token = ctx.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(ctx).RequestToken;
        var attrs = confirm is null ? "" : $" data-confirm=\"{E(confirm)}\"" + (reason is null ? "" : $" data-reason=\"{E(reason)}\"");
        return new HtmlString($"<form method=\"post\" action=\"{E(action)}\" class=\"d-inline\"{attrs}><input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"{E(token)}\"><button class=\"btn btn-{E(css)} btn-sm\" type=\"submit\">{E(label)}</button></form>");
    }

    public static string MaskIban(string? last4) => "AE** **** **** **** *** " + (last4 ?? "????");

    public static string Gateway(string provider, string mode) => provider == "Sandbox" ? "Sandbox (simulated)" : $"{provider} · {mode}";

    public static List<(string, string)> Opts(params string[] values) => values.Select(v => (v, v)).ToList();

    public static bool TryLocal(string? s, out DateTime local) =>
        DateTime.TryParseExact(s, new[] { "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out local);

    public static decimal? Dec(string? s) => decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;

    public static string FolderSize(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return "—";
            var bytes = new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
            return bytes > 1024 * 1024 ? $"{bytes / 1024d / 1024d:0.0} MB" : $"{bytes / 1024d:0.0} KB";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "Unavailable"; }
    }

    public static string Csv(string s) { var sb = new StringBuilder(s); return sb.ToString(); }
}
