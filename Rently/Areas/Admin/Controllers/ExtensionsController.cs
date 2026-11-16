using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

[Route("admin/extensions")]
public sealed class ExtensionsController : AdminBaseController
{
    private readonly IBookingService _bookings;
    public ExtensionsController(IBookingService bookings) { _bookings = bookings; }

    [HttpGet("")]
    [RequirePermission("Extensions.View")]
    public async Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Extensions",
            Select = @"SELECT e.ExtensionId, e.BookingId, e.OldEndUtc, e.RequestedEndUtc, e.ExtraDays, e.ExtraAmount + e.VatAmount AS Amount, e.Status, e.RequestedUtc, e.Message, e.DecisionReason,
                       b.BookingRef, b.OwnerType, l.Name AS ListingName, u.FullName AS RenterName, COALESCE(mp.DisplayName, N'Rently') AS OwnerName, N'EX-' + CAST(e.ExtensionId AS nvarchar(10)) AS Ref
                       FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                       LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId",
            Columns = new[]
            {
                new Col("Ref", "Request"), new Col("BookingRef", "Booking", LinkFormat: "/admin/bookings/{BookingId}"), new Col("ListingName", "Item"), new Col("RenterName", "Renter"), new Col("OwnerName", "Owner"),
                new Col("OldEndUtc", "Current return", ColKind.DateTime), new Col("RequestedEndUtc", "Requested return", ColKind.DateTime), new Col("Amount", "Extra incl. VAT", ColKind.Money), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "b.BookingRef", "l.Name", "u.FullName" },
            Filters = new[] { new Filter("owner", "Ownership", "b.OwnerType", OwnerTypes) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("pending", "Pending", new[] { "Pending" }), new StatusTab("approved", "Awaiting payment", new[] { "Approved" }),
                           new StatusTab("paid", "Paid", new[] { "Paid" }), new StatusTab("closed", "Declined / cancelled", new[] { "Rejected", "Cancelled" }) },
            DefaultSort = "x.RequestedUtc DESC",
        };
        var ctx = HttpContext;
        var canDecide = await Can("Extensions.Approve");
        ViewData["Head"] = Head("Extensions", "Requests to keep an item longer. Rently-owned requests are approved automatically; staff can decide member requests on the owner's behalf.", "Extensions");
        ViewData["Table"] = new TableOptions
        {
            EmptyIcon = "calendar-plus", EmptyTitle = "No extension requests",
            Actions = r => r.Str("Status") != "Pending" || !canDecide ? HtmlString.Empty : new HtmlContentBuilder()
                .AppendHtml(PostButton(ctx, $"/admin/extensions/{r.Int("ExtensionId")}/decide?approve=true", "Approve", "btn-primary", "Approve this extension? The renter is asked to pay the extra amount."))
                .AppendHtml(" ")
                .AppendHtml(PostButton(ctx, $"/admin/extensions/{r.Int("ExtensionId")}/decide?approve=false", "Decline", "btn-outline-danger", "Decline this extension?", "Reason shown to the renter", true)),
        };
        return await ListPage(def, ListView, null, "Extensions");
    }

    [HttpPost("{id:int}/decide")]
    [RequirePermission("Extensions.Approve")]
    public Task<IActionResult> Decide(int id, [FromQuery] bool approve, string? reason) =>
        Try(() => _bookings.DecideExtensionAsync(id, approve, reason, CurrentActor, null), approve ? "Extension approved. The renter has been asked to pay." : "Extension declined.", "/admin/extensions");
}
