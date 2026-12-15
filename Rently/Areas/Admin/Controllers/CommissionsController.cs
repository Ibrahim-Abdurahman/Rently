using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin;

[Route("admin/commissions")]
public sealed class CommissionsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IFinanceService _finance;
    private readonly ISettingsService _s;
    public CommissionsController(IDb db, IFinanceService finance, ISettingsService s) { _db = db; _finance = finance; _s = s; }

    [HttpGet("")]
    [RequirePermission("Commissions.View")]
    public async Task<IActionResult> Index()
    {
        var m = new FinDetail
        {
            Main = await _db.QuerySingleAsync(@"SELECT
                SUM(CASE WHEN OwnerType = 'M' AND Kind IN (N'Commission', N'Adjustment') AND CreatedUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN Amount ELSE 0 END) AS Commission30,
                SUM(CASE WHEN OwnerType = 'M' AND Kind IN (N'Commission', N'Adjustment') AND CreatedUtc >= DATEFROMPARTS(YEAR(SYSUTCDATETIME()), MONTH(SYSUTCDATETIME()), 1) THEN Amount ELSE 0 END) AS CommissionMonth,
                SUM(CASE WHEN OwnerType = 'R' AND CreatedUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN Amount ELSE 0 END) AS Rently30,
                SUM(CASE WHEN OwnerType = 'M' AND Kind = N'Commission' AND CreatedUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN BaseAmount ELSE 0 END) AS Base30
                FROM dbo.CommissionTransactions") ?? new Row(),
            Lists =
            {
                ["daily"] = await _db.QueryAsync(@"SELECT CONVERT(char(10), DATEADD(HOUR, 4, CreatedUtc), 23) AS Day,
                    SUM(CASE WHEN OwnerType = 'M' THEN Amount ELSE 0 END) AS Commission, SUM(CASE WHEN OwnerType = 'R' THEN Amount ELSE 0 END) AS Rently
                    FROM dbo.CommissionTransactions WHERE CreatedUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) GROUP BY CONVERT(char(10), DATEADD(HOUR, 4, CreatedUtc), 23) ORDER BY Day"),
                ["rates"] = await _db.QueryAsync("SELECT RateId, Rate, Scope, EffectiveFromUtc, EffectiveToUtc, Note, CreatedBy, CreatedUtc FROM dbo.CommissionRates ORDER BY EffectiveFromUtc DESC"),
            }
        };
        ViewData["CurrentRate"] = _s.CurrentCommissionRate();
        ViewData["CanEdit"] = await Can("Commissions.Edit");
        ViewData["Charts"] = true;
        return View("~/Areas/Admin/Views/Commissions/Index.cshtml", m);
    }

    [HttpGet("ledger")]
    [RequirePermission("Commissions.View")]
    public Task<IActionResult> Ledger()
    {
        var def = new ListDef
        {
            Name = "Commission ledger",
            Select = @"SELECT t.Id, t.BookingId, b.BookingRef, t.OwnerType, t.Kind, t.BaseAmount, t.Rate, t.Amount, t.Reason, t.ActorType, t.CreatedUtc
                       FROM dbo.CommissionTransactions t JOIN dbo.Bookings b ON b.BookingId = t.BookingId",
            Columns = new[]
            {
                new Col("CreatedUtc", "When", ColKind.DateTime), new Col("BookingRef", "Booking", LinkFormat: "/admin/bookings/{BookingId}"), new Col("OwnerType", "Owner", ColKind.Ownership),
                new Col("Kind", "Kind", ColKind.Status), new Col("BaseAmount", "Base", ColKind.Money), new Col("Rate", "Rate", ColKind.Percent), new Col("Amount", "Amount", ColKind.Money),
                new Col("Reason", "Reason", Sortable: false), new Col("ActorType", "By"),
            },
            SearchSql = new[] { "b.BookingRef", "t.Reason" },
            Filters = new[] { new Filter("owner", "Owner type", "t.OwnerType", new List<(string, string)> { ("M", "Member-owned"), ("R", "Rently-owned") }) },
            StatusSql = "Kind",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("commission", "Commission", new[] { "Commission" }),
                new StatusTab("allocation", "Rently allocation", new[] { "Allocation" }), new StatusTab("adjustment", "Adjustments", new[] { "Adjustment" }) },
            DateSql = "t.CreatedUtc",
            DefaultSort = "x.CreatedUtc DESC",
        };
        ViewData["Head"] = new PageHead("Commission ledger", "Append-only. Corrections are recorded as adjustments, never edits.",
            new[] { Fin.Home, new Crumb("Commission", "/admin/commissions"), new Crumb("Ledger") });
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search booking or reason…", EmptyTitle = "No commission recorded yet", EmptyIcon = "percent" };
        return ListPage(def, Fin.ListView, title: "Commission ledger");
    }

    [HttpPost("rate")]
    [RequirePermission("Commissions.Edit")]
    public async Task<IActionResult> Rate(string? rate, string? effectiveFrom, string? note, [FromServices] Fmt fmt, string? returnUrl)
    {
        var back = HtmlSanitizer.IsLocalUrl(returnUrl) ? returnUrl! : "/admin/commissions";
        var r = Fin.Dec(rate);
        if (r is null) { FlashError("Enter the new commission rate."); return LocalRedirect(back); }
        DateTime fromUtc;
        if (string.IsNullOrWhiteSpace(effectiveFrom)) fromUtc = DateTime.UtcNow;
        else if (Fin.TryLocal(effectiveFrom, out var local)) fromUtc = fmt.ToUtc(local);
        else { FlashError("Choose a valid start date and time."); return LocalRedirect(back); }
        if (fromUtc < DateTime.UtcNow) fromUtc = DateTime.UtcNow;
        return await Try(() => _finance.AddCommissionRateAsync(r.Value, fromUtc, note ?? "", CurrentActor), $"Commission set to {fmt.Percent(r.Value)} for bookings made from {fmt.DateTime(fromUtc)}.", back);
    }
}

