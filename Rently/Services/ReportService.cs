using Rently.Data;

namespace Rently.Services;

public sealed record ReportDef(string Slug, string Title, string Group, string Chart, string Sql, Col[] Columns, string LabelKey, string ValueKey, bool Money, string? Note = null);

public sealed record ReportResult(ReportDef Def, List<Row> Rows, DateTime FromUtc, DateTime ToUtc, decimal Total, decimal Average);

public interface IReportService
{
    IReadOnlyList<ReportDef> All { get; }
    ReportDef? Find(string slug);
    Task<ReportResult> RunAsync(ReportDef def, DateTime fromUtc, DateTime toUtc);
}

/// <summary>
/// 38 database-backed reports. Each is one fixed, parameterised query over [@from, @to).
/// Security deposits are never counted as revenue or commission.
/// </summary>
public sealed class ReportService : IReportService
{
    private readonly IDb _db;
    public ReportService(IDb db) { _db = db; }

    private const string Paid = "b.PaymentStatus IN (N'Paid', N'Refund pending', N'Partially refunded', N'Refunded')";
    private static Col[] C(params Col[] c) => c;
    private static readonly Col Label = new("Label", "Period / group");
    private static Col N(string k, string h) => new(k, h, ColKind.Number);
    private static Col M(string k, string h) => new(k, h, ColKind.Money);

    private static ReportDef Count(string slug, string title, string chart, string labelExpr, string from, string where, string? order = null) =>
        new(slug, title, "Booking reports", chart,
            $"SELECT {labelExpr} AS Label, COUNT(1) AS Value, SUM(b.TotalAmount) AS Amount FROM {from} WHERE {where} GROUP BY {labelExpr} ORDER BY {order ?? "MIN(b.CreatedUtc)"}",
            C(Label, N("Value", "Bookings"), M("Amount", "Rental value incl. VAT")), "Label", "Value", false);

    private static readonly ReportDef[] Defs = Build();

