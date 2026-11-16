using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Admin.Controllers;

public sealed class OpsModel
{
    public required string Kind { get; init; }
    public List<Row> Rows { get; init; } = new();
}

[Route("admin/operations")]
public sealed class OperationsController : AdminBaseController
{
    private readonly IDb _db;
    public OperationsController(IDb db) { _db = db; }

    private const string Cols = @"b.BookingId, b.BookingRef, b.Status, b.StartUtc, b.EndUtc, b.DepositAmount, b.LateFeeAmount, b.LateFeeHourly, b.LateFeeDailyMax, b.OwnerType, b.GraceMinutes,
        l.Name AS ListingName, l.PublicRef, l.AssetTag, u.FullName AS RenterName, u.Mobile AS RenterMobile, u.Email AS RenterEmail, COALESCE(rl.Name, N'') AS LocationName, mp.DisplayName AS OwnerName, ou.Mobile AS OwnerMobile,
        (SELECT COUNT(1) FROM dbo.BookingHandoverRecords h WHERE h.BookingId = b.BookingId AND h.Stage = N'Pickup' AND h.Party = N'Renter') AS RenterConfirmed,
        (SELECT COUNT(1) FROM dbo.BookingHandoverRecords h WHERE h.BookingId = b.BookingId AND h.Stage = N'Pickup' AND h.Party = N'Staff') AS StaffConfirmed
        FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
        LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = b.RentlyLocationId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = b.OwnerUserId LEFT JOIN dbo.Users ou ON ou.UserId = b.OwnerUserId";

    [HttpGet("pickups")]
    [RequirePermission("Operations.View")]
    public async Task<IActionResult> Pickups() => View("Queue", new OpsModel
    {
        Kind = "pickups",
        Rows = await _db.QueryAsync($"SELECT {Cols} WHERE b.OwnerType = 'R' AND b.Status IN (N'Confirmed', N'Ready for Pickup') AND b.StartUtc < DATEADD(DAY, 7, SYSUTCDATETIME()) ORDER BY b.StartUtc"),
    });

    [HttpGet("returns")]
    [RequirePermission("Operations.View")]
    public async Task<IActionResult> Returns() => View("Queue", new OpsModel
    {
        Kind = "returns",
        Rows = await _db.QueryAsync($"SELECT {Cols} WHERE b.OwnerType = 'R' AND b.Status IN (N'Active Rental', N'Return Due', N'Extension Requested', N'Overdue') AND b.EndUtc < DATEADD(DAY, 7, SYSUTCDATETIME()) ORDER BY b.EndUtc"),
    });

    [HttpGet("late")]
    [RequirePermission("Operations.View")]
    public async Task<IActionResult> Late() => View("Queue", new OpsModel
    {
        Kind = "late",
        Rows = await _db.QueryAsync($"SELECT {Cols} WHERE b.Status = N'Overdue' ORDER BY b.EndUtc"),
    });
}
