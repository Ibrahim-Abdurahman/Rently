using Microsoft.AspNetCore.Html;
using Rently.Data;

namespace Rently.Models;

public sealed record Crumb(string Label, string? Href = null);

/// <summary>Page header: title, subtitle, breadcrumbs and an optional actions slot (pre-built HTML).</summary>
public sealed record PageHead(string Title, string? Subtitle = null, IReadOnlyList<Crumb>? Crumbs = null, IHtmlContent? Actions = null);

/// <summary>Options for the shared _DataTable partial (pass in ViewData["Table"]).</summary>
public sealed class TableOptions
{
    /// <summary>Row link, e.g. "/admin/bookings/{BookingId}". Placeholders are column aliases; values are URL-escaped.</summary>
    public string? RowHref { get; init; }
    /// <summary>Extra HTML for the last column (buttons, forms). Rendered per row.</summary>
    public Func<Row, IHtmlContent>? Actions { get; init; }
    public bool Exports { get; init; } = true;
    public string SearchPlaceholder { get; init; } = "Search…";
    public string EmptyTitle { get; init; } = "Nothing here yet";
    public string EmptyText { get; init; } = "Try a different search or clear the filters.";
    public string EmptyIcon { get; init; } = "inbox";
    public IHtmlContent? ToolbarExtra { get; init; }
}
