using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Html;
using Rently.Data;

namespace Rently.Infrastructure;

/// <summary>Small HTML building blocks shared by every view. All text is HTML-encoded.</summary>
public static class UI
{
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
    /// <summary>Translated + encoded. Labels passed to UI helpers are English keys; Arabic comes from Resources/ar.</summary>
    private static string TE(string? s) => WebUtility.HtmlEncode(Loc.Current.Msg(s));
    private static HtmlString H(string s) => new(s);

    /// <summary>Renders admin/owner-authored rich text safely: re-sanitised to the allow-list every time it is
    /// shown, so legacy plain text, location-sourced snapshots and stored HTML are all XSS-safe. Plain text with
    /// &lt; or &amp; is encoded by the sanitiser and still reads correctly.</summary>
    public static HtmlString Html(string? raw) => H(Rently.Security.HtmlSanitizer.Sanitize(raw));

    public static HtmlString Status(string? label) => H($"<span class=\"status status-{Tone.Of(label)}\">{E(Loc.Current[label ?? ""])}</span>");

    public static HtmlString Owner(string? ownerType) => ownerType == "R"
        ? H("<span class=\"owner-tag is-rently\"><img src=\"/images/logo/rently-mark.png\" alt=\"\">" + E(Loc.Current["Rently-owned"]) + "</span>")
        : H("<span class=\"owner-tag\"><i class=\"bi bi-person\"></i>" + E(Loc.Current["Member-owned"]) + "</span>");

    public static HtmlString Rating(decimal rating, int count) => rating <= 0
        ? H("<span class=\"text-muted small\">" + E(Loc.Current["No ratings yet"]) + "</span>")
        : H($"<span class=\"rating\"><i class=\"bi bi-star-fill\"></i>{rating.ToString("0.0", CultureInfo.InvariantCulture)} <span class=\"text-muted fw-normal\">({count})</span></span>");

    public static HtmlString Stars(int n) => H("<span class=\"rating\">" + string.Concat(Enumerable.Range(1, 5).Select(i => i <= n ? "<i class=\"bi bi-star-fill\"></i>" : "<i class=\"bi bi-star\"></i>")) + "</span>");

