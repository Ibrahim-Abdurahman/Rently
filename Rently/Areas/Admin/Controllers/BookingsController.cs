using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class BookingDetailModel
{
    public required Row Booking { get; init; }
    public List<Row> History { get; init; } = new();
    public List<Row> Payments { get; init; } = new();
    public List<Row> Refunds { get; init; } = new();
    public Row? Deposit { get; init; }
    public List<Row> DepositTx { get; init; } = new();
    public Row? Earning { get; init; }
    public List<Row> Commission { get; init; } = new();
    public List<Row> Handovers { get; init; } = new();
    public List<Row> Reports { get; init; } = new();
    public List<Row> ReportPhotos { get; init; } = new();
    public List<Row> Extensions { get; init; } = new();
    public List<Row> Disputes { get; init; } = new();
    public List<Row> Cases { get; init; } = new();
    public List<Row> Notes { get; init; } = new();
    public List<Row> Invoices { get; init; } = new();
    public Pricing.RefundSplit? CancelPreview { get; init; }
}

[Route("admin/bookings")]
public sealed class BookingsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IBookingService _bookings;
    private readonly IPdfService _pdf;
    public BookingsController(IDb db, IAuditService audit, IBookingService bookings, IPdfService pdf) { _db = db; _audit = audit; _bookings = bookings; _pdf = pdf; }

    public static ListDef ListDefinition(string? where = null, string name = "Bookings", string[]? emirates = null, string regionLabel = "Emirate") => new()
    {
        Name = name,
        Select = @"SELECT b.BookingId, b.BookingRef, b.Status, b.PaymentStatus, b.OwnerType, b.StartUtc, b.EndUtc, b.TotalAmount, b.DepositAmount, b.CommissionAmount, b.CreatedUtc, b.LateFeeAmount,
                   l.Name AS ListingName, l.PublicRef, l.Emirate, u.FullName AS RenterName, u.Mobile AS RenterMobile, u.ProfileFileId AS RenterPhoto, COALESCE(mp.DisplayName, rl.Name, N'Rently') AS OwnerName,
                   img.FileId AS Img, img.StaticPath AS ImgPath
                   FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                   LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = b.RentlyLocationId
                   OUTER APPLY (SELECT TOP 1 FileId, StaticPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img",
        Where = where,
        Columns = new[]
        {
            new Col("BookingRef", "Booking"), new Col("ListingName", "Item", ColKind.Item, SubKey: "OwnerName", ImageKey: "Img"),
            new Col("RenterName", "Renter", ColKind.Person, SubKey: "RenterMobile", ImageKey: "RenterPhoto"), new Col("OwnerType", "Ownership", ColKind.Ownership),
            new Col("StartUtc", "Pickup", ColKind.DateTime), new Col("EndUtc", "Return", ColKind.DateTime), new Col("TotalAmount", "Total", ColKind.Money), new Col("Status", "Status", ColKind.Status),
        },
        SearchSql = new[] { "b.BookingRef", "l.Name", "u.FullName", "u.Email", "u.Mobile", "mp.DisplayName" },
        Filters = new[] { new Filter("owner", "Ownership", "b.OwnerType", OwnerTypes), new Filter("emirate", regionLabel, "l.Emirate", Opts(emirates ?? SettingsCatalog.Emirates)) },
        StatusSql = "Status",
        Tabs = new[]
        {
            new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("payment", "Pending payment", new[] { "Pending Payment" }), new StatusTab("owner", "Awaiting owner", new[] { "Pending Owner Approval" }),
            new StatusTab("upcoming", "Upcoming", new[] { "Confirmed", "Ready for Pickup" }), new StatusTab("active", "Active", new[] { "Active Rental", "Collected", "Return Due", "Extension Requested" }),
            new StatusTab("overdue", "Overdue", new[] { "Overdue" }), new StatusTab("returned", "Returned", new[] { "Returned" }), new StatusTab("completed", "Completed", new[] { "Completed" }),
            new StatusTab("cancelled", "Cancelled / refunded", new[] { "Cancelled", "Cancellation Requested", "Rejected", "Expired", "Refund Pending", "Refunded" }), new StatusTab("disputed", "Disputed", new[] { "Disputed" }),
        },
        DefaultSort = "x.CreatedUtc DESC",
        DateSql = "b.StartUtc",
    };

    [HttpGet("")]
    [RequirePermission("Bookings.View")]
    public Task<IActionResult> Index()
    {
        ViewData["Head"] = Head("Bookings", "Every booking on the marketplace. Date filter applies to pickup date.", "Bookings");
        ViewData["Table"] = new TableOptions { RowHref = "/admin/bookings/{BookingId}", SearchPlaceholder = "Ref, item, renter, owner…", EmptyIcon = "journal-text" };
        return ListPage(ListDefinition(emirates: Emirates(), regionLabel: RegionLabel), ListView, null, "Bookings");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Bookings.View")]
    public async Task<IActionResult> Details(int id)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName, l.PublicRef, l.ListingId, u.FullName AS RenterName, u.Email AS RenterEmail, u.Mobile AS RenterMobile, u.IdentityVerified,
                                             mp.DisplayName AS OwnerName, ou.Email AS OwnerEmail, ou.Mobile AS OwnerMobile, rl.Name AS LocationName
                                             FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                                             LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId LEFT JOIN dbo.Users ou ON ou.UserId = b.OwnerUserId LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = b.RentlyLocationId
                                             WHERE b.BookingId = @id", new { id });
        if (b is null) return NotFound();
        var fin = await Can("Payments.View");
        var dep = await _db.QuerySingleAsync("SELECT * FROM dbo.SecurityDeposits WHERE BookingId = @id", new { id });
        var reports = await _db.QueryAsync("SELECT * FROM dbo.BookingConditionReports WHERE BookingId = @id ORDER BY ReportId", new { id });
        return View(new BookingDetailModel
        {
            Booking = b,
            History = await _db.QueryAsync("SELECT * FROM dbo.BookingStatusHistory WHERE BookingId = @id ORDER BY Id", new { id }),
            Payments = fin ? await _db.QueryAsync("SELECT * FROM dbo.Payments WHERE BookingId = @id ORDER BY PaymentId", new { id }) : new(),
            Refunds = fin ? await _db.QueryAsync("SELECT * FROM dbo.Refunds WHERE BookingId = @id ORDER BY RefundId", new { id }) : new(),
            Deposit = dep,
            DepositTx = dep is null ? new() : await _db.QueryAsync("SELECT * FROM dbo.DepositTransactions WHERE DepositId = @d ORDER BY Id", new { d = dep.Int("DepositId") }),
            Earning = fin ? await _db.QuerySingleAsync("SELECT * FROM dbo.MemberEarnings WHERE BookingId = @id", new { id }) : null,
            Commission = fin ? await _db.QueryAsync("SELECT * FROM dbo.CommissionTransactions WHERE BookingId = @id ORDER BY Id", new { id }) : new(),
            Handovers = await _db.QueryAsync("SELECT * FROM dbo.BookingHandoverRecords WHERE BookingId = @id ORDER BY RecordId", new { id }),
            Reports = reports,
            ReportPhotos = reports.Count == 0 ? new() : await _db.QueryAsync("SELECT p.ReportId, p.FileId FROM dbo.ConditionReportPhotos p JOIN dbo.BookingConditionReports r ON r.ReportId = p.ReportId WHERE r.BookingId = @id", new { id }),
            Extensions = await _db.QueryAsync("SELECT * FROM dbo.BookingExtensions WHERE BookingId = @id ORDER BY ExtensionId DESC", new { id }),
            Disputes = await _db.QueryAsync("SELECT DisputeId, DisputeRef, DisputeType, ClaimAmount, Status, CreatedUtc, RaisedByType FROM dbo.Disputes WHERE BookingId = @id ORDER BY DisputeId DESC", new { id }),
            Cases = await _db.QueryAsync("SELECT CaseId, CaseRef, Kind, IssueType, Status, CreatedUtc FROM dbo.SupportCases WHERE BookingId = @id ORDER BY CaseId DESC", new { id }),
            Notes = await _db.QueryAsync("SELECT n.*, s.FullName FROM dbo.CaseNotes n JOIN dbo.StaffAccounts s ON s.StaffId = n.StaffId WHERE n.TargetType = N'Booking' AND n.TargetId = @id ORDER BY n.NoteId DESC", new { id }),
            Invoices = fin ? await _db.QueryAsync("SELECT InvoiceNo, TotalAmount, IssuedUtc FROM dbo.InvoiceRecords WHERE BookingId = @id", new { id }) : new(),
            CancelPreview = BookingStatus.IsCancellable(b.Str("Status")) || b.Str("Status") == BookingStatus.PendingPayment ? await _bookings.PreviewCancellationAsync(id, true) : null,
        });
    }

    private Task<IActionResult> Act(int id, Func<Task> work, string ok) => Try(work, ok, $"/admin/bookings/{id}");

    private async Task<bool> IsRentlyOwned(int id) => await _db.ScalarAsync<string>("SELECT OwnerType FROM dbo.Bookings WHERE BookingId = @id", new { id }) == "R";

    [HttpPost("{id:int}/ready")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Ready(int id)
    {
        if (!await IsRentlyOwned(id)) { FlashError("Only Rently-owned bookings are prepared by staff; the member marks theirs ready."); return Redirect($"/admin/bookings/{id}"); }
        return await Act(id, () => _bookings.MarkReadyAsync(id, CurrentActor, null), "Marked ready for pickup. The renter has been notified.");
    }

    [HttpPost("{id:int}/pickup")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Pickup(int id, string? condition, string? idCheck, string? accessories, string? notes)
    {
        if (!await IsRentlyOwned(id)) { FlashError("Staff confirm handovers for Rently-owned items only."); return Redirect($"/admin/bookings/{id}"); }
        if (string.IsNullOrWhiteSpace(idCheck)) { FlashError("Record how the renter's ID was checked."); return Redirect($"/admin/bookings/{id}"); }
        return await Act(id, () => _bookings.ConfirmHandoverAsync(id, "Pickup", "Staff", CurrentActor, condition, notes, accessories, idCheck), "Pickup confirmed by staff. The rental starts once the renter confirms too.");
    }

    [HttpPost("{id:int}/return")]
    [RequirePermission("Operations.Edit")]
    public async Task<IActionResult> Return(int id, string? condition, string? accessories, string? notes)
    {
        if (!await IsRentlyOwned(id)) { FlashError("Staff confirm returns for Rently-owned items only."); return Redirect($"/admin/bookings/{id}"); }
        if (string.IsNullOrWhiteSpace(condition)) { FlashError("Record the condition on return."); return Redirect($"/admin/bookings/{id}"); }
        return await Act(id, () => _bookings.ConfirmHandoverAsync(id, "Return", "Staff", CurrentActor, condition, notes, accessories, null), "Return confirmed. The deposit is released after the claim window unless a claim is opened.");
    }

    [HttpPost("{id:int}/cancel")]
    [RequirePermission("Bookings.Edit")]
    public Task<IActionResult> Cancel(int id, string? reason) =>
        Act(id, async () =>
        {
            // The reason is shown to the renter and owner, so require a real one (the prefix alone used to satisfy the service's check).
            if (Clean(reason, 500).Length < 10) throw new BusinessException("Enter a reason of at least 10 characters. It is shared with the renter and owner.");
            await _bookings.CancelAsync(id, CurrentActor, "Cancelled by Rently: " + Clean(reason, 500), byOwnerOrAdmin: true);
        }, "Booking cancelled. A full refund and the deposit have been queued for the gateway.");

    [HttpPost("{id:int}/no-show")]
    [RequirePermission("Bookings.Edit")]
    public Task<IActionResult> NoShow(int id, string? reason) =>
        Act(id, () => _bookings.OwnerNoShowAsync(id, CurrentActor, Clean(reason, 500)),
            "Owner no-show recorded. The rental is cancelled and a full refund, deposit included, has been queued.");

    [HttpPost("{id:int}/decide")]
    [RequirePermission("Bookings.Approve")]
    public Task<IActionResult> Decide(int id, bool approve, string? reason) =>
        Act(id, () => _bookings.OwnerDecisionAsync(id, approve, reason, CurrentActor, null), approve ? "Request accepted on the owner's behalf." : "Request declined and refunded.");

    [HttpPost("{id:int}/note")]
    [RequirePermission("Bookings.Edit")]
    public async Task<IActionResult> Note(int id, string? body)
    {
        body = Clean(body, 2000);
        if (body.Length < 3) { FlashError("Write a note."); return Redirect($"/admin/bookings/{id}"); }
        var refName = await _db.ScalarAsync<string>("SELECT BookingRef FROM dbo.Bookings WHERE BookingId = @id", new { id });
        if (refName is null) return NotFound();
        await _db.ExecuteAsync("INSERT INTO dbo.CaseNotes (TargetType, TargetId, StaffId, Body) VALUES (N'Booking', @id, @sid, @body)", new { id, sid = StaffId, body });
        await _audit.LogAsync("Added booking note", "Bookings", refName, null, body);
        Flash("Note added.");
        return Redirect($"/admin/bookings/{id}#notes");
    }

    [HttpGet("{id:int}/receipt")]
    [RequirePermission("Bookings.View")]
    public async Task<IActionResult> Receipt(int id)
    {
        var pdf = await _pdf.BookingReceiptAsync(id, null, null);
        if (pdf is null) { FlashError("A receipt is available once the booking has been paid."); return Redirect($"/admin/bookings/{id}"); }
        await _audit.LogAsync("Downloaded booking receipt", "Bookings", "BK-" + id);
        return File(pdf, "application/pdf", $"receipt-BK-{id}.pdf");
    }
}
