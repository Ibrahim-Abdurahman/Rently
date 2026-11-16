using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Security;

namespace Rently.Areas.Admin.Controllers;

public sealed class SearchModel
{
    public string Q { get; init; } = "";
    public List<Row>? Bookings { get; set; }
    public List<Row>? Users { get; set; }
    public List<Row>? Listings { get; set; }
    public List<Row>? Members { get; set; }
}

[Route("admin/search")]
public sealed class SearchController : AdminBaseController
{
    private readonly IDb _db;
    public SearchController(IDb db) { _db = db; }

    [HttpGet("")]
    [RequirePermission("Dashboard.View")]
    public async Task<IActionResult> Index(string? q)
    {
        var term = (q ?? "").Trim();
        if (term.Length > 100) term = term[..100];
        var m = new SearchModel { Q = term };
        if (term.Length >= 2)
        {
            var like = "%" + term.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
            if (await Can("Bookings.View"))
                m.Bookings = await _db.QueryAsync(@"SELECT TOP 10 b.BookingId, b.BookingRef, b.Status, b.StartUtc, l.Name, u.FullName FROM dbo.Bookings b
                    JOIN dbo.Listings l ON l.ListingId = b.ListingId JOIN dbo.Users u ON u.UserId = b.RenterUserId
                    WHERE b.BookingRef LIKE @like OR l.Name LIKE @like OR u.FullName LIKE @like ORDER BY b.BookingId DESC", new { like });
            if (await Can("Users.View"))
                m.Users = await _db.QueryAsync("SELECT TOP 10 UserId, FullName, Email, Mobile, Status FROM dbo.Users WHERE IsDeleted = 0 AND (FullName LIKE @like OR Email LIKE @like OR Mobile LIKE @like) ORDER BY UserId DESC", new { like });
            if (await Can("Listings.View"))
                m.Listings = await _db.QueryAsync("SELECT TOP 10 ListingId, PublicRef, Name, Status, OwnerType FROM dbo.Listings WHERE IsDeleted = 0 AND (Name LIKE @like OR PublicRef LIKE @like OR Brand LIKE @like) ORDER BY ListingId DESC", new { like });
            if (await Can("Members.View"))
                m.Members = await _db.QueryAsync("SELECT TOP 10 p.UserId, p.DisplayName, p.Status, u.Email FROM dbo.MemberProfiles p JOIN dbo.Users u ON u.UserId = p.UserId WHERE p.DisplayName LIKE @like OR u.Email LIKE @like ORDER BY p.UserId DESC", new { like });
        }
        return View(m);
    }
}