[Route("admin/earnings")]
public sealed class EarningsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IFinanceService _finance;
    public EarningsController(IDb db, IFinanceService finance) { _db = db; _finance = finance; }

    [HttpGet("")]
    [RequirePermission("Earnings.View")]
    public async Task<IActionResult> Index([FromServices] Fmt fmt)
    {
        var def = new ListDef
        {
            Name = "Member earnings",
            Select = @"SELECT e.EarningId, e.BookingId, b.BookingRef, COALESCE(mp.DisplayName, u.FullName) AS Member, u.ProfileFileId AS MemberPhoto, e.MemberUserId, e.RentalAmount, e.CommissionRate,
                       e.CommissionAmount, e.Adjustments, e.NetAmount, e.Status, e.AvailableFromUtc, e.CreatedUtc
                       FROM dbo.MemberEarnings e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Users u ON u.UserId = e.MemberUserId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = e.MemberUserId",
            Columns = new[]
            {
                new Col("BookingRef", "Booking", LinkFormat: "/admin/earnings/{EarningId}"), new Col("Member", "Member", ColKind.Person, ImageKey: "MemberPhoto"),
                new Col("RentalAmount", "Rental", ColKind.Money), new Col("CommissionRate", "Rate", ColKind.Percent), new Col("CommissionAmount", "Commission", ColKind.Money),
                new Col("Adjustments", "Adjustments", ColKind.Money), new Col("NetAmount", "Net to member", ColKind.Money), new Col("Status", "Status", ColKind.Status),
                new Col("AvailableFromUtc", "Available from", ColKind.DateTime),
            },
            SearchSql = new[] { "b.BookingRef", "u.FullName", "mp.DisplayName" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("pending", "Pending", new[] { "Pending" }), new StatusTab("available", "Available", new[] { "Available" }),
                new StatusTab("onhold", "On hold", new[] { "On hold" }), new StatusTab("requested", "In payout", new[] { "Requested", "Approved" }), new StatusTab("paid", "Paid", new[] { "Paid" }),
                new StatusTab("cancelled", "Cancelled", new[] { "Cancelled" }) },
            DateSql = "e.CreatedUtc",
            DefaultSort = "x.CreatedUtc DESC",
        };
        var k = await _db.QuerySingleAsync(@"SELECT SUM(CASE WHEN Status = N'Pending' THEN NetAmount ELSE 0 END) AS Pending, SUM(CASE WHEN Status = N'Available' THEN NetAmount ELSE 0 END) AS Available,
            SUM(CASE WHEN Status = N'On hold' THEN NetAmount ELSE 0 END) AS OnHold, SUM(CASE WHEN Status IN (N'Requested', N'Approved') THEN NetAmount ELSE 0 END) AS InPayout FROM dbo.MemberEarnings");
        ViewData["Head"] = new PageHead("Member earnings", "What each member earns per booking after commission. Deposits are never included.", new[] { Fin.Home, new Crumb("Member earnings") });
        ViewData["Above"] = Fin.Kpis(UI.Kpi("Pending", fmt.Money(k?.Dec("Pending") ?? 0), "rental not finished", icon: "hourglass"),
            UI.Kpi("Available to members", fmt.Money(k?.Dec("Available") ?? 0), icon: "wallet2"), UI.Kpi("On hold (claims)", fmt.Money(k?.Dec("OnHold") ?? 0), icon: "pause-circle"),
            UI.Kpi("In payout", fmt.Money(k?.Dec("InPayout") ?? 0), href: "/admin/payouts", icon: "bank"));
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search booking or member…", EmptyTitle = "No earnings yet", EmptyIcon = "wallet2" };
        return await ListPage(def, Fin.ListView, title: "Member earnings");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Earnings.View")]
    public async Task<IActionResult> Detail(int id)
    {
        var e = await _db.QuerySingleAsync(@"SELECT e.*, b.BookingRef, b.Status AS BookingStatus, l.Name AS Item, COALESCE(mp.DisplayName, u.FullName) AS Member, p.PayoutRef
            FROM dbo.MemberEarnings e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = e.MemberUserId
            LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = e.MemberUserId LEFT JOIN dbo.MemberPayouts p ON p.PayoutId = e.PayoutId WHERE e.EarningId = @id", new { id });
        if (e is null) return NotFound();
        var m = new FinDetail
        {
            Main = e,
            Lists = { ["adj"] = await _db.QueryAsync("SELECT Kind, Amount, Reason, ActorType, CreatedUtc FROM dbo.FinancialAdjustments WHERE BookingId = @b AND (MemberUserId = @m OR MemberUserId IS NULL) ORDER BY Id", new { b = e.Int("BookingId"), m = e.Int("MemberUserId") }) }
        };
        ViewData["CanEdit"] = await Can("Earnings.Edit");
        return View("~/Areas/Admin/Views/Earnings/Detail.cshtml", m);
    }

    [HttpPost("{id:int}/adjust")]
    [RequirePermission("Earnings.Edit")]
    public Task<IActionResult> Adjust(int id, string? amount, string? reason) =>
        Try(() => _finance.AdjustEarningAsync(id, Fin.Dec(amount) ?? 0, reason ?? "", CurrentActor), "Earning adjusted.", $"/admin/earnings/{id}");
}

[Route("admin/payouts")]
public sealed class PayoutsController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IFinanceService _finance;
    private readonly IAuditService _audit;
    public PayoutsController(IDb db, IFinanceService finance, IAuditService audit) { _db = db; _finance = finance; _audit = audit; }

    [HttpGet("")]
    [RequirePermission("Payouts.View")]
    public async Task<IActionResult> Index([FromServices] Fmt fmt)
    {
        var def = new ListDef
        {
            Name = "Payouts",
            Select = @"SELECT p.PayoutId, p.PayoutRef, p.MemberUserId, COALESCE(mp.DisplayName, u.FullName) AS Member, u.ProfileFileId AS MemberPhoto, a.BankName, N'•••• ' + a.IbanLast4 AS Iban,
                       p.Amount, p.Status, p.BankReference, p.RequestedUtc, p.CompletedUtc
                       FROM dbo.MemberPayouts p JOIN dbo.Users u ON u.UserId = p.MemberUserId JOIN dbo.MemberPayoutAccounts a ON a.AccountId = p.AccountId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = p.MemberUserId",
            Columns = new[]
            {
                new Col("PayoutRef", "Payout", LinkFormat: "/admin/payouts/{PayoutId}"), new Col("Member", "Member", ColKind.Person, ImageKey: "MemberPhoto"), new Col("BankName", "Bank"),
                new Col("Iban", "IBAN", Sortable: false), new Col("Amount", "Amount", ColKind.Money), new Col("Status", "Status", ColKind.Status), new Col("BankReference", "Bank reference"),
                new Col("RequestedUtc", "Requested", ColKind.DateTime), new Col("CompletedUtc", "Completed", ColKind.DateTime),
            },
            SearchSql = new[] { "u.FullName", "mp.DisplayName", "p.BankReference", "CAST(p.PayoutId AS nvarchar(10))" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("requested", "Requested", new[] { "Requested" }), new StatusTab("approved", "Approved", new[] { "Approved" }),
                new StatusTab("processing", "Processing", new[] { "Processing" }), new StatusTab("completed", "Completed", new[] { "Completed" }), new StatusTab("failed", "Rejected or failed", new[] { "Rejected", "Failed" }) },
            DateSql = "p.RequestedUtc",
            DefaultSort = "x.RequestedUtc DESC",
        };
        var k = await _db.QuerySingleAsync(@"SELECT SUM(CASE WHEN Status = N'Requested' THEN Amount ELSE 0 END) AS Requested, SUM(CASE WHEN Status IN (N'Approved', N'Processing') THEN Amount ELSE 0 END) AS InFlight,
            SUM(CASE WHEN Status = N'Completed' AND CompletedUtc >= DATEADD(DAY, -30, SYSUTCDATETIME()) THEN Amount ELSE 0 END) AS Paid30 FROM dbo.MemberPayouts");
        var actions = await Can("Payouts.Export") ? Fin.Links(("Bank batch CSV", "/admin/payouts/batch.csv", "light")) : null;
        ViewData["Head"] = new PageHead("Payouts", "Bank transfers of available earnings to members. Transfers are made outside Rently and recorded here with the bank reference.",
            new[] { Fin.Home, new Crumb("Payouts") }, actions);
        ViewData["Above"] = Fin.Kpis(UI.Kpi("Waiting for approval", fmt.Money(k?.Dec("Requested") ?? 0), href: "/admin/payouts?status=requested", icon: "inbox"),
            UI.Kpi("Approved / processing", fmt.Money(k?.Dec("InFlight") ?? 0), icon: "arrow-repeat"), UI.Kpi("Paid (30 days)", fmt.Money(k?.Dec("Paid30") ?? 0), icon: "check2-circle"));
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search member, reference…", EmptyTitle = "No payouts", EmptyIcon = "bank" };
        return await ListPage(def, Fin.ListView, title: "Payouts");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Payouts.View")]
    public async Task<IActionResult> Detail(int id)
    {
        var p = await _db.QuerySingleAsync(@"SELECT p.*, COALESCE(mp.DisplayName, u.FullName) AS Member, u.FullName, u.Email, a.BankName, a.AccountHolder, a.IbanLast4, a.ActiveFromUtc, s.FullName AS ApprovedByName
            FROM dbo.MemberPayouts p JOIN dbo.Users u ON u.UserId = p.MemberUserId JOIN dbo.MemberPayoutAccounts a ON a.AccountId = p.AccountId
            LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = p.MemberUserId LEFT JOIN dbo.StaffAccounts s ON s.StaffId = p.ApprovedBy WHERE p.PayoutId = @id", new { id });
        if (p is null) return NotFound();
        var m = new FinDetail
        {
            Main = p,
            Lists = { ["earnings"] = await _db.QueryAsync(@"SELECT e.EarningId, b.BookingRef, b.BookingId, l.Name AS Item, e.RentalAmount, e.CommissionAmount, e.Adjustments, e.NetAmount, e.Status
                FROM dbo.MemberEarnings e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE e.PayoutId = @id ORDER BY e.EarningId", new { id }) }
        };
        ViewData["CanApprove"] = await Can("Payouts.Approve");
        ViewData["CanEdit"] = await Can("Payouts.Edit");
        return View("~/Areas/Admin/Views/Payouts/Detail.cshtml", m);
    }

    private Task<IActionResult> Act(int id, string action, string? reference, string? reason, string ok) =>
        Try(() => _finance.PayoutActionAsync(id, action, reference, reason, CurrentActor), ok, $"/admin/payouts/{id}");

    [HttpPost("{id:int}/approve")]
    [RequirePermission("Payouts.Approve")]
    public Task<IActionResult> Approve(int id) => Act(id, "approve", null, null, "Payout approved. Make the bank transfer, then record the reference.");

    [HttpPost("{id:int}/processing")]
    [RequirePermission("Payouts.Edit")]
    public Task<IActionResult> Processing(int id) => Act(id, "processing", null, null, "Payout marked as processing.");

    [HttpPost("{id:int}/complete")]
    [RequirePermission("Payouts.Approve")]
    public Task<IActionResult> Complete(int id, string? reference) => Act(id, "complete", reference, null, "Payout completed and the member notified.");

    [HttpPost("{id:int}/reject")]
    [RequirePermission("Payouts.Approve")]
    public Task<IActionResult> Reject(int id, string? reason) => Act(id, "reject", null, reason, "Payout rejected; earnings returned to the member's available balance.");

    [HttpPost("{id:int}/fail")]
    [RequirePermission("Payouts.Edit")]
    public Task<IActionResult> Fail(int id, string? reason) => Act(id, "fail", null, reason, "Payout marked as failed; earnings returned to available.");

    /// <summary>Bank batch file. The only place a full IBAN is decrypted; every download is audited.</summary>
    [HttpGet("batch.csv")]
    [RequirePermission("Payouts.Export")]
    public async Task<IActionResult> Batch([FromServices] ISecretProtector protector, [FromServices] IExportService export, [FromServices] ISettingsService s)
    {
        var rows = await _db.QueryAsync(@"SELECT p.PayoutId, p.PayoutRef, COALESCE(mp.DisplayName, u.FullName) AS Member, a.AccountHolder, a.BankName, a.IbanEncrypted, a.BankCode, p.Amount, p.Status
            FROM dbo.MemberPayouts p JOIN dbo.Users u ON u.UserId = p.MemberUserId JOIN dbo.MemberPayoutAccounts a ON a.AccountId = p.AccountId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = p.MemberUserId
            WHERE p.Status IN (N'Approved', N'Processing') ORDER BY p.PayoutId");
        var cur = s.Get(SettingKeys.Currency);
        var cells = rows.Select(r => (IReadOnlyList<string>)new[]
        {
            r.Str("PayoutRef"), r.Str("Member"), r.Str("AccountHolder"), r.Str("BankName"), protector.Unprotect(r.Str("IbanEncrypted")) ?? "DECRYPTION FAILED – re-enter account", r.StrOrNull("BankCode") ?? "",
            r.Dec("Amount").ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), cur, r.Str("PayoutRef"), r.Str("Status")
        }).ToList();
        await _audit.LogAsync("Downloaded payout bank batch (full IBANs)", "Payouts", null, null, $"{cells.Count} payouts, total {rows.Sum(r => r.Dec("Amount")):0.00} {cur}");
        var bytes = export.Csv(new[] { "Payout", "Member", "Account holder", "Bank", "IBAN / account number", "Bank code", "Amount", "Currency", "Payment reference", "Status" }, cells);
        return File(bytes, "text/csv", $"payout-batch-{DateTime.UtcNow:yyyyMMdd-HHmm}.csv");
    }
}

[Route("admin/disputes")]
public sealed class DisputesController : AdminBaseController
{
    private readonly IDb _db;
    private readonly IDisputeService _disputes;
    public DisputesController(IDb db, IDisputeService disputes) { _db = db; _disputes = disputes; }

    [HttpGet("")]
    [RequirePermission("Disputes.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Disputes and claims",
            Select = @"SELECT d.DisputeId, d.DisputeRef, d.BookingId, b.BookingRef, d.DisputeType, d.RaisedByType, ru.FullName AS Renter, COALESCE(mp.DisplayName, N'Rently') AS Owner, d.ClaimAmount, d.Status,
                       CASE WHEN d.Status IN (N'Open', N'Under Review') AND d.DecisionDueUtc < SYSUTCDATETIME() THEN N'Overdue' WHEN d.Status IN (N'Open', N'Under Review') THEN N'On time' ELSE N'' END AS Sla,
                       d.DecisionDueUtc, d.CreatedUtc
                       FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Users ru ON ru.UserId = b.RenterUserId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId",
            Columns = new[]
            {
                new Col("DisputeRef", "Claim", LinkFormat: "/admin/disputes/{DisputeId}"), new Col("BookingRef", "Booking", LinkFormat: "/admin/bookings/{BookingId}"), new Col("DisputeType", "Type"),
                new Col("RaisedByType", "Raised by"), new Col("Renter", "Renter"), new Col("Owner", "Owner"), new Col("ClaimAmount", "Claim", ColKind.Money), new Col("Status", "Status", ColKind.Status),
                new Col("Sla", "Deadline", ColKind.Status), new Col("DecisionDueUtc", "Decide by", ColKind.DateTime),
            },
            SearchSql = new[] { "b.BookingRef", "ru.FullName", "mp.DisplayName", "d.Description" },
            Filters = new[] { new Filter("type", "Type", "d.DisputeType", Fin.Opts(DisputeService.Types)) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("open", "Open", new[] { "Open" }), new StatusTab("review", "Under review", new[] { "Under Review" }),
                new StatusTab("resolved", "Resolved", new[] { "Resolved" }), new StatusTab("rejected", "Rejected", new[] { "Rejected" }) },
            DateSql = "d.CreatedUtc",
            DefaultSort = "x.CreatedUtc DESC",
        };
        ViewData["Head"] = new PageHead("Disputes and claims", "Damage, missing items and other claims. The held deposit is frozen until a decision is made.", new[] { Fin.Home, new Crumb("Disputes and claims") });
        ViewData["Table"] = new TableOptions { SearchPlaceholder = "Search booking, people, description…", EmptyTitle = "No claims", EmptyIcon = "exclamation-diamond" };
        return ListPage(def, Fin.ListView, title: "Disputes");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Disputes.View")]
    public async Task<IActionResult> Detail(int id)
    {
        var d = await _db.QuerySingleAsync(@"SELECT d.*, b.BookingRef, b.Status AS BookingStatus, b.StartUtc, b.EndUtc, b.ReturnedUtc, b.TotalAmount, b.OwnerType, l.Name AS Item, l.PublicRef,
            ru.FullName AS Renter, ru.Email AS RenterEmail, ru.Mobile AS RenterMobile, COALESCE(mp.DisplayName, N'Rently') AS Owner, ou.Email AS OwnerEmail,
            dep.Amount AS DepositAmount, dep.Amount - dep.DeductedAmount - dep.ReleasedAmount AS DepositRemaining, dep.Status AS DepositStatus
            FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users ru ON ru.UserId = b.RenterUserId
            LEFT JOIN dbo.Users ou ON ou.UserId = b.OwnerUserId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId LEFT JOIN dbo.SecurityDeposits dep ON dep.BookingId = b.BookingId
            WHERE d.DisputeId = @id", new { id });
        if (d is null) return NotFound();
        var b = d.Int("BookingId");
        var m = new FinDetail
        {
            Main = d,
            Lists =
            {
                ["evidence"] = await _db.QueryAsync(@"SELECT e.*, f.OriginalName, f.ContentType FROM dbo.DisputeEvidence e LEFT JOIN dbo.StoredFiles f ON f.FileId = e.FileId WHERE e.DisputeId = @id ORDER BY e.EvidenceId", new { id }),
                ["conditions"] = await _db.QueryAsync("SELECT ReportId, Stage, Condition, Notes, EstimatedCost, ByType, CreatedUtc FROM dbo.BookingConditionReports WHERE BookingId = @b ORDER BY ReportId", new { b }),
                ["photos"] = await _db.QueryAsync("SELECT p.ReportId, p.FileId FROM dbo.ConditionReportPhotos p JOIN dbo.BookingConditionReports r ON r.ReportId = p.ReportId WHERE r.BookingId = @b", new { b }),
                ["handover"] = await _db.QueryAsync("SELECT Stage, Party, ActorName, ConfirmedUtc, Condition, IdCheck, Accessories, Notes FROM dbo.BookingHandoverRecords WHERE BookingId = @b ORDER BY ConfirmedUtc", new { b }),
                ["resolution"] = await _db.QueryAsync("SELECT r.*, s.FullName AS StaffName FROM dbo.DisputeResolutions r JOIN dbo.StaffAccounts s ON s.StaffId = r.StaffId WHERE r.DisputeId = @id", new { id }),
            }
        };
        ViewData["CanEdit"] = await Can("Disputes.Edit");
        ViewData["CanApprove"] = await Can("Disputes.Approve");
        return View("~/Areas/Admin/Views/Disputes/Detail.cshtml", m);
    }

    [HttpPost("{id:int}/review")]
    [RequirePermission("Disputes.Edit")]
    public Task<IActionResult> Review(int id) => Try(() => _disputes.SetUnderReviewAsync(id, CurrentActor), "Claim marked as under review.", $"/admin/disputes/{id}");

    [HttpPost("{id:int}/evidence")]
    [RequirePermission("Disputes.Edit")]
    public Task<IActionResult> Evidence(int id, string? note) =>
        Try(() => _disputes.AddEvidenceAsync(id, CurrentActor, "Staff", null, note, Request.Form.Files.Count > 0 ? Request.Form.Files : null), "Note added to the claim.", $"/admin/disputes/{id}");

    [HttpPost("{id:int}/resolve")]
    [RequirePermission("Disputes.Approve")]
    public Task<IActionResult> Resolve(int id, string? decision, string? deduct, string? refund, string? reason) =>
        Try(() => _disputes.ResolveAsync(id, decision ?? "", Fin.Dec(deduct) ?? 0, Fin.Dec(refund) ?? 0, reason ?? "", CurrentActor), "Claim decided. Both parties have been notified.", $"/admin/disputes/{id}");
}