    private static ReportDef[] Build()
    {
        const string bk = "dbo.Bookings b";
        const string range = "b.CreatedUtc >= @from AND b.CreatedUtc < @to";
        const string day = "CONVERT(char(10), DATEADD(HOUR, 4, b.CreatedUtc), 23)";
        const string week = "CONCAT(DATEPART(YEAR, DATEADD(HOUR, 4, b.CreatedUtc)), N'-W', RIGHT(N'0' + CAST(DATEPART(ISO_WEEK, DATEADD(HOUR, 4, b.CreatedUtc)) AS nvarchar(2)), 2))";
        const string month = "CONVERT(char(7), DATEADD(HOUR, 4, b.CreatedUtc), 23)";
        var list = new List<ReportDef>
        {
            Count("bookings-daily", "Daily bookings", "line", day, bk, range + " AND b.Status NOT IN (N'Pending Payment', N'Expired')"),
            Count("bookings-weekly", "Weekly bookings", "bar", week, bk, range + " AND b.Status NOT IN (N'Pending Payment', N'Expired')"),
            Count("bookings-monthly", "Monthly bookings", "bar", month, bk, range + " AND b.Status NOT IN (N'Pending Payment', N'Expired')"),
            Count("bookings-completed", "Completed bookings", "line", "CONVERT(char(10), DATEADD(HOUR, 4, b.CompletedUtc), 23)", bk, "b.Status = N'Completed' AND b.CompletedUtc >= @from AND b.CompletedUtc < @to", "MIN(b.CompletedUtc)"),
            Count("bookings-cancelled", "Cancelled bookings", "bar", "COALESCE(b.CancelReason, N'Not given')", bk, "b.Status IN (N'Cancelled', N'Rejected', N'Refunded', N'Refund Pending') AND b.CancelledUtc >= @from AND b.CancelledUtc < @to", "COUNT(1) DESC"),
            Count("bookings-overdue", "Overdue rentals", "bar", "l.Name", bk + " JOIN dbo.Listings l ON l.ListingId = b.ListingId", "b.Status = N'Overdue' OR (b.ReturnedUtc > DATEADD(MINUTE, b.GraceMinutes, b.EndUtc) AND b.ReturnedUtc >= @from AND b.ReturnedUtc < @to)", "COUNT(1) DESC"),
            Count("bookings-by-category", "Bookings by category", "bar", "c.Name", bk + " JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Categories c ON c.CategoryId = l.CategoryId", range + " AND " + Paid, "COUNT(1) DESC"),
            Count("bookings-by-location", "Bookings by location", "bar", "l.Emirate", bk + " JOIN dbo.Listings l ON l.ListingId = b.ListingId", range + " AND " + Paid, "COUNT(1) DESC"),
            Count("bookings-by-ownership", "Bookings by ownership type", "doughnut", "CASE b.OwnerType WHEN 'R' THEN N'Rently-owned' ELSE N'Member-owned' END", bk, range + " AND " + Paid, "COUNT(1) DESC"),

            new("financial-transaction-value", "Total rental transaction value", "Financial reports", "line",
                $"SELECT {day} AS Label, SUM(b.RentalAmount - b.DiscountAmount + b.AdditionalFees) AS Value, SUM(b.ServiceFee) AS Fees, SUM(b.VatAmount) AS Vat, COUNT(1) AS Bookings FROM {bk} WHERE {range} AND {Paid} GROUP BY {day} ORDER BY MIN(b.CreatedUtc)",
                C(Label, M("Value", "Rental value (net of discounts)"), M("Fees", "Service fees"), M("Vat", "VAT"), N("Bookings", "Bookings")), "Label", "Value", true, "Deposits are excluded."),
            new("financial-commission", "Platform commission", "Financial reports", "bar",
                "SELECT CONVERT(char(10), DATEADD(HOUR, 4, t.CreatedUtc), 23) AS Label, SUM(t.Amount) AS Value, SUM(t.BaseAmount) AS Base, COUNT(DISTINCT t.BookingId) AS Bookings FROM dbo.CommissionTransactions t WHERE t.OwnerType = 'M' AND t.Kind IN (N'Commission', N'Adjustment') AND t.CreatedUtc >= @from AND t.CreatedUtc < @to GROUP BY CONVERT(char(10), DATEADD(HOUR, 4, t.CreatedUtc), 23) ORDER BY Label",
                C(Label, M("Value", "Commission"), M("Base", "Commission base"), N("Bookings", "Bookings")), "Label", "Value", true, "Commission on member-owned rentals only, net of reversals."),
            new("financial-rently-revenue", "Rently-owned rental revenue", "Financial reports", "line",
                "SELECT CONVERT(char(10), DATEADD(HOUR, 4, t.CreatedUtc), 23) AS Label, SUM(t.Amount) AS Value, COUNT(DISTINCT t.BookingId) AS Bookings FROM dbo.CommissionTransactions t WHERE t.OwnerType = 'R' AND t.CreatedUtc >= @from AND t.CreatedUtc < @to GROUP BY CONVERT(char(10), DATEADD(HOUR, 4, t.CreatedUtc), 23) ORDER BY Label",
                C(Label, M("Value", "Revenue (excl. VAT)"), N("Bookings", "Bookings")), "Label", "Value", true, "Rently-owned rentals are recorded as an allocation, not commission."),
            new("financial-member-transactions", "Member-owned rental transactions", "Financial reports", "line",
                $"SELECT {day} AS Label, SUM(b.CommissionBase) AS Value, SUM(b.CommissionAmount) AS Commission, SUM(b.MemberEarningAmount) AS Earnings, COUNT(1) AS Bookings FROM {bk} WHERE {range} AND {Paid} AND b.OwnerType = 'M' GROUP BY {day} ORDER BY MIN(b.CreatedUtc)",
                C(Label, M("Value", "Rental value"), M("Commission", "Commission"), M("Earnings", "Member earnings"), N("Bookings", "Bookings")), "Label", "Value", true),
            new("financial-earnings-payable", "Member earnings payable", "Financial reports", "bar",
                "SELECT e.Status AS Label, SUM(e.NetAmount) AS Value, COUNT(1) AS Earnings FROM dbo.MemberEarnings e WHERE e.Status IN (N'Pending', N'Available', N'On hold', N'Requested', N'Approved') AND e.CreatedUtc < @to GROUP BY e.Status ORDER BY Value DESC",
                C(Label, M("Value", "Net payable"), N("Earnings", "Earnings")), "Label", "Value", true, "Balances owed to members as at the end date."),
            new("financial-payouts-completed", "Completed payouts", "Financial reports", "bar",
                "SELECT CONVERT(char(10), DATEADD(HOUR, 4, p.CompletedUtc), 23) AS Label, SUM(p.Amount) AS Value, COUNT(1) AS Payouts FROM dbo.MemberPayouts p WHERE p.Status = N'Completed' AND p.CompletedUtc >= @from AND p.CompletedUtc < @to GROUP BY CONVERT(char(10), DATEADD(HOUR, 4, p.CompletedUtc), 23) ORDER BY Label",
                C(Label, M("Value", "Paid out"), N("Payouts", "Payouts")), "Label", "Value", true),
            new("financial-payouts-pending", "Pending payouts", "Financial reports", "bar",
                "SELECT p.Status AS Label, SUM(p.Amount) AS Value, COUNT(1) AS Payouts FROM dbo.MemberPayouts p WHERE p.Status IN (N'Requested', N'Approved', N'Processing') AND p.RequestedUtc < @to GROUP BY p.Status ORDER BY Value DESC",
                C(Label, M("Value", "Amount"), N("Payouts", "Payouts")), "Label", "Value", true),
            new("financial-refunds", "Refunds", "Financial reports", "bar",
                "SELECT r.Kind + N' – ' + r.Status AS Label, SUM(r.Amount) AS Value, COUNT(1) AS Refunds FROM dbo.Refunds r WHERE r.CreatedUtc >= @from AND r.CreatedUtc < @to GROUP BY r.Kind, r.Status ORDER BY Value DESC",
                C(Label, M("Value", "Amount"), N("Refunds", "Refunds")), "Label", "Value", true, "Deposit returns are shown separately from rental refunds."),
            new("financial-cancellation-fees", "Cancellation fees", "Financial reports", "bar",
                $"SELECT {day} AS Label, SUM(b.TotalAmount - COALESCE(rf.Refunded, 0)) AS Value, COUNT(1) AS Bookings FROM {bk} OUTER APPLY (SELECT SUM(Amount) AS Refunded FROM dbo.Refunds r WHERE r.BookingId = b.BookingId AND r.Kind = N'Rental' AND r.Status IN (N'Pending', N'Completed')) rf WHERE b.Status IN (N'Cancelled', N'Refunded', N'Refund Pending') AND {Paid} AND {range} GROUP BY {day} HAVING SUM(b.TotalAmount - COALESCE(rf.Refunded, 0)) > 0 ORDER BY MIN(b.CreatedUtc)",
                C(Label, M("Value", "Retained after cancellation"), N("Bookings", "Bookings")), "Label", "Value", true),
            new("financial-deposit-liabilities", "Security deposit liabilities", "Financial reports", "line",
                "SELECT d.Status AS Label, SUM(d.Amount - d.ReleasedAmount - d.DeductedAmount) AS Value, COUNT(1) AS Deposits FROM dbo.SecurityDeposits d WHERE d.Status IN (N'Held', N'Refundable', N'Disputed') AND d.CreatedUtc < @to GROUP BY d.Status ORDER BY Value DESC",
                C(Label, M("Value", "Outstanding"), N("Deposits", "Deposits")), "Label", "Value", true, "Money held for renters. A liability – never revenue."),

            new("members-new", "New members", "Member reports", "bar",
                "SELECT CONVERT(char(10), DATEADD(HOUR, 4, p.ApprovedUtc), 23) AS Label, COUNT(1) AS Value FROM dbo.MemberProfiles p WHERE p.ApprovedUtc >= @from AND p.ApprovedUtc < @to GROUP BY CONVERT(char(10), DATEADD(HOUR, 4, p.ApprovedUtc), 23) ORDER BY Label",
                C(Label, N("Value", "Members approved")), "Label", "Value", false),
            new("members-active", "Active members", "Member reports", "line",
                $"SELECT {day} AS Label, COUNT(DISTINCT b.OwnerUserId) AS Value FROM {bk} WHERE b.OwnerType = 'M' AND {range} AND {Paid} GROUP BY {day} ORDER BY MIN(b.CreatedUtc)",
                C(Label, N("Value", "Members with bookings")), "Label", "Value", false),
            new("members-with-listings", "Members with published listings", "Member reports", "bar",
                "SELECT p.DisplayName AS Label, COUNT(l.ListingId) AS Value FROM dbo.MemberProfiles p JOIN dbo.Listings l ON l.OwnerUserId = p.UserId AND l.Status = N'Published' AND l.IsDeleted = 0 WHERE l.CreatedUtc < @to GROUP BY p.DisplayName ORDER BY Value DESC",
                C(Label, N("Value", "Published listings")), "Label", "Value", false),
            new("members-top", "Top performing members", "Member reports", "bar",
                $"SELECT TOP 50 p.DisplayName AS Label, COUNT(1) AS Value, SUM(b.MemberEarningAmount) AS Earnings, MAX(p.Rating) AS Rating FROM {bk} JOIN dbo.MemberProfiles p ON p.UserId = b.OwnerUserId WHERE {range} AND {Paid} GROUP BY p.DisplayName ORDER BY Value DESC",
                C(Label, N("Value", "Bookings"), M("Earnings", "Member earnings"), N("Rating", "Rating")), "Label", "Value", false),
            new("members-revenue", "Member rental revenue", "Member reports", "bar",
                $"SELECT TOP 50 p.DisplayName AS Label, SUM(b.CommissionBase) AS Value, SUM(b.CommissionAmount) AS Commission FROM {bk} JOIN dbo.MemberProfiles p ON p.UserId = b.OwnerUserId WHERE {range} AND {Paid} GROUP BY p.DisplayName ORDER BY Value DESC",
                C(Label, M("Value", "Rental value"), M("Commission", "Commission")), "Label", "Value", true),
            new("members-ratings", "Member ratings", "Member reports", "bar",
                "SELECT p.DisplayName AS Label, p.Rating AS Value, p.RatingCount AS Reviews FROM dbo.MemberProfiles p WHERE p.RatingCount > 0 AND p.ApprovedUtc < @to ORDER BY p.Rating DESC",
                C(Label, N("Value", "Average rating"), N("Reviews", "Reviews")), "Label", "Value", false),
            new("members-complaints", "Member complaints", "Member reports", "bar",
                "SELECT p.DisplayName AS Label, COUNT(1) AS Value FROM dbo.SupportCases c JOIN dbo.MemberProfiles p ON p.UserId = c.AgainstUserId WHERE c.CreatedUtc >= @from AND c.CreatedUtc < @to GROUP BY p.DisplayName ORDER BY Value DESC",
                C(Label, N("Value", "Complaints and issues")), "Label", "Value", false),
            new("members-payout-history", "Member payout history", "Member reports", "bar",
                "SELECT mp.DisplayName AS Label, SUM(p.Amount) AS Value, COUNT(1) AS Payouts FROM dbo.MemberPayouts p JOIN dbo.MemberProfiles mp ON mp.UserId = p.MemberUserId WHERE p.Status = N'Completed' AND p.CompletedUtc >= @from AND p.CompletedUtc < @to GROUP BY mp.DisplayName ORDER BY Value DESC",
                C(Label, M("Value", "Paid out"), N("Payouts", "Payouts")), "Label", "Value", true),
        };
        string Inv(string where) => $"SELECT c.Name AS Label, COUNT(1) AS Value FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId WHERE l.IsDeleted = 0 AND l.CreatedUtc < @to AND {where} GROUP BY c.Name ORDER BY Value DESC";
        list.AddRange(new[]
        {
            new ReportDef("inventory-rently", "Rently-owned items", "Inventory reports", "doughnut", Inv("l.OwnerType = 'R'"), C(Label, N("Value", "Items")), "Label", "Value", false),
            new ReportDef("inventory-member", "Member-owned items", "Inventory reports", "doughnut", Inv("l.OwnerType = 'M'"), C(Label, N("Value", "Items")), "Label", "Value", false),
            new ReportDef("inventory-available", "Available items", "Inventory reports", "bar", Inv("l.Status = N'Published' AND NOT EXISTS (SELECT 1 FROM dbo.AvailabilityBlocks a WHERE a.ListingId = l.ListingId AND a.BlockType <> N'Reservation' AND a.StartUtc <= SYSUTCDATETIME() AND a.EndUtc > SYSUTCDATETIME())"), C(Label, N("Value", "Items")), "Label", "Value", false),
            new ReportDef("inventory-rented", "Currently rented items", "Inventory reports", "bar", Inv("EXISTS (SELECT 1 FROM dbo.Bookings b WHERE b.ListingId = l.ListingId AND b.Status IN (N'Active Rental', N'Return Due', N'Overdue', N'Extension Requested'))"), C(Label, N("Value", "Items")), "Label", "Value", false),
            new ReportDef("inventory-unavailable", "Unavailable items", "Inventory reports", "bar", Inv("l.Status IN (N'Temporarily Unavailable', N'Unavailable', N'Maintenance', N'Hidden', N'Suspended')"), C(Label, N("Value", "Items")), "Label", "Value", false),
            new ReportDef("inventory-damaged", "Damaged items", "Inventory reports", "bar", Inv("l.Status = N'Damaged'"), C(Label, N("Value", "Items")), "Label", "Value", false),
            new ReportDef("inventory-by-category", "Items by category", "Inventory reports", "bar", Inv("l.Status = N'Published'"), C(Label, N("Value", "Published items")), "Label", "Value", false),
            new ReportDef("inventory-by-location", "Items by location", "Inventory reports", "bar",
                "SELECT l.Emirate AS Label, COUNT(1) AS Value FROM dbo.Listings l WHERE l.IsDeleted = 0 AND l.Status = N'Published' AND l.CreatedUtc < @to GROUP BY l.Emirate ORDER BY Value DESC", C(Label, N("Value", "Published items")), "Label", "Value", false),
            new ReportDef("inventory-most-rented", "Most frequently rented items", "Inventory reports", "bar",
                $"SELECT TOP 50 l.Name + N' (' + l.PublicRef + N')' AS Label, COUNT(1) AS Value, SUM(b.CommissionBase) AS Amount FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE {range} AND {Paid} GROUP BY l.Name, l.PublicRef ORDER BY Value DESC",
                C(Label, N("Value", "Bookings"), M("Amount", "Rental value")), "Label", "Value", false),
            new ReportDef("inventory-no-bookings", "Items with no bookings", "Inventory reports", "bar",
                "SELECT l.Name + N' (' + l.PublicRef + N')' AS Label, DATEDIFF(DAY, COALESCE(l.PublishedUtc, l.CreatedUtc), @to) AS Value FROM dbo.Listings l WHERE l.IsDeleted = 0 AND l.Status = N'Published' AND NOT EXISTS (SELECT 1 FROM dbo.Bookings b WHERE b.ListingId = l.ListingId AND b.CreatedUtc >= @from AND b.CreatedUtc < @to AND b.PaymentStatus <> N'Pending') ORDER BY Value DESC",
                C(Label, N("Value", "Days listed")), "Label", "Value", false),
        });
        return list.ToArray();
    }

    public IReadOnlyList<ReportDef> All => Defs;
    public ReportDef? Find(string slug) => Defs.FirstOrDefault(d => d.Slug == slug);

    public async Task<ReportResult> RunAsync(ReportDef def, DateTime fromUtc, DateTime toUtc)
    {
        var rows = await _db.QueryAsync(def.Sql, new { from = fromUtc, to = toUtc });
        var total = rows.Sum(r => r.Dec(def.ValueKey));
        return new ReportResult(def, rows, fromUtc, toUtc, total, rows.Count == 0 ? 0 : Math.Round(total / rows.Count, 2));
    }
}
