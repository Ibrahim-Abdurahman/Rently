using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin;

[Route("admin/payments")]
public sealed class PaymentsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IAuditService _audit;
    public PaymentsController(IDb db, IAuditService audit) { _db = db; _audit = audit; }

    public static ListDef Def => new()
    {
        Name = "Payments",
        Select = @"SELECT p.PaymentId, p.PaymentRef, p.BookingId, b.BookingRef, u.FullName AS Renter, u.ProfileFileId AS RenterPhoto, p.Purpose, p.Amount, p.RentPortion, p.DepositPortion,
                   CASE WHEN p.Provider = N'Sandbox' THEN N'Sandbox (simulated)' ELSE p.Provider + N' · ' + p.Mode END AS Gateway, p.Status, p.PaidUtc, p.CreatedUtc
                   FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId JOIN dbo.Users u ON u.UserId = b.RenterUserId",
        Columns = new[]
        {
            new Col("PaymentRef", "Payment", LinkFormat: "/admin/payments/{PaymentId}"),
            new Col("BookingRef", "Booking", LinkFormat: "/admin/bookings/{BookingId}"),
            new Col("Renter", "Renter", ColKind.Person, ImageKey: "RenterPhoto"),
            new Col("Purpose", "Purpose"),
            new Col("Amount", "Amount", ColKind.Money),
            new Col("RentPortion", "Rental", ColKind.Money),
            new Col("DepositPortion", "Deposit", ColKind.Money),
            new Col("Gateway", "Gateway"),
            new Col("Status", "Status", ColKind.Status),
            new Col("PaidUtc", "Paid", ColKind.DateTime),
        },
        SearchSql = new[] { "p.PaymentRef", "b.BookingRef", "u.FullName", "u.Email", "p.ProviderPaymentId" },
        Filters = new[] { new Filter("provider", "Provider", "p.Provider", Fin.Opts("Stripe", "Sandbox")), new Filter("mode", "Mode", "p.Mode", Fin.Opts("Test", "Live")), new Filter("purpose", "Purpose", "p.Purpose", Fin.Opts("Booking", "Extension")) },
        StatusSql = "Status",
        Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("successful", "Successful", new[] { "Successful" }), new StatusTab("pending", "Pending", new[] { "Pending" }),
            new StatusTab("failed", "Failed", new[] { "Failed" }), new StatusTab("cancelled", "Cancelled", new[] { "Cancelled" }), new StatusTab("refunded", "Refunded", new[] { "Refunded", "Partially refunded" }) },
        DateSql = "p.CreatedUtc",
        DefaultSort = "x.CreatedUtc DESC",
    };

    [HttpGet("")]
    [RequirePermission("Payments.View")]
    public async Task<IActionResult> Index()
    {
        var k = await _db.QuerySingleAsync(@"SELECT
            SUM(CASE WHEN Status IN (N'Successful', N'Partially refunded', N'Refunded') AND PaidUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN Amount ELSE 0 END) AS Collected,
            SUM(CASE WHEN Status IN (N'Successful', N'Partially refunded', N'Refunded') AND PaidUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN DepositPortion ELSE 0 END) AS Deposits,
            SUM(CASE WHEN Status = N'Failed' AND CreatedUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN 1 ELSE 0 END) AS Failed,
            SUM(CASE WHEN Status = N'Pending' THEN 1 ELSE 0 END) AS Pending FROM dbo.Payments");
        ViewData["Head"] = new PageHead("Payments", "Every payment taken through the gateway. A payment is only marked successful by a verified webhook or a server-side check.",
            new[] { Fin.Home, new Crumb("Payments") }, Fin.Links(("Webhook events", "/admin/payments/webhooks", "light")));
        ViewData["Above"] = Fin.Kpis(UI.Kpi("Collected (30 days)", Fmt.Money(k?.Dec("Collected") ?? 0), "incl. deposits", icon: "cash-stack"),
            UI.Kpi("Deposits collected (30 days)", Fmt.Money(k?.Dec("Deposits") ?? 0), "held, not revenue", icon: "shield-lock"),
            UI.Kpi("Failed (30 days)", (k?.Int("Failed") ?? 0).ToString(), href: "/admin/payments?status=failed", icon: "x-circle"),
            UI.Kpi("Awaiting gateway", (k?.Int("Pending") ?? 0).ToString(), href: "/admin/payments?status=pending", icon: "hourglass-split"));
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search payment, booking, renter…", EmptyTitle = "No payments yet", EmptyIcon = "credit-card" };
        return await ListPage(Def, Fin.ListView, title: "Payments");
    }

    private Fmt Fmt => HttpContext.RequestServices.GetRequiredService<Fmt>();

    [HttpGet("{id:int}")]
    [RequirePermission("Payments.View")]
    public async Task<IActionResult> Detail(int id)
    {
        var p = await _db.QuerySingleAsync(@"SELECT p.*, b.BookingRef, b.Status AS BookingStatus, b.TotalAmount, b.DepositAmount, u.FullName AS Renter, u.Email AS RenterEmail, l.Name AS ListingName
            FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId JOIN dbo.Users u ON u.UserId = b.RenterUserId JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE p.PaymentId = @id", new { id });
        if (p is null) return NotFound();
        var m = new FinDetail
        {
            Main = p,
            Lists =
            {
                ["tx"] = await _db.QueryAsync("SELECT * FROM dbo.PaymentTransactions WHERE PaymentId = @id ORDER BY Id", new { id }),
                ["refunds"] = await _db.QueryAsync("SELECT RefundId, RefundRef, Kind, Amount, Status, Reason, CreatedUtc, CompletedUtc FROM dbo.Refunds WHERE PaymentId = @id ORDER BY RefundId", new { id }),
                ["invoices"] = await _db.QueryAsync("SELECT InvoiceNo, NetAmount, VatAmount, TotalAmount, IssuedUtc FROM dbo.InvoiceRecords WHERE PaymentId = @id", new { id }),
            }
        };
        return View("~/Areas/Admin/Views/Payments/Detail.cshtml", m);
    }

    [HttpGet("{id:int}/receipt")]
    [RequirePermission("Payments.View")]
    public async Task<IActionResult> Receipt(int id, [FromServices] IPdfService pdf)
    {
        var bookingId = await _db.ScalarAsync<int?>("SELECT BookingId FROM dbo.Payments WHERE PaymentId = @id", new { id });
        if (bookingId is null) return NotFound();
        var bytes = await pdf.BookingReceiptAsync(bookingId.Value, null, null);
        if (bytes is null) { FlashError("A receipt is available once the booking has been paid."); return LocalRedirect($"/admin/payments/{id}"); }
        await _audit.LogAsync("Downloaded receipt", "Payments", "P-" + id);
        return File(bytes, "application/pdf", $"receipt-{bookingId}.pdf");
    }

    [HttpPost("{id:int}/reconcile")]
    [RequirePermission("Payments.Edit")]
    public async Task<IActionResult> Reconcile(int id, string? settlementRef)
    {
        var refText = Validation.Clean(settlementRef, 60);
        if (refText.Length < 3) { FlashError("Enter the settlement or payout reference from the gateway report."); return LocalRedirect($"/admin/payments/{id}"); }
        var old = await _db.ScalarAsync<string>("SELECT SettlementRef FROM dbo.Payments WHERE PaymentId = @id", new { id });
        var n = await _db.ExecuteAsync("UPDATE dbo.Payments SET SettlementRef = @refText, ReconciledUtc = SYSUTCDATETIME() WHERE PaymentId = @id AND Status IN (N'Successful', N'Partially refunded', N'Refunded')", new { id, refText });
        if (n == 0) FlashError("Only completed payments can be reconciled.");
        else { await _audit.LogAsync("Reconciled payment", "Payments", "P-" + id, old, refText); Flash("Payment marked as reconciled."); }
        return LocalRedirect($"/admin/payments/{id}");
    }

    [HttpGet("webhooks")]
    [RequirePermission("Payments.View")]
    public Task<IActionResult> Webhooks()
    {
        var def = new ListDef
        {
            Name = "Webhook events",
            Select = "SELECT w.EventId, w.Provider, w.Type, w.ReceivedUtc, w.ProcessedUtc, w.Outcome, CASE WHEN w.ProcessedUtc IS NULL THEN N'Pending' ELSE N'Processed' END AS State FROM dbo.WebhookEvents w",
            Columns = new[] { new Col("EventId", "Event id"), new Col("Provider", "Provider"), new Col("Type", "Type"), new Col("State", "State", ColKind.Status), new Col("Outcome", "Outcome"),
                new Col("ReceivedUtc", "Received", ColKind.DateTime), new Col("ProcessedUtc", "Processed", ColKind.DateTime) },
            SearchSql = new[] { "w.EventId", "w.Type", "w.Outcome" },
            DateSql = "w.ReceivedUtc",
            DefaultSort = "x.ReceivedUtc DESC",
        };
        ViewData["Head"] = new PageHead("Webhook events", "Signed events received from Stripe. Each event id is processed once; duplicates are ignored.",
            new[] { Fin.Home, new Crumb("Payments", "/admin/payments"), new Crumb("Webhook events") });
        ViewData["Table"] = new TableOptions { EmptyTitle = "No webhook events received", EmptyText = "Configure the webhook in Stripe to point to /payments/webhook/stripe.", EmptyIcon = "broadcast" };
        return ListPage(def, Fin.ListView, title: "Webhook events");
    }
}

[Route("admin/refunds")]
public sealed class RefundsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IFinanceService _finance;
    private readonly IAuditService _audit;
    public RefundsController(IDb db, IFinanceService finance, IAuditService audit) { _db = db; _finance = finance; _audit = audit; }

    [HttpGet("")]
    [RequirePermission("Refunds.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Refunds",
            Select = @"SELECT r.RefundId, r.RefundRef, r.BookingId, b.BookingRef, u.FullName AS Renter, u.ProfileFileId AS RenterPhoto, r.Kind, r.Amount, r.RefundType, r.Reason, r.Status,
                       r.RequestedByType, r.CreatedUtc, r.CompletedUtc FROM dbo.Refunds r JOIN dbo.Bookings b ON b.BookingId = r.BookingId JOIN dbo.Users u ON u.UserId = b.RenterUserId",
            Columns = new[]
            {
                new Col("RefundRef", "Refund", LinkFormat: "/admin/refunds/{RefundId}"), new Col("BookingRef", "Booking", LinkFormat: "/admin/bookings/{BookingId}"),
                new Col("Renter", "Renter", ColKind.Person, ImageKey: "RenterPhoto"), new Col("Kind", "Kind"), new Col("Amount", "Amount", ColKind.Money), new Col("RefundType", "Type"),
                new Col("Reason", "Reason", Sortable: false), new Col("RequestedByType", "Requested by"), new Col("Status", "Status", ColKind.Status), new Col("CreatedUtc", "Created", ColKind.DateTime),
            },
            SearchSql = new[] { "b.BookingRef", "u.FullName", "r.Reason", "r.ProviderRefundId" },
            Filters = new[] { new Filter("kind", "Kind", "r.Kind", Fin.Opts("Rental", "Deposit", "Extension")) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("requested", "Needs approval", new[] { "Requested" }), new StatusTab("pending", "Sending", new[] { "Pending" }),
                new StatusTab("completed", "Completed", new[] { "Completed" }), new StatusTab("failed", "Failed", new[] { "Failed" }), new StatusTab("rejected", "Rejected", new[] { "Rejected" }) },
            DateSql = "r.CreatedUtc",
            DefaultSort = "x.CreatedUtc DESC",
        };
        ViewData["Head"] = new PageHead("Refunds", "Rental refunds and deposit returns. Pending refunds are sent to the gateway automatically within a minute.", new[] { Fin.Home, new Crumb("Refunds") });
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search booking, renter, reason…", EmptyTitle = "No refunds", EmptyIcon = "arrow-counterclockwise" };
        return ListPage(def, Fin.ListView, title: "Refunds");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Refunds.View")]
    public async Task<IActionResult> Detail(int id)
    {
        var r = await _db.QuerySingleAsync(@"SELECT r.*, b.BookingRef, b.TotalAmount, b.DepositAmount, u.FullName AS Renter, p.PaymentRef, p.Provider, p.Mode, s.FullName AS DecidedByName
            FROM dbo.Refunds r JOIN dbo.Bookings b ON b.BookingId = r.BookingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
            LEFT JOIN dbo.Payments p ON p.PaymentId = r.PaymentId LEFT JOIN dbo.StaffAccounts s ON s.StaffId = r.DecidedBy WHERE r.RefundId = @id", new { id });
        if (r is null) return NotFound();
        ViewData["CanApprove"] = await Can("Refunds.Approve");
        ViewData["CanEdit"] = await Can("Refunds.Edit");
        return View("~/Areas/Admin/Views/Refunds/Detail.cshtml", new FinDetail { Main = r });
    }

    [HttpGet("new")]
    [RequirePermission("Refunds.Create")]
    public async Task<IActionResult> New(int bookingId)
    {
        // Refunds are always for a booking; opened without one, explain where to start instead of showing "Page not found".
        if (bookingId <= 0) { FlashError("Open the booking you want to refund and choose “Refund” there."); return Redirect("/admin/bookings"); }
        var b = await _db.QuerySingleAsync(@"SELECT b.BookingId, b.BookingRef, b.TotalAmount, b.DepositAmount, b.PaymentStatus, b.Status, u.FullName AS Renter,
            (SELECT COALESCE(SUM(Amount), 0) FROM dbo.Refunds r WHERE r.BookingId = b.BookingId AND r.Kind = N'Rental' AND r.Status IN (N'Requested', N'Pending', N'Completed')) AS Refunded
            FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.RenterUserId WHERE b.BookingId = @bookingId", new { bookingId });
        if (b is null) return NotFound();
        return View("~/Areas/Admin/Views/Refunds/New.cshtml", new FinDetail { Main = b });
    }

    [HttpPost("new")]
    [RequirePermission("Refunds.Create")]
    public async Task<IActionResult> Create(int bookingId, string? amount, string? reason)
    {
        try
        {
            var id = await _finance.RequestManualRefundAsync(bookingId, Fin.Dec(amount) ?? 0, reason ?? "", CurrentActor);
            Flash("Refund recorded. Refunds above the approval limit wait for a second staff member.");
            return LocalRedirect($"/admin/refunds/{id}");
        }
        catch (BusinessException ex)
        {
            FlashError(ex.Message);
            return LocalRedirect($"/admin/refunds/new?bookingId={bookingId}");
        }
    }

    [HttpPost("{id:int}/approve")]
    [RequirePermission("Refunds.Approve")]
    public Task<IActionResult> Approve(int id) => Try(() => _finance.DecideRefundAsync(id, true, null, CurrentActor), "Refund approved and queued for the gateway.", $"/admin/refunds/{id}");

    [HttpPost("{id:int}/reject")]
    [RequirePermission("Refunds.Approve")]
    public Task<IActionResult> Reject(int id, string? reason) => Try(() => _finance.DecideRefundAsync(id, false, reason, CurrentActor), "Refund rejected.", $"/admin/refunds/{id}");

    [HttpPost("{id:int}/retry")]
    [RequirePermission("Refunds.Edit")]
    public async Task<IActionResult> Retry(int id)
    {
        var n = await _db.ExecuteAsync("UPDATE dbo.Refunds SET Status = N'Pending', ProviderRefundId = NULL WHERE RefundId = @id AND Status = N'Failed'", new { id });
        if (n == 0) FlashError("Only failed refunds can be retried.");
        else { await _audit.LogAsync("Retried refund", "Refunds", "RF-" + id, "Failed", "Pending"); Flash("Refund queued again."); }
        return LocalRedirect($"/admin/refunds/{id}");
    }
}

[Route("admin/deposits")]
public sealed class DepositsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IFinanceService _finance;
    public DepositsController(IDb db, IFinanceService finance) { _db = db; _finance = finance; }

    [HttpGet("")]
    [RequirePermission("Deposits.View")]
    public async Task<IActionResult> Index([FromServices] Fmt fmt)
    {
        var def = new ListDef
        {
            Name = "Security deposits",
            Select = @"SELECT d.DepositId, d.BookingId, b.BookingRef, u.FullName AS Renter, u.ProfileFileId AS RenterPhoto, l.Name AS Item, b.OwnerType, d.Amount, d.DeductedAmount, d.ReleasedAmount,
                       d.Amount - d.DeductedAmount - d.ReleasedAmount AS Remaining, d.Status, d.HeldUtc, d.ReleaseDueUtc, d.CreatedUtc
                       FROM dbo.SecurityDeposits d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Users u ON u.UserId = b.RenterUserId JOIN dbo.Listings l ON l.ListingId = b.ListingId",
            Columns = new[]
            {
                new Col("BookingRef", "Booking", LinkFormat: "/admin/deposits/{DepositId}"), new Col("Renter", "Renter", ColKind.Person, ImageKey: "RenterPhoto"), new Col("Item", "Item"),
                new Col("OwnerType", "Owner", ColKind.Ownership), new Col("Amount", "Deposit", ColKind.Money), new Col("DeductedAmount", "Deducted", ColKind.Money),
                new Col("ReleasedAmount", "Released", ColKind.Money), new Col("Remaining", "Held now", ColKind.Money), new Col("Status", "Status", ColKind.Status),
                new Col("ReleaseDueUtc", "Release due", ColKind.DateTime),
            },
            SearchSql = new[] { "b.BookingRef", "u.FullName", "l.Name" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("held", "Held", new[] { "Held" }), new StatusTab("refundable", "Awaiting release", new[] { "Refundable" }),
                new StatusTab("disputed", "Disputed", new[] { "Disputed" }), new StatusTab("released", "Released", new[] { "Released" }), new StatusTab("deducted", "Deducted", new[] { "Deducted", "Partially deducted" }) },
            DateSql = "d.CreatedUtc",
            DefaultSort = "x.CreatedUtc DESC",
        };
        var k = await _db.QuerySingleAsync(@"SELECT SUM(CASE WHEN Status IN (N'Held', N'Refundable', N'Disputed') THEN Amount - DeductedAmount - ReleasedAmount ELSE 0 END) AS Liability,
            SUM(CASE WHEN Status = N'Disputed' THEN 1 ELSE 0 END) AS Disputed, SUM(CASE WHEN Status = N'Refundable' AND ReleaseDueUtc <= SYSUTCDATETIME() THEN 1 ELSE 0 END) AS Due FROM dbo.SecurityDeposits");
        ViewData["Head"] = new PageHead("Security deposits", "Money held for renters. A liability — never revenue or commission.", new[] { Fin.Home, new Crumb("Security deposits") });
        ViewData["Above"] = Fin.Kpis(UI.Kpi("Total liability held", fmt.Money(k?.Dec("Liability") ?? 0), icon: "shield-lock"),
            UI.Kpi("Disputed", (k?.Int("Disputed") ?? 0).ToString(), href: "/admin/deposits?status=disputed", icon: "exclamation-diamond"),
            UI.Kpi("Release overdue", (k?.Int("Due") ?? 0).ToString(), "released by the background job", icon: "clock"));
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search booking, renter, item…", EmptyTitle = "No deposits", EmptyIcon = "shield-check" };
        return await ListPage(def, Fin.ListView, title: "Security deposits");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Deposits.View")]
    public async Task<IActionResult> Detail(int id)
    {
        var d = await _db.QuerySingleAsync(@"SELECT d.*, d.Amount - d.DeductedAmount - d.ReleasedAmount AS Remaining, b.BookingRef, b.Status AS BookingStatus, b.OwnerType, b.LateFeeAmount, b.ReturnedUtc,
            u.FullName AS Renter, l.Name AS Item, COALESCE(mp.DisplayName, N'Rently') AS OwnerName
            FROM dbo.SecurityDeposits d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Users u ON u.UserId = b.RenterUserId JOIN dbo.Listings l ON l.ListingId = b.ListingId
            LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId WHERE d.DepositId = @id", new { id });
        if (d is null) return NotFound();
        var m = new FinDetail
        {
            Main = d,
            Lists =
            {
                ["tx"] = await _db.QueryAsync("SELECT t.*, x.DisputeRef FROM dbo.DepositTransactions t LEFT JOIN dbo.Disputes x ON x.DisputeId = t.DisputeId WHERE t.DepositId = @id ORDER BY t.Id", new { id }),
                ["refunds"] = await _db.QueryAsync("SELECT RefundId, RefundRef, Amount, Status, CreatedUtc FROM dbo.Refunds WHERE BookingId = @b AND Kind = N'Deposit' ORDER BY RefundId", new { b = d.Int("BookingId") }),
            }
        };
        ViewData["CanSettle"] = await Can("Deposits.Approve");
        return View("~/Areas/Admin/Views/Deposits/Detail.cshtml", m);
    }

    [HttpPost("{id:int}/settle")]
    [RequirePermission("Deposits.Approve")]
    public async Task<IActionResult> Settle(int id, string? deduct, string? reason)
    {
        var d = await _db.QuerySingleAsync("SELECT BookingId, Status FROM dbo.SecurityDeposits WHERE DepositId = @id", new { id });
        if (d is null) return NotFound();
        var back = $"/admin/deposits/{id}";
        if (d.Str("Status") == "Disputed") { FlashError("This deposit is part of an open claim. Resolve the claim instead."); return LocalRedirect(back); }
        if (d.Str("Status") != "Refundable") { FlashError("Deposits can be settled after the item has been returned."); return LocalRedirect(back); }
        var amount = Fin.Dec(deduct) ?? 0;
        var why = Validation.Clean(reason, 600);
        if (why.Length < 10) { FlashError("Explain the settlement in at least 10 characters."); return LocalRedirect(back); }
        return await Try(() => _db.InTransactionAsync(tx => _finance.ReleaseDepositAsync(d.Int("BookingId"), amount, why, CurrentActor, null, tx)),
            amount > 0 ? "Deduction recorded and the balance queued for return." : "Deposit released in full.", back);
    }
}
