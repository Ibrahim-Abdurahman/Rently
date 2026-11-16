using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin.Controllers;

public sealed class DashboardModel
{
    public Row Kpi { get; init; } = new();
    public List<string> Days { get; init; } = new();
    public List<decimal> BookingsPerDay { get; init; } = new();
    public List<decimal> MemberCommission { get; init; } = new();
    public List<decimal> RentlyRevenue { get; init; } = new();
    public List<Row> Audit { get; init; } = new();
    public string PaymentMode { get; init; } = "";
    /// <summary>Modules the signed-in staff member may view. Figures, queues and links for other modules are not shown.</summary>
    public HashSet<string> Can { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Sees(string module) => Can.Contains(module);
}

[Route("admin")]
public sealed class DashboardController : AdminBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly Fmt _fmt;
    public DashboardController(IDb db, ISettingsService s, Fmt fmt) { _db = db; _s = s; _fmt = fmt; }

    [HttpGet("")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> Index()
    {
        var now = DateTime.UtcNow;
        var today = _fmt.ToUtc(_fmt.Local(now).Date);
        var d30 = today.AddDays(-29);
        var off = (int)_s.Zone.GetUtcOffset(now).TotalMinutes;
        const string paid = "PaymentStatus IN (N'Paid', N'Refund pending', N'Partially refunded', N'Refunded')";
        var k = await _db.QuerySingleAsync($@"SELECT
            (SELECT COUNT(1) FROM dbo.Bookings WHERE CreatedUtc >= @today AND {paid}) AS BookingsToday,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE CreatedUtc >= @d30 AND {paid}) AS Bookings30,
            (SELECT COALESCE(SUM(RentalAmount - DiscountAmount + AdditionalFees), 0) FROM dbo.Bookings WHERE CreatedUtc >= @today AND {paid}) AS GmvToday,
            (SELECT COALESCE(SUM(RentalAmount - DiscountAmount + AdditionalFees), 0) FROM dbo.Bookings WHERE CreatedUtc >= @d30 AND {paid}) AS Gmv30,
            (SELECT COALESCE(SUM(Amount), 0) FROM dbo.CommissionTransactions WHERE OwnerType = 'M' AND CreatedUtc >= @d30) AS Commission30,
            (SELECT COALESCE(SUM(Amount), 0) FROM dbo.CommissionTransactions WHERE OwnerType = 'R' AND CreatedUtc >= @d30) AS Rently30,
            (SELECT COALESCE(SUM(Amount - ReleasedAmount - DeductedAmount), 0) FROM dbo.SecurityDeposits WHERE Status IN (N'Held', N'Refundable', N'Disputed')) AS DepositsHeld,
            (SELECT COALESCE(SUM(Amount), 0) FROM dbo.MemberPayouts WHERE Status IN (N'Requested', N'Approved', N'Processing')) AS PendingPayouts,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE Status IN (N'Active Rental', N'Return Due', N'Extension Requested')) AS Active,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE Status = N'Overdue') AS Overdue,
            (SELECT COUNT(1) FROM dbo.MemberApplications WHERE Status IN (N'Pending', N'Info requested')) AS Applications,
            (SELECT COUNT(1) FROM dbo.UserDocuments WHERE Status = N'Under Review' AND IsDeleted = 0) AS Documents,
            (SELECT COUNT(1) FROM dbo.Listings WHERE Status = N'Pending Approval' AND IsDeleted = 0) AS ListingApprovals,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE Status IN (N'Confirmed', N'Ready for Pickup') AND StartUtc >= @today AND StartUtc < DATEADD(DAY, 1, @today)) AS PickupsToday,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE Status IN (N'Active Rental', N'Return Due', N'Extension Requested') AND EndUtc < DATEADD(DAY, 1, @today)) AS ReturnsDue,
            (SELECT COUNT(1) FROM dbo.Disputes WHERE Status IN (N'Open', N'Under Review')) AS Disputes,
            (SELECT COUNT(1) FROM dbo.Refunds WHERE Status = N'Requested') AS RefundApprovals,
            (SELECT COUNT(1) FROM dbo.MemberPayouts WHERE Status IN (N'Requested', N'Approved', N'Processing')) AS Payouts,
            (SELECT COUNT(1) FROM dbo.Users WHERE IsDeleted = 0) AS Users,
            (SELECT COUNT(1) FROM dbo.MemberProfiles WHERE Status = N'Approved') AS Members,
            (SELECT COUNT(1) FROM dbo.Listings WHERE Status = N'Published' AND IsDeleted = 0) AS Published", new { today, d30 }) ?? new Row();

        var perDay = await _db.QueryAsync($@"SELECT CONVERT(char(10), DATEADD(MINUTE, @off, CreatedUtc), 23) AS D, COUNT(1) AS N FROM dbo.Bookings
                                             WHERE CreatedUtc >= @d30 AND {paid} GROUP BY CONVERT(char(10), DATEADD(MINUTE, @off, CreatedUtc), 23)", new { d30, off });
        var rev = await _db.QueryAsync(@"SELECT CONVERT(char(10), DATEADD(MINUTE, @off, CreatedUtc), 23) AS D, OwnerType, SUM(Amount) AS A FROM dbo.CommissionTransactions
                                         WHERE CreatedUtc >= @d30 GROUP BY CONVERT(char(10), DATEADD(MINUTE, @off, CreatedUtc), 23), OwnerType", new { d30, off });
        var model = new DashboardModel { Kpi = k, PaymentMode = _s.Get(SettingKeys.PaymentMode) };
        // The dashboard is open to every staff role, so it only shows what each role is allowed to see (e.g. no money figures for support agents).
        foreach (var m in new[] { "Bookings", "Operations", "Users", "Members", "Listings", "Disputes", "Refunds", "Payouts", "Commissions", "Deposits", "AuditLogs" })
            if (await Can(m + ".View")) model.Can.Add(m);
        if (model.Sees("AuditLogs"))
            model.Audit.AddRange(await _db.QueryAsync("SELECT TOP 8 AuditId, CreatedUtc, ActorName, Action, Module, RecordRef FROM dbo.AuditLogs ORDER BY AuditId DESC"));
        var startLocal = _fmt.Local(d30).Date;
        for (var i = 0; i < 30; i++)
        {
            var key = startLocal.AddDays(i).ToString("yyyy-MM-dd");
            model.Days.Add(startLocal.AddDays(i).ToString("dd MMM"));
            model.BookingsPerDay.Add(perDay.FirstOrDefault(r => r.Str("D") == key)?.Dec("N") ?? 0);
            model.MemberCommission.Add(rev.Where(r => r.Str("D") == key && r.Str("OwnerType") == "M").Sum(r => r.Dec("A")));
            model.RentlyRevenue.Add(rev.Where(r => r.Str("D") == key && r.Str("OwnerType") == "R").Sum(r => r.Dec("A")));
        }
        ViewData["Charts"] = true;
        return View(model);
    }
}
