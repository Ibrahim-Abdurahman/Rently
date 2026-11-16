using Microsoft.AspNetCore.Mvc;
using Rently.Data;
using Rently.Security;
using Rently.Services;

namespace Rently.Infrastructure;

public sealed class ShellModel
{
    public required string Area { get; init; }
    public required NavGroup[] Nav { get; init; }
    public Dictionary<string, int> Counts { get; init; } = new();
    public List<Row> Latest { get; init; } = new();
    public int Unread { get; init; }
    public decimal? Available { get; init; }
    public string ActivePath { get; init; } = "";
    public Guid? PhotoId { get; init; }
}

/// <summary>Builds the portal sidebar (badges, permission-filtered admin menu) and the notification bell from the database.</summary>
public sealed class PortalShellViewComponent : ViewComponent
{
    private readonly IDb _db;
    private readonly IPermissionService _perm;
    private readonly IFinanceService _finance;
    public PortalShellViewComponent(IDb db, IPermissionService perm, IFinanceService finance) { _db = db; _perm = perm; _finance = finance; }

    public async Task<IViewComponentResult> InvokeAsync(string area, string part)
    {
        var user = HttpContext.User;
        var counts = new Dictionary<string, int>();
        List<Row> latest; int unread; decimal? available = null; Guid? photo = null;
        NavGroup[] nav;
        if (area == "admin")
        {
            var sid = user.StaffId();
            var groups = new List<NavGroup>();
            foreach (var g in Navigation.Admin)
            {
                var items = new List<NavItem>();
                foreach (var i in g.Items) if (i.Permission is null || await _perm.HasAsync(user, i.Permission)) items.Add(i);
                if (items.Count > 0) groups.Add(new NavGroup(g.Title, items.ToArray()));
            }
            nav = groups.ToArray();
            if (part == "sidebar")
            {
                var r = await _db.QuerySingleAsync(@"SELECT
                    (SELECT COUNT(1) FROM dbo.MemberApplications WHERE Status IN (N'Pending', N'Info requested')) AS applications,
                    (SELECT COUNT(1) FROM dbo.UserDocuments WHERE Status = N'Under Review' AND IsDeleted = 0) AS documents,
                    (SELECT COUNT(1) FROM dbo.Listings WHERE Status = N'Pending Approval' AND IsDeleted = 0) AS listings,
                    (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerType = 'R' AND Status IN (N'Confirmed', N'Ready for Pickup') AND StartUtc < DATEADD(DAY, 1, SYSUTCDATETIME())) AS pickups,
                    (SELECT COUNT(1) FROM dbo.Bookings WHERE Status = N'Overdue') AS late,
                    (SELECT COUNT(1) FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId WHERE e.Status = N'Pending' AND b.OwnerType = 'R') AS extensions,
                    (SELECT COUNT(1) FROM dbo.Disputes WHERE Status IN (N'Open', N'Under Review')) AS disputes,
                    (SELECT COUNT(1) FROM dbo.SupportCases WHERE Status <> N'Resolved') AS cases,
                    (SELECT COUNT(1) FROM dbo.Refunds WHERE Status IN (N'Requested', N'Failed')) AS refunds,
                    (SELECT COUNT(1) FROM dbo.MemberPayouts WHERE Status IN (N'Requested', N'Approved', N'Processing')) AS payouts,
                    (SELECT COUNT(1) FROM dbo.Reviews WHERE Status = N'Reported') + (SELECT COUNT(1) FROM dbo.ListingReports WHERE Status <> N'Resolved') AS reviews");
                if (r is not null) foreach (var k in r.Keys) counts["a." + k] = r.Int(k);
            }
            (latest, unread, photo) = await SharedAsync("StaffId", "dbo.StaffAccounts", sid);
        }
        else
        {
            var uid = user.UserId();
            nav = area == "member" ? Navigation.Member : Navigation.Customer;
            if (part is "sidebar" or "account")
            {
                var r = await _db.QuerySingleAsync(@"SELECT
                    (SELECT COUNT(1) FROM dbo.Bookings WHERE RenterUserId = @uid AND Status IN (N'Confirmed', N'Ready for Pickup', N'Pending Owner Approval')) AS pickups,
                    (SELECT COUNT(1) FROM dbo.Bookings WHERE RenterUserId = @uid AND Status IN (N'Active Rental', N'Return Due', N'Overdue', N'Extension Requested')) AS active,
                    (SELECT COUNT(1) FROM dbo.Notifications WHERE UserId = @uid AND IsRead = 0 AND IsDeleted = 0) AS notifications,
                    (SELECT COUNT(1) FROM dbo.Messages m JOIN dbo.Conversations c ON c.ConversationId = m.ConversationId
                       WHERE (c.RenterUserId = @uid OR c.OwnerUserId = @uid) AND m.ReadUtc IS NULL AND m.IsRemoved = 0 AND (m.SenderUserId IS NULL OR m.SenderUserId <> @uid)) AS messages,
                    (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND Status = N'Pending Owner Approval') AS requests,
                    (SELECT COUNT(1) FROM dbo.Bookings WHERE OwnerUserId = @uid AND ((Status IN (N'Confirmed', N'Ready for Pickup') AND StartUtc < DATEADD(HOUR, 24, SYSUTCDATETIME())) OR (Status IN (N'Return Due', N'Overdue')))) AS handover,
                    (SELECT COUNT(1) FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId WHERE b.OwnerUserId = @uid AND e.Status = N'Pending') AS extensions", new { uid });
                if (r is not null)
                {
                    counts["c.pickups"] = r.Int("pickups"); counts["c.active"] = r.Int("active"); counts["c.notifications"] = r.Int("notifications"); counts["c.messages"] = r.Int("messages");
                    counts["m.requests"] = r.Int("requests"); counts["m.handover"] = r.Int("handover"); counts["m.extensions"] = r.Int("extensions");
                }
                if (area == "member") available = (await _finance.BalancesAsync(uid)).Available;
            }
            (latest, unread, photo) = await SharedAsync("UserId", "dbo.Users", uid);
        }
        var model = new ShellModel { Area = area, Nav = nav, Counts = counts, Latest = latest, Unread = unread, Available = available, ActivePath = HttpContext.Request.Path + HttpContext.Request.QueryString, PhotoId = photo };
        return View(part switch { "sidebar" => "Sidebar", "account" => "Account", _ => "Topbar" }, model);
    }

    /// <summary>
    /// Latest notifications, unread count and profile photo. The sidebar and the topbar are both rendered on every portal page,
    /// so the result is cached for the rest of the request instead of being queried twice.
    /// <paramref name="idColumn"/> and <paramref name="accountTable"/> are fixed values from this class, never input.
    /// </summary>
    private async Task<(List<Row> Latest, int Unread, Guid? Photo)> SharedAsync(string idColumn, string accountTable, int id)
    {
        var key = "shell:" + idColumn + ":" + id;
        if (HttpContext.Items.TryGetValue(key, out var cached) && cached is ValueTuple<List<Row>, int, Guid?> hit) return hit;
        var latest = await _db.QueryAsync($"SELECT TOP 6 NotificationId, Title, Link, IsRead, CreatedUtc FROM dbo.Notifications WHERE {idColumn} = @id AND IsDeleted = 0 ORDER BY NotificationId DESC", new { id });
        var unread = await _db.ScalarAsync<int>($"SELECT COUNT(1) FROM dbo.Notifications WHERE {idColumn} = @id AND IsRead = 0 AND IsDeleted = 0", new { id });
        var photo = await _db.ScalarAsync<Guid?>($"SELECT ProfileFileId FROM {accountTable} WHERE {idColumn} = @id", new { id });
        var result = (latest, unread, photo);
        HttpContext.Items[key] = result;
        return result;
    }
}
