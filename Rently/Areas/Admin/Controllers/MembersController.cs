using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class ApplicationDetailModel
{
    public required Row App { get; init; }
    public List<Row> Documents { get; init; } = new();
    public List<Row> Others { get; init; } = new();
    public bool Overdue { get; init; }
    public bool RequireVerifiedId { get; init; }
}

public sealed class MemberDetailModel
{
    public required Row Member { get; init; }
    public required MemberBalances Balances { get; init; }
    public List<Row> Listings { get; init; } = new();
    public List<Row> Bookings { get; init; } = new();
    public List<Row> Payouts { get; init; } = new();
    public List<Row> History { get; init; } = new();
    public Row? Account { get; init; }
}

[Route("admin/members")]
public sealed class MembersController : AdminBaseController
{
    public static readonly string[] Tiers = { "Standard", "Trusted", "Top member", "Business" };
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly ISettingsService _s;
    private readonly IFinanceService _finance;
    public MembersController(IDb db, IAuditService audit, INotificationService notify, ISettingsService s, IFinanceService finance) { _db = db; _audit = audit; _notify = notify; _s = s; _finance = finance; }

    [HttpGet("applications")]
    [RequirePermission("Members.View")]
    public Task<IActionResult> Applications()
    {
        var sla = _s.GetInt(SettingKeys.MemberApprovalSlaHours, 24);
        var def = new ListDef
        {
            Name = "Member applications",
            Select = @"SELECT a.ApplicationId, a.UserId, a.DisplayName, a.Emirate, a.PublicArea, a.Status, a.SubmittedUtc, a.DecidedUtc, u.FullName, u.Email, u.ProfileFileId AS Photo, u.IdentityVerified,
                       CASE WHEN a.Status IN (N'Pending', N'Info requested') AND DATEADD(HOUR, @sla, a.SubmittedUtc) < SYSUTCDATETIME() THEN N'Overdue' ELSE N'' END AS Sla
                       FROM dbo.MemberApplications a JOIN dbo.Users u ON u.UserId = a.UserId",
            BaseArgs = new() { ["sla"] = sla },
            Columns = new[]
            {
                new Col("FullName", "Applicant", ColKind.Person, SubKey: "Email", ImageKey: "Photo"),
                new Col("DisplayName", "Display name"), new Col("Emirate", RegionLabel), new Col("IdentityVerified", "ID verified", ColKind.Bool),
                new Col("SubmittedUtc", "Submitted", ColKind.DateTime), new Col("Sla", $"SLA ({sla} h)", ColKind.Status), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "u.FullName", "u.Email", "a.DisplayName" },
            Filters = new[] { new Filter("emirate", RegionLabel, "a.Emirate", Opts(Emirates())) },
            StatusSql = "Status",
            Tabs = new[]
            {
                new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("pending", "Pending", new[] { "Pending" }), new StatusTab("info", "Info requested", new[] { "Info requested" }),
                new StatusTab("approved", "Approved", new[] { "Approved" }), new StatusTab("rejected", "Rejected", new[] { "Rejected" }),
            },
            DefaultSort = "x.SubmittedUtc ASC",
            DateSql = "a.SubmittedUtc",
        };
        ViewData["Head"] = Head("Member applications", "People asking for listing privileges.", "Members", "/admin/members");
        ViewData["Table"] = new TableOptions { RowHref = "/admin/members/applications/{ApplicationId}", EmptyIcon = "person-badge", EmptyTitle = "No applications" };
        return ListPage(def, ListView, null, "Member applications");
    }