    public static HtmlString Kpi(string label, string value, string? sub = null, string? href = null, string? icon = null)
    {
        var inner = $"<div class=\"kpi-label\">{(icon is null ? "" : $"<i class=\"bi bi-{E(icon)}\"></i>")}{TE(label)}</div><div class=\"kpi-value\">{E(value)}</div>" + (sub is null ? "" : $"<div class=\"kpi-sub\">{TE(sub)}</div>");
        return H(href is null ? $"<div class=\"kpi\">{inner}</div>" : $"<a class=\"kpi\" href=\"{E(href)}\">{inner}</a>");
    }

    public static HtmlString Notice(string text, string kind = "info")
    {
        var icon = kind switch { "success" => "check-circle", "warning" => "exclamation-triangle", "danger" => "x-octagon", "private" => "lock", _ => "info-circle" };
        return H($"<div class=\"notice {E(kind)}\"><i class=\"bi bi-{icon}\"></i><div>{TE(text)}</div></div>");
    }

    public static HtmlString Empty(string icon, string title, string text, string? actionHref = null, string? actionLabel = null) =>
        H($"<div class=\"empty\"><div class=\"empty-icon\"><i class=\"bi bi-{E(icon)}\"></i></div><h3>{TE(title)}</h3><p>{TE(text)}</p>" +
          (actionHref is null ? "" : $"<a class=\"btn btn-primary btn-sm\" href=\"{E(actionHref)}\">{TE(actionLabel)}</a>") + "</div>");

    public static HtmlString Dl(params (string Label, string? Value)[] pairs) =>
        H("<dl class=\"dl-grid\">" + string.Concat(pairs.Select(p => $"<dt>{E(Loc.Current[p.Label])}</dt><dd>{(string.IsNullOrEmpty(p.Value) ? "—" : E(p.Value))}</dd>")) + "</dl>");

    /// <summary>Money ledger. Rows: label, amount text, optional css class (e.g. "muted", "neg").</summary>
    public static HtmlString Ledger(IEnumerable<(string Label, string Amount, string Css)> rows, (string Label, string Amount)? total = null)
    {
        var sb = new StringBuilder("<div class=\"ledger\">");
        foreach (var r in rows) sb.Append($"<div class=\"row-l {E(r.Css)}\"><span>{TE(r.Label)}</span><span>{E(r.Amount)}</span></div>");
        if (total is { } t) sb.Append($"<div class=\"row-l total\"><span>{TE(t.Label)}</span><span>{E(t.Amount)}</span></div>");
        return H(sb.Append("</div>").ToString());
    }

    public static HtmlString Held(string amount, string note, string title = "Security deposit") =>
        H($"<div class=\"held\"><div class=\"d-flex justify-content-between align-items-center\"><span class=\"held-title\"><i class=\"bi bi-shield-lock\"></i>{TE(title)}</span><span class=\"held-amount\">{E(amount)}</span></div><p>{TE(note)}</p></div>");

    public static HtmlString Timeline(IEnumerable<(string Title, string When, bool Done)> items) =>
        H("<ol class=\"timeline\">" + string.Concat(items.Select(i => $"<li class=\"{(i.Done ? "done" : "")}\"><strong>{TE(i.Title)}</strong><time>{E(i.When)}</time></li>")) + "</ol>");

    /// <summary>Chart rendered by site.js with Chart.js. Data is JSON in a data attribute (no inline script, CSP-safe).</summary>
    public static HtmlString Chart(string type, IEnumerable<string> labels, IEnumerable<(string Label, IEnumerable<decimal> Data)> datasets, bool money = false, int height = 260, string title = "Chart")
    {
        var cfg = JsonSerializer.Serialize(new { type, labels, datasets = datasets.Select(d => new { label = d.Label, data = d.Data }), money, legend = type == "doughnut" || datasets.Count() > 1 });
        return H($"<div class=\"chart-box\" style=\"height:{height}px\"><canvas data-chart=\"{E(cfg)}\" role=\"img\" aria-label=\"{E(title)}\"></canvas></div>");
    }

    public static string Initials(string? name)
    {
        var parts = (name ?? "?").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0][..1].ToUpperInvariant() : (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
    }

    /// <summary>Avatar: uploaded photo if present, otherwise initials.</summary>
    public static HtmlString Avatar(string? name, Guid? fileId = null, string css = "avatar") => fileId is { } f && f != Guid.Empty
        ? H($"<img class=\"{E(css)}\" src=\"/files/{f}\" alt=\"\">")
        : H($"<span class=\"{E(css)} avatar-initials\" aria-hidden=\"true\">{E(Initials(name))}</span>");

    /// <summary>Listing image URL: uploaded file or static path, with a neutral fallback.</summary>
    /// <summary>Listing photo URL; uploaded photos are served as a smaller copy (<paramref name="width"/> px wide at most).</summary>
    public static string ListingImage(Row r, string fileKey = "ImageFileId", string pathKey = "ImagePath", int width = 480) =>
        r.Has(fileKey) ? "/files/" + r.Guid(fileKey) + "?w=" + width : r.Has(pathKey) ? r.Str(pathKey) : "/images/categories/other.svg";

    public static string Qs(params (string Key, object? Value)[] kv) =>
        "?" + string.Join("&", kv.Where(k => k.Value is not null && k.Value.ToString() != "").Select(k => Uri.EscapeDataString(k.Key) + "=" + Uri.EscapeDataString(Convert.ToString(k.Value, CultureInfo.InvariantCulture) ?? "")));
}

public sealed record NavItem(string Label, string Icon, string Href, string? CountKey = null, string? Permission = null);
public sealed record NavGroup(string? Title, NavItem[] Items);

public static class Navigation
{
    public static readonly NavGroup[] Customer =
    {
        new(null, new[] { new NavItem("Dashboard", "speedometer2", "/customer"), new NavItem("Browse rentals", "search", "/browse") }),
        new("My rentals", new[] { new NavItem("All bookings", "bag-check", "/customer/bookings"), new NavItem("Upcoming pickups", "box-arrow-in-down", "/customer/bookings?status=upcoming", "c.pickups"),
            new NavItem("Active rentals", "box-arrow-up", "/customer/bookings?status=active", "c.active"), new NavItem("Favourites", "heart", "/customer/favourites") }),
        new("Money", new[] { new NavItem("Payments", "credit-card", "/customer/payments"), new NavItem("Refunds and deposits", "arrow-counterclockwise", "/customer/refunds") }),
        new("Inbox", new[] { new NavItem("Notifications", "bell", "/customer/notifications", "c.notifications"), new NavItem("Messages", "chat-dots", "/customer/messages", "c.messages"),
            new NavItem("Reviews", "star", "/customer/reviews"), new NavItem("Claims and issues", "exclamation-diamond", "/customer/issues") }),
        new("Account", new[] { new NavItem("Profile", "person", "/customer/profile"), new NavItem("Verification", "patch-check", "/customer/verification"),
            new NavItem("Security", "shield-lock", "/customer/security"), new NavItem("Notification settings", "gear", "/customer/settings") }),
    };

