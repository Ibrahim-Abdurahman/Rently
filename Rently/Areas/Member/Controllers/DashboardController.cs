using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Services;

namespace Rently.Areas.Member;

public sealed class MemberDashboard
{
    public required MemberBalances Balances { get; init; }
    public required Row Stats { get; init; }
    public Row? Profile { get; init; }
    public List<Row> Requests { get; init; } = new();
    public List<Row> Pickups { get; init; } = new();
    public List<Row> Returns { get; init; } = new();
    public List<Row> Extensions { get; init; } = new();
    public List<Row> Claims { get; init; } = new();
    public List<Row> Reviews { get; init; } = new();
    public List<Row> Chart { get; init; } = new();
}

[Route("member")]
public sealed class DashboardController : MemberBaseController
{
    private readonly IDb _db;
    private readonly IFinanceService _finance;
    public DashboardController(IDb db, IFinanceService finance) { _db = db; _finance = finance; }

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var uid = UserId;
        var stats = await _db.QuerySingleAsync(@"SELECT
            (SELECT COUNT(1) FROM dbo.Listings WHERE OwnerUserId = @uid AND IsDeleted = 0) AS TotalListings,
            (SELECT COUNT(1) FROM dbo.Listings WHERE OwnerUserId = @uid AND IsDeleted = 0 AND Status = N'Published') AS Published,
            (SELECT COUNT(1) FROM dbo.Listings WHERE OwnerUserId = @uid AND IsDeleted = 0 AND Status = N'Pending Approval') AS PendingListings,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND Status = N'Pending Owner Approval') AS Requests,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND ((Status IN (N'Confirmed', N'Ready for Pickup') AND StartUtc < DATEADD(HOUR, 24, SYSUTCDATETIME())) OR Status IN (N'Return Due', N'Overdue'))) AS Handovers,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND Status IN (N'Active Rental', N'Return Due', N'Overdue', N'Extension Requested')) AS Active,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND Status = N'Completed') AS Completed,
            (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND Status IN (N'Confirmed', N'Ready for Pickup')) AS Upcoming", new { uid }) ?? new Row();
        var profile = await _db.QuerySingleAsync("SELECT DisplayName, Status, Rating, RatingCount, CompletedRentals, Tier FROM dbo.MemberProfiles WHERE UserId = @uid", new { uid });
        const string bk = @"SELECT TOP 8 b.BookingId, b.BookingRef, b.StartUtc, b.EndUtc, b.Days, b.Status, b.MemberEarningAmount, b.OwnerResponseDueUtc, l.Name AS ListingName, u.FullName AS RenterName,
                            img.Img, img.ImgPath FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                            OUTER APPLY (SELECT TOP 1 FileId AS Img, StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img WHERE b.OwnerUserId = @uid AND ";
        var model = new MemberDashboard
        {
            Balances = await _finance.BalancesAsync(uid),
            Stats = stats,
            Profile = profile,
            Requests = await _db.QueryAsync(bk + "b.Status = N'Pending Owner Approval' ORDER BY b.OwnerResponseDueUtc", new { uid }),
            Pickups = await _db.QueryAsync(bk + "b.Status IN (N'Confirmed', N'Ready for Pickup') AND b.StartUtc < DATEADD(HOUR, 48, SYSUTCDATETIME()) ORDER BY b.StartUtc", new { uid }),
            Returns = await _db.QueryAsync(bk + "(b.Status IN (N'Return Due', N'Overdue') OR (b.Status IN (N'Active Rental', N'Extension Requested') AND b.EndUtc < DATEADD(HOUR, 24, SYSUTCDATETIME()))) ORDER BY b.EndUtc", new { uid }),
            Extensions = await _db.QueryAsync(@"SELECT e.ExtensionId, e.BookingId, e.RequestedEndUtc, e.ExtraDays, e.ExtraAmount, b.BookingRef, l.Name AS ListingName FROM dbo.BookingExtensions e
                JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.OwnerUserId = @uid AND e.Status = N'Pending' ORDER BY e.RequestedUtc", new { uid }),
            Claims = await _db.QueryAsync(@"SELECT d.DisputeId, d.DisputeRef, d.BookingId, d.DisputeType, d.Status, d.DecisionDueUtc, b.BookingRef FROM dbo.Disputes d JOIN dbo.Bookings b ON b.BookingId = d.BookingId
                WHERE b.OwnerUserId = @uid AND d.Status IN (N'Open', N'Under Review') ORDER BY d.CreatedUtc DESC", new { uid }),
            Reviews = await _db.QueryAsync(@"SELECT TOP 4 r.ReviewId, r.ItemRating, r.Headline, r.Body, r.CreatedUtc, u.FullName AS AuthorName, l.Name AS ListingName FROM dbo.Reviews r
                JOIN dbo.Users u ON u.UserId = r.AuthorUserId JOIN dbo.Listings l ON l.ListingId = r.ListingId WHERE r.SubjectUserId = @uid AND r.Direction = N'RenterToOwner' AND r.Status = N'Published' ORDER BY r.ReviewId DESC", new { uid }),
            Chart = await _db.QueryAsync(@"SELECT CONVERT(char(7), DATEADD(HOUR, 4, e.CreatedUtc), 23) AS Month, SUM(e.NetAmount) AS Net, SUM(e.CommissionAmount) AS Commission
                FROM dbo.MemberEarnings e WHERE e.MemberUserId = @uid AND e.Status <> N'Cancelled' AND e.CreatedUtc >= DATEADD(MONTH, -6, SYSUTCDATETIME())
                GROUP BY CONVERT(char(7), DATEADD(HOUR, 4, e.CreatedUtc), 23) ORDER BY Month", new { uid }),
        };
        return View(model);
    }
}
