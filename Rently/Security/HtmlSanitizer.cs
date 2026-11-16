using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rently.Security;

/// <summary>
/// Allow-list HTML sanitizer for CMS content. It does not "clean" the input in place; it re-emits only allowed tags
/// with allowed attributes, and every text node is HTML-encoded. Anything else (script, style, iframe, event handlers,
/// javascript: URLs) is dropped.
/// </summary>
public static partial class HtmlSanitizer
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    { "p", "br", "h2", "h3", "h4", "strong", "b", "em", "i", "u", "ul", "ol", "li", "a", "blockquote", "hr", "table", "thead", "tbody", "tr", "th", "td", "span" };
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase) { "br", "hr" };
    private static readonly HashSet<string> DropWithContent = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "iframe", "object", "embed", "noscript", "template", "svg", "math", "textarea", "select" };

    [GeneratedRegex(@"<!--.*?-->|<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>|([^<]+)|(<)", RegexOptions.Singleline)]
    private static partial Regex TokenRx();
    [GeneratedRegex(@"href\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase)]
    private static partial Regex HrefRx();

    public static string Sanitize(string? html)
    {
        if (string.IsNullOrEmpty(html)) return "";
        var sb = new StringBuilder(html.Length);
        var open = new Stack<string>();
        string? dropping = null;
        foreach (Match m in TokenRx().Matches(html))
        {
            if (m.Value.StartsWith("<!--", StringComparison.Ordinal)) continue;
            if (m.Groups[4].Success || m.Groups[5].Success)
            {
                if (dropping is null) sb.Append(WebUtility.HtmlEncode(WebUtility.HtmlDecode(m.Value)));
                continue;
            }
            var closing = m.Groups[1].Value == "/";
            var tag = m.Groups[2].Value.ToLowerInvariant();
            if (dropping is not null)
            {
                if (closing && tag == dropping) dropping = null;
                continue;
            }
            if (DropWithContent.Contains(tag)) { if (!closing && !m.Groups[3].Value.TrimEnd().EndsWith('/')) dropping = tag; continue; }
            if (!Allowed.Contains(tag)) continue;
            if (closing)
            {
                if (Void.Contains(tag) || !open.Contains(tag)) continue;
                while (open.Count > 0) { var t = open.Pop(); sb.Append("</").Append(t).Append('>'); if (t == tag) break; }
                continue;
            }
            if (Void.Contains(tag)) { sb.Append('<').Append(tag).Append('>'); continue; }
            sb.Append('<').Append(tag);
            if (tag == "a")
            {
                var hm = HrefRx().Match(m.Groups[3].Value);
                var href = hm.Success ? WebUtility.HtmlDecode(hm.Groups[1].Success ? hm.Groups[1].Value : hm.Groups[2].Success ? hm.Groups[2].Value : hm.Groups[3].Value).Trim() : "";
                if (IsSafeUrl(href)) sb.Append(" href=\"").Append(WebUtility.HtmlEncode(href)).Append('"');
                if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase)) sb.Append(" rel=\"noopener nofollow\" target=\"_blank\"");
            }
            sb.Append('>');
            open.Push(tag);
        }
        while (open.Count > 0) sb.Append("</").Append(open.Pop()).Append('>');
        return sb.ToString();
    }

    public static bool IsSafeUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var compact = new string(url.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray());
        if (compact.StartsWith('/') && !compact.StartsWith("//", StringComparison.Ordinal)) return true;
        if (compact.StartsWith('#')) return true;
        return Uri.TryCreate(compact, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeMailto);
    }

    /// <summary>Local redirect check for return URLs (prevents open redirects).</summary>
    public static bool IsLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url) && url[0] == '/' && (url.Length == 1 || (url[1] != '/' && url[1] != '\\')) && !url.Contains("://", StringComparison.Ordinal);
}
