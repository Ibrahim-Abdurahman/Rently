using System.Net;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Html;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Services;

namespace Rently.Areas.Admin;

/// <summary>Helpers shared by the admin marketplace/operations controllers.</summary>
public static class AdminOps
{
    /// <summary>Generic list view: PagedResult model, ViewData["Head"] (PageHead), ViewData["Table"], optional ViewData["Above"] HTML.</summary>
    public const string ListView = "~/Areas/Admin/Views/Dashboard/GenericList.cshtml";

    public static IReadOnlyList<(string Value, string Label)> Opts(params string[] values) => values.Select(v => (v, v)).ToList();
    public static IReadOnlyList<(string Value, string Label)> YesNo => new List<(string, string)> { ("1", "Yes"), ("0", "No") };
    public static IReadOnlyList<(string Value, string Label)> OwnerTypes => new List<(string, string)> { ("M", "Member-owned"), ("R", "Rently-owned") };

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    /// <summary>A small POST button (with antiforgery token) for use inside data-table action cells.</summary>
    public static IHtmlContent PostButton(HttpContext ctx, string action, string label, string css = "btn-light", string? confirm = null, string? reason = null, bool danger = false)
    {
        var token = ctx.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(ctx).RequestToken;
        var attrs = (confirm is null ? "" : $" data-confirm=\"{E(confirm)}\"") + (reason is null ? "" : $" data-reason=\"{E(reason)}\"") + (danger ? " data-danger" : "");
        return new HtmlString($"<form method=\"post\" action=\"{E(action)}\" class=\"d-inline\"{attrs}><input type=\"hidden\" name=\"__RequestVerificationToken\" value=\"{E(token)}\"><button type=\"submit\" class=\"btn btn-sm {E(css)}\">{E(label)}</button></form>");
    }

    public static IHtmlContent Link(string href, string label, string css = "btn btn-light btn-sm") => new HtmlString($"<a class=\"{E(css)}\" href=\"{E(href)}\">{E(label)}</a>");

    public static PageHead Head(string title, string? sub, string section, string? sectionHref = null, IHtmlContent? actions = null) =>
        new(title, sub, sectionHref is null ? new[] { new Crumb("Admin", "/admin"), new Crumb(section) } : new[] { new Crumb("Admin", "/admin"), new Crumb(section, sectionHref), new Crumb(title) }, actions);

    /// <summary>Changes a listing's status with history and audit.</summary>
    public static async Task ChangeListingStatusAsync(IDb db, IAuditService audit, int listingId, string newStatus, string? reason, Actor actor, DbTx? tx = null)
    {
        var l = await db.QuerySingleAsync("SELECT Status, PublicRef FROM dbo.Listings WHERE ListingId = @listingId", new { listingId }, tx) ?? throw new BusinessException("Listing not found.");
        var old = l.Str("Status");
        if (old == newStatus) return;
        await db.ExecuteAsync(@"UPDATE dbo.Listings SET Status = @newStatus, StatusReason = @reason, UpdatedUtc = SYSUTCDATETIME(),
                                PublishedUtc = CASE WHEN @newStatus = N'Published' AND PublishedUtc IS NULL THEN SYSUTCDATETIME() ELSE PublishedUtc END WHERE ListingId = @listingId",
            new { listingId, newStatus, reason }, tx);
        await db.ExecuteAsync(@"INSERT INTO dbo.ListingStatusHistory (ListingId, OldStatus, NewStatus, Reason, ActorType, ActorId, ActorName) VALUES (@listingId, @old, @newStatus, @reason, @t, @id, @name)",
            new { listingId, old, newStatus, reason, t = actor.Type, id = actor.Id, name = actor.Name }, tx);
        await audit.LogAsync("Listing status changed", "Listings", l.Str("PublicRef"), old, newStatus + (reason is null ? "" : " – " + reason), tx: tx);
    }

    public static string Clean(string? s, int max) => Validation.Clean(s, max);
}