    [HttpGet("applications/{id:int}")]
    [RequirePermission("Members.View")]
    public async Task<IActionResult> Application(int id)
    {
        var a = await _db.QuerySingleAsync(@"SELECT a.*, u.FullName, u.Email, u.Mobile, u.IdentityVerified, u.EmailVerified, u.Status AS UserStatus, u.CreatedUtc AS JoinedUtc, u.ProfileFileId,
                                             s.FullName AS DeciderName FROM dbo.MemberApplications a JOIN dbo.Users u ON u.UserId = a.UserId LEFT JOIN dbo.StaffAccounts s ON s.StaffId = a.DecidedBy
                                             WHERE a.ApplicationId = @id", new { id });
        if (a is null) return NotFound();
        var uid = a.Int("UserId");
        return View(new ApplicationDetailModel
        {
            App = a,
            Documents = await _db.QueryAsync("SELECT DocumentId, DocType, Status, FileId, ExpiryDate, CreatedUtc FROM dbo.UserDocuments WHERE UserId = @uid AND IsDeleted = 0 ORDER BY DocumentId DESC", new { uid }),
            Others = await _db.QueryAsync("SELECT ApplicationId, Status, SubmittedUtc, DecisionReason FROM dbo.MemberApplications WHERE UserId = @uid AND ApplicationId <> @id ORDER BY ApplicationId DESC", new { uid, id }),
            Overdue = a.Str("Status") is "Pending" or "Info requested" && a.Date("SubmittedUtc").AddHours(_s.GetInt(SettingKeys.MemberApprovalSlaHours, 24)) < DateTime.UtcNow,
            RequireVerifiedId = _s.GetBool(SettingKeys.MemberRequireVerifiedId, true),
        });
    }

    [HttpPost("applications/{id:int}/approve")]
    [RequirePermission("Members.Approve")]
    public async Task<IActionResult> Approve(int id)
    {
        var back = $"/admin/members/applications/{id}";
        var a = await _db.QuerySingleAsync("SELECT a.*, u.IdentityVerified, u.IsMember FROM dbo.MemberApplications a JOIN dbo.Users u ON u.UserId = a.UserId WHERE a.ApplicationId = @id", new { id });
        if (a is null) return NotFound();
        if (a.Str("Status") is not ("Pending" or "Info requested")) { FlashError("This application has already been decided."); return Redirect(back); }
        if (_s.GetBool(SettingKeys.MemberRequireVerifiedId, true) && !a.Bool("IdentityVerified")) { FlashError("Verify the applicant's ID documents first (Users › ID verification)."); return Redirect(back); }
        var uid = a.Int("UserId");
        try
        {
            await _db.InTransactionAsync(async tx =>
            {
                var n = await _db.ExecuteAsync("UPDATE dbo.MemberApplications SET Status = N'Approved', DecidedUtc = SYSUTCDATETIME(), DecidedBy = @sid WHERE ApplicationId = @id AND Status IN (N'Pending', N'Info requested')", new { id, sid = StaffId }, tx);
                if (n != 1) throw new BusinessException("This application has already been decided.");
                var exists = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.MemberProfiles WHERE UserId = @uid", new { uid }, tx) > 0;
                if (exists)
                    await _db.ExecuteAsync("UPDATE dbo.MemberProfiles SET DisplayName = @dn, Bio = @bio, PublicArea = @pa, Emirate = @em, Status = N'Approved', UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @uid",
                        new { uid, dn = a.Str("DisplayName"), bio = a.Str("Bio"), pa = a.Str("PublicArea"), em = a.Str("Emirate") }, tx);
                else
                    await _db.ExecuteAsync("INSERT INTO dbo.MemberProfiles (UserId, DisplayName, Bio, PublicArea, Emirate) VALUES (@uid, @dn, @bio, @pa, @em)",
                        new { uid, dn = a.Str("DisplayName"), bio = a.Str("Bio"), pa = a.Str("PublicArea"), em = a.Str("Emirate") }, tx);
                await _db.ExecuteAsync("UPDATE dbo.MemberPayoutAccounts SET IsDefault = 0 WHERE UserId = @uid", new { uid }, tx);
                await _db.ExecuteAsync(@"INSERT INTO dbo.MemberPayoutAccounts (UserId, BankName, AccountHolder, IbanEncrypted, IbanLast4, BankCode, IsDefault, ActiveFromUtc)
                                         VALUES (@uid, @bank, @holder, @iban, @last4, @bankCode, 1, SYSUTCDATETIME())",
                    new { uid, bank = a.Str("BankName"), holder = a.Str("AccountHolder"), iban = a.Str("IbanEncrypted"), last4 = a.Str("IbanLast4"), bankCode = a.Has("BankCode") ? a.StrOrNull("BankCode") : null }, tx);
                if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0", new { uid }, tx) == 0)
                    await _db.ExecuteAsync("INSERT INTO dbo.MemberLocations (UserId, Name, Address, PublicArea, Emirate, IsDefault) VALUES (@uid, N'Main pickup', @addr, @pa, @em, 1)",
                        new { uid, addr = a.Str("PickupAddress"), pa = a.Str("PublicArea"), em = a.Str("Emirate") }, tx);
                await _db.ExecuteAsync("IF NOT EXISTS (SELECT 1 FROM dbo.UserRoles WHERE UserId = @uid AND Role = N'Member') INSERT INTO dbo.UserRoles (UserId, Role) VALUES (@uid, N'Member')", new { uid }, tx);
                await _db.ExecuteAsync("UPDATE dbo.Users SET IsMember = 1, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = @by WHERE UserId = @uid", new { uid, by = User.DisplayName() }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.MemberStatusHistory (UserId, OldStatus, NewStatus, Reason, ByStaffId) VALUES (@uid, N'Applicant', N'Approved', N'Application approved', @sid)", new { uid, sid = StaffId }, tx);
                await _audit.LogAsync("Approved member application", "Members", "MA-" + id, a.Str("Status"), "Approved", tx: tx);
                await _notify.NotifyUserAsync(uid, "member.approved", "Customer", new Dictionary<string, string?>(), "/member", tx);
            });
            Flash("Application approved. The user can now list items.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return Redirect(back);
    }

    [HttpPost("applications/{id:int}/reject")]
    [RequirePermission("Members.Approve")]
    public Task<IActionResult> Reject(int id, string? reason) => Decide(id, "Rejected", reason, "member.rejected");

    [HttpPost("applications/{id:int}/request-info")]
    [RequirePermission("Members.Approve")]
    public Task<IActionResult> RequestInfo(int id, string? reason) => Decide(id, "Info requested", reason, "member.info_requested");

    private async Task<IActionResult> Decide(int id, string status, string? reason, string ev)
    {
        var back = $"/admin/members/applications/{id}";
        reason = Clean(reason, 600);
        if (reason.Length < 10) { FlashError("Write at least 10 characters for the applicant."); return Redirect(back); }
        var a = await _db.QuerySingleAsync("SELECT UserId, Status FROM dbo.MemberApplications WHERE ApplicationId = @id", new { id });
        if (a is null) return NotFound();
        if (a.Str("Status") is not ("Pending" or "Info requested")) { FlashError("This application has already been decided."); return Redirect(back); }
        await _db.ExecuteAsync(status == "Rejected"
            ? "UPDATE dbo.MemberApplications SET Status = @status, DecisionReason = @reason, DecidedUtc = SYSUTCDATETIME(), DecidedBy = @sid WHERE ApplicationId = @id"
            : "UPDATE dbo.MemberApplications SET Status = @status, InfoRequest = @reason, ApplicantReply = NULL WHERE ApplicationId = @id", new { id, status, reason, sid = StaffId });
        await _audit.LogAsync(status == "Rejected" ? "Rejected member application" : "Requested more information", "Members", "MA-" + id, a.Str("Status"), status + " – " + reason);
        await _notify.NotifyUserAsync(a.Int("UserId"), ev, "Customer", new Dictionary<string, string?> { ["reason"] = reason }, "/customer/become-member");
        Flash(status == "Rejected" ? "Application rejected." : "Information requested from the applicant.");
        return Redirect(back);
    }

    [HttpGet("")]
    [RequirePermission("Members.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Members",
            Select = @"SELECT p.UserId, p.DisplayName, p.Emirate, p.PublicArea, p.Status, p.Tier, p.Rating, p.RatingCount, p.CompletedRentals, p.ApprovedUtc, u.Email, u.ProfileFileId AS Photo,
                       (SELECT COUNT(1) FROM dbo.Listings l WHERE l.OwnerUserId = p.UserId AND l.IsDeleted = 0 AND l.Status = N'Published') AS Listings,
                       (SELECT COALESCE(SUM(e.NetAmount), 0) FROM dbo.MemberEarnings e WHERE e.MemberUserId = p.UserId AND e.Status <> N'Cancelled') AS Earnings
                       FROM dbo.MemberProfiles p JOIN dbo.Users u ON u.UserId = p.UserId",
            Columns = new[]
            {
                new Col("DisplayName", "Member", ColKind.Person, SubKey: "Email", ImageKey: "Photo"),
                new Col("Emirate", RegionLabel), new Col("Tier", "Tier"), new Col("Listings", "Live listings", ColKind.Number), new Col("CompletedRentals", "Rentals", ColKind.Number),
                new Col("Rating", "Rating", ColKind.Number), new Col("Earnings", "Lifetime net", ColKind.Money), new Col("ApprovedUtc", "Member since", ColKind.Date), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "p.DisplayName", "u.Email", "u.FullName" },
            Filters = new[] { new Filter("emirate", RegionLabel, "p.Emirate", Opts(Emirates())), new Filter("tier", "Tier", "p.Tier", Opts(Tiers)) },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("approved", "Active", new[] { "Approved" }), new StatusTab("suspended", "Suspended", new[] { "Suspended" }) },
            DefaultSort = "x.ApprovedUtc DESC",
        };
        ViewData["Head"] = Head("Members", "Approved members who can list items.", "Members", actions: Link("/admin/members/applications", "Applications"));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/members/{UserId}", EmptyIcon = "person-badge", EmptyTitle = "No members yet" };
        return ListPage(def, ListView, null, "Members");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Members.View")]
    public async Task<IActionResult> Details(int id)
    {
        var m = await _db.QuerySingleAsync("SELECT p.*, u.FullName, u.Email, u.Mobile, u.ProfileFileId, u.Status AS UserStatus FROM dbo.MemberProfiles p JOIN dbo.Users u ON u.UserId = p.UserId WHERE p.UserId = @id", new { id });
        if (m is null) return NotFound();
        return View(new MemberDetailModel
        {
            Member = m,
            Balances = await _finance.BalancesAsync(id),
            Listings = await _db.QueryAsync(@"SELECT l.ListingId, l.PublicRef, l.Name, l.Status, l.DailyPrice, l.Rating, l.BookingCount, img.FileId AS Img, img.StaticPath AS ImgPath FROM dbo.Listings l
                                              OUTER APPLY (SELECT TOP 1 FileId, StaticPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img
                                              WHERE l.OwnerUserId = @id AND l.IsDeleted = 0 ORDER BY l.ListingId DESC", new { id }),
            Bookings = await _db.QueryAsync(@"SELECT TOP 30 b.BookingId, b.BookingRef, b.Status, b.StartUtc, b.CommissionBase, b.MemberEarningAmount, l.Name FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
                                              WHERE b.OwnerUserId = @id ORDER BY b.BookingId DESC", new { id }),
            Payouts = await _db.QueryAsync("SELECT TOP 30 PayoutId, PayoutRef, Amount, Status, RequestedUtc, CompletedUtc, BankReference FROM dbo.MemberPayouts WHERE MemberUserId = @id ORDER BY PayoutId DESC", new { id }),
            History = await _db.QueryAsync("SELECT h.*, s.FullName AS StaffName FROM dbo.MemberStatusHistory h LEFT JOIN dbo.StaffAccounts s ON s.StaffId = h.ByStaffId WHERE h.UserId = @id ORDER BY h.Id DESC", new { id }),
            Account = await _db.QuerySingleAsync("SELECT TOP 1 BankName, AccountHolder, IbanLast4, ActiveFromUtc FROM dbo.MemberPayoutAccounts WHERE UserId = @id AND IsDeleted = 0 AND IsDefault = 1 ORDER BY AccountId DESC", new { id }),
        });
    }

    [HttpPost("{id:int}/suspend")]
    [RequirePermission("Members.Edit")]
    public async Task<IActionResult> Suspend(int id, string? reason)
    {
        reason = Clean(reason, 600);
        if (reason.Length < 10) { FlashError("Enter a reason of at least 10 characters."); return Redirect($"/admin/members/{id}"); }
        var m = await _db.QuerySingleAsync("SELECT Status FROM dbo.MemberProfiles WHERE UserId = @id", new { id });
        if (m is null) return NotFound();
        if (m.Str("Status") == "Suspended") { FlashError("This member is already suspended."); return Redirect($"/admin/members/{id}"); }
        var actor = CurrentActor;
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.MemberProfiles SET Status = N'Suspended', UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @id", new { id }, tx);
            foreach (var l in await _db.QueryAsync("SELECT ListingId FROM dbo.Listings WHERE OwnerUserId = @id AND Status = N'Published' AND IsDeleted = 0", new { id }, tx))
                await ChangeListingStatusAsync(_db, _audit, l.Int("ListingId"), "Hidden", "Member suspended", actor, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.MemberStatusHistory (UserId, OldStatus, NewStatus, Reason, ByStaffId) VALUES (@id, N'Approved', N'Suspended', @reason, @sid)", new { id, reason, sid = StaffId }, tx);
            await _audit.LogAsync("Suspended member", "Members", "U-" + id, "Approved", "Suspended – " + reason, tx: tx);
            await _notify.NotifyUserAsync(id, "account.status_changed", "Member", new Dictionary<string, string?> { ["status"] = "a suspended member", ["reason"] = reason }, "/member", tx);
        });
        Flash("Member suspended and their live listings hidden. Existing bookings continue.");
        return Redirect($"/admin/members/{id}");
    }

    [HttpPost("{id:int}/reinstate")]
    [RequirePermission("Members.Edit")]
    public async Task<IActionResult> Reinstate(int id, string? reason)
    {
        reason = Clean(reason, 600);
        if (reason.Length < 5) { FlashError("Enter a reason."); return Redirect($"/admin/members/{id}"); }
        var actor = CurrentActor;
        try
        {
        await _db.InTransactionAsync(async tx =>
        {
            var n = await _db.ExecuteAsync("UPDATE dbo.MemberProfiles SET Status = N'Approved', UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @id AND Status = N'Suspended'", new { id }, tx);
            if (n == 0) throw new BusinessException("This member isn't suspended.");
            // Only bring back listings the suspension hid; listings staff hid for other reasons stay hidden.
            foreach (var l in await _db.QueryAsync("SELECT ListingId FROM dbo.Listings WHERE OwnerUserId = @id AND Status = N'Hidden' AND StatusReason = N'Member suspended' AND IsDeleted = 0", new { id }, tx))
                await ChangeListingStatusAsync(_db, _audit, l.Int("ListingId"), "Published", "Member reinstated", actor, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.MemberStatusHistory (UserId, OldStatus, NewStatus, Reason, ByStaffId) VALUES (@id, N'Suspended', N'Approved', @reason, @sid)", new { id, reason, sid = StaffId }, tx);
            await _audit.LogAsync("Reinstated member", "Members", "U-" + id, "Suspended", "Approved – " + reason, tx: tx);
        });
        Flash("Member reinstated and the listings hidden by the suspension are published again.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        return Redirect($"/admin/members/{id}");
    }

    [HttpPost("{id:int}/tier")]
    [RequirePermission("Members.Edit")]
    public async Task<IActionResult> Tier(int id, string tier)
    {
        if (!Tiers.Contains(tier)) { FlashError("Choose a valid tier."); return Redirect($"/admin/members/{id}"); }
        var old = await _db.ScalarAsync<string>("SELECT Tier FROM dbo.MemberProfiles WHERE UserId = @id", new { id });
        if (old is null) return NotFound();
        await _db.ExecuteAsync("UPDATE dbo.MemberProfiles SET Tier = @tier, UpdatedUtc = SYSUTCDATETIME() WHERE UserId = @id", new { id, tier });
        await _audit.LogAsync("Changed member tier", "Members", "U-" + id, old, tier);
        Flash("Tier updated.");
        return Redirect($"/admin/members/{id}");
    }
}