    public static readonly NavGroup[] Member =
    {
        new(null, new[] { new NavItem("Member dashboard", "speedometer2", "/member") }),
        new("Listings", new[] { new NavItem("My listings", "grid", "/member/listings"), new NavItem("Add new listing", "plus-square", "/member/listings/new"),
            new NavItem("Pickup locations", "geo-alt", "/member/locations") }),
        new("Rentals", new[] { new NavItem("Booking requests", "inbox", "/member/bookings?status=requests", "m.requests"), new NavItem("All bookings", "journal-check", "/member/bookings"),
            new NavItem("Handovers due", "box-arrow-up-right", "/member/bookings?status=handover", "m.handover"), new NavItem("Extensions", "calendar-plus", "/member/extensions", "m.extensions"),
            new NavItem("Claims", "exclamation-diamond", "/member/claims") }),
        new("Money", new[] { new NavItem("Earnings", "graph-up-arrow", "/member/earnings"), new NavItem("Payouts", "bank", "/member/payouts") }),
        new("Reputation", new[] { new NavItem("Reviews", "star", "/member/reviews"), new NavItem("Messages", "chat-dots", "/member/messages", "c.messages"),
            new NavItem("Notifications", "bell", "/member/notifications", "c.notifications") }),
        new("Account", new[] { new NavItem("Member profile", "person-badge", "/member/profile"), new NavItem("Bank account", "credit-card-2-back", "/member/bank") }),
    };

    public static readonly NavGroup[] Admin =
    {
        new(null, new[] { new NavItem("Dashboard", "speedometer2", "/admin", null, "Dashboard.View") }),
        new("Marketplace", new[] { new NavItem("Users", "people", "/admin/users", null, "Users.View"), new NavItem("Member applications", "person-badge", "/admin/members/applications", "a.applications", "Members.View"),
            new NavItem("Members", "person-check", "/admin/members", null, "Members.View"), new NavItem("ID verification", "patch-check", "/admin/users/documents", "a.documents", "Users.View"),
            new NavItem("Categories", "tags", "/admin/categories", null, "Categories.View"), new NavItem("All listings", "grid-3x3-gap", "/admin/listings", null, "Listings.View"),
            new NavItem("Listing approvals", "clipboard-check", "/admin/listings?status=pending", "a.listings", "Listings.View"), new NavItem("Rently inventory", "box-seam", "/admin/inventory", null, "Inventory.View"),
            new NavItem("Rently locations", "geo-alt", "/admin/locations", null, "Locations.View") }),
        new("Operations", new[] { new NavItem("Bookings", "journal-text", "/admin/bookings", null, "Bookings.View"), new NavItem("Pickups", "box-arrow-up-right", "/admin/operations/pickups", "a.pickups", "Operations.View"),
            new NavItem("Returns", "box-arrow-in-down-left", "/admin/operations/returns", null, "Operations.View"), new NavItem("Late returns", "alarm", "/admin/operations/late", "a.late", "Operations.View"),
            new NavItem("Extensions", "calendar-plus", "/admin/extensions", "a.extensions", "Extensions.View"), new NavItem("Disputes and claims", "exclamation-diamond", "/admin/disputes", "a.disputes", "Disputes.View"),
            new NavItem("Support cases", "life-preserver", "/admin/cases", "a.cases", "Operations.View") }),
        new("Finance", new[] { new NavItem("Payments", "credit-card-2-front", "/admin/payments", null, "Payments.View"), new NavItem("Refunds", "arrow-counterclockwise", "/admin/refunds", "a.refunds", "Refunds.View"),
            new NavItem("Security deposits", "shield-lock", "/admin/deposits", null, "Deposits.View"), new NavItem("Commission", "percent", "/admin/commissions", null, "Commissions.View"),
            new NavItem("Member earnings", "wallet2", "/admin/earnings", null, "Earnings.View"), new NavItem("Payouts", "bank", "/admin/payouts", "a.payouts", "Payouts.View") }),
        new("Content and communication", new[] { new NavItem("Reviews and reports", "star-half", "/admin/reviews", "a.reviews", "Reviews.View"), new NavItem("Messages", "chat-dots", "/admin/messages", null, "Messages.View"),
            new NavItem("Notifications", "bell", "/admin/notifications", null, "Notifications.View"), new NavItem("Website content", "window-sidebar", "/admin/cms", null, "Cms.View") }),
        new("Insights", new[] { new NavItem("Reports and analytics", "bar-chart-line", "/admin/reports", null, "Reports.View") }),
        new("System", new[] { new NavItem("Staff", "person-gear", "/admin/staff", null, "Staff.View"), new NavItem("Roles and permissions", "key", "/admin/roles", null, "Roles.View"),
            new NavItem("Settings", "sliders", "/admin/settings/general", null, "Settings.View"), new NavItem("Audit logs", "clock-history", "/admin/audit", null, "AuditLogs.View"),
            new NavItem("Security events", "shield-exclamation", "/admin/audit/security", null, "AuditLogs.View") }),
    };
}
