using System.Globalization;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class LocationForm
{
    public int LocationId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Address { get; set; } = "";
    public string Emirate { get; set; } = "";
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public int? ManagerStaffId { get; set; }
    public string? PickupInstructions { get; set; }
    public string Status { get; set; } = "Active";
    public string?[] Opens { get; set; } = new string?[7];
    public string?[] Closes { get; set; } = new string?[7];
    public bool[] Closed { get; set; } = new bool[7];
}

public sealed class LocationFormModel
{
    public required LocationForm Form { get; init; }
    public List<Row> Staff { get; init; } = new();
    public int Items { get; init; }
}

public sealed class EmirateForm
{
    public int EmirateId { get; set; }
    public string NameEn { get; set; } = "";
    public string? NameAr { get; set; }
    public int SortOrder { get; set; }
}

[Route("admin/locations")]
public sealed class LocationsController : AdminBaseController
{
    public static readonly string[] Days = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly ISettingsService _s;
    public LocationsController(IDb db, IAuditService audit, ISettingsService s) { _db = db; _audit = audit; _s = s; }

    [HttpGet("")]
    [RequirePermission("Locations.View")]
    public Task<IActionResult> Index()
    {
        var def = new ListDef
        {
            Name = "Rently locations",
            Select = @"SELECT r.LocationId, r.Code, r.Name, r.Address, r.Emirate, r.Phone, r.Status, s.FullName AS ManagerName,
                       (SELECT COUNT(1) FROM dbo.Listings l WHERE l.RentlyLocationId = r.LocationId AND l.IsDeleted = 0) AS Items FROM dbo.RentlyLocations r LEFT JOIN dbo.StaffAccounts s ON s.StaffId = r.ManagerStaffId",
            Where = "r.IsDeleted = 0",
            Columns = new[] { new Col("Name", "Location"), new Col("Code", "Code"), new Col("Emirate", RegionLabel), new Col("Address", "Address", Sortable: false), new Col("Phone", "Phone"), new Col("ManagerName", "Manager"), new Col("Items", "Items", ColKind.Number), new Col("Status", "Status", ColKind.Status) },
            SearchSql = new[] { "r.Name", "r.Code", "r.Address" },
            StatusSql = "Status",
            Tabs = new[] { new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("active", "Active", new[] { "Active" }), new StatusTab("inactive", "Inactive", new[] { "Inactive" }) },
            DefaultSort = "x.Name ASC",
        };
        ViewData["Head"] = Head("Rently locations", "Stores and depots where Rently-owned items are picked up and returned.", "Locations",
            actions: new HtmlString(Link("/admin/locations/emirates", "Manage emirates").ToString() + " " + Link("/admin/locations/new", "Add location", "btn btn-primary").ToString()));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/locations/{LocationId}", EmptyIcon = "geo-alt", EmptyTitle = "No locations yet", EmptyText = "Add a location before adding Rently-owned items." };
        return ListPage(def, ListView, null, "Rently locations");
    }

    private async Task<LocationFormModel> Build(LocationForm f) => new()
    {
        Form = f,
        Staff = await _db.QueryAsync("SELECT StaffId, FullName FROM dbo.StaffAccounts WHERE IsDeleted = 0 AND Status = N'Active' ORDER BY FullName"),
        Items = f.LocationId == 0 ? 0 : await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE RentlyLocationId = @id AND IsDeleted = 0", new { id = f.LocationId }),
    };

    [HttpGet("new")]
    [RequirePermission("Locations.Create")]
    public async Task<IActionResult> New()
    {
        var f = new LocationForm();
        for (var d = 0; d < 7; d++) { f.Opens[d] = "09:00"; f.Closes[d] = "21:00"; }
        return View("Form", await Build(f));
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Locations.View")]
    public async Task<IActionResult> Edit(int id)
    {
        var r = await _db.QuerySingleAsync("SELECT * FROM dbo.RentlyLocations WHERE LocationId = @id AND IsDeleted = 0", new { id });
        if (r is null) return NotFound();
        var f = new LocationForm
        {
            LocationId = id, Code = r.Str("Code"), Name = r.Str("Name"), Address = r.Str("Address"), Emirate = r.Str("Emirate"), Latitude = r.Has("Latitude") ? r.Dec("Latitude") : null,
            Longitude = r.Has("Longitude") ? r.Dec("Longitude") : null, Phone = r.Str("Phone"), Email = r.StrOrNull("Email"), ManagerStaffId = r.IntOrNull("ManagerStaffId"),
            PickupInstructions = r.StrOrNull("PickupInstructions"), Status = r.Str("Status"),
        };
        foreach (var h in await _db.QueryAsync("SELECT * FROM dbo.RentlyLocationHours WHERE LocationId = @id", new { id }))
        {
            var d = h.Int("DayOfWeek");
            f.Opens[d] = h.Str("OpensAt").Length >= 5 ? h.Str("OpensAt")[..5] : null;
            f.Closes[d] = h.Str("ClosesAt").Length >= 5 ? h.Str("ClosesAt")[..5] : null;
            f.Closed[d] = h.Bool("IsClosed");
        }
        return View("Form", await Build(f));
    }

    [HttpPost("save")]
    [RequirePermission("Locations.Edit")]
    public async Task<IActionResult> Save(LocationForm f)
    {
        f.Code = Clean(f.Code, 20).ToUpperInvariant(); f.Name = Clean(f.Name, 120); f.Address = Clean(f.Address, 300); f.Phone = Clean(f.Phone, 30); f.Email = Clean(f.Email, 256); f.PickupInstructions = Clean(f.PickupInstructions, 1000);
        if (f.Opens.Length != 7) f.Opens = new string?[7];
        if (f.Closes.Length != 7) f.Closes = new string?[7];
        if (f.Closed.Length != 7) f.Closed = new bool[7];
        if (f.Code.Length < 2 || !f.Code.All(c => char.IsLetterOrDigit(c) || c == '-')) ModelState.AddModelError("Code", "Use 2–20 letters, numbers or hyphens.");
        if (f.Name.Length < 3) ModelState.AddModelError("Name", "Enter the location name.");
        if (f.Address.Length < 5) ModelState.AddModelError("Address", "Enter the address.");
        if (!_s.GetList(SettingKeys.Emirates).Contains(f.Emirate)) ModelState.AddModelError("Emirate", "Choose an emirate.");
        if (!Validation.IsPhone(f.Phone)) ModelState.AddModelError("Phone", "Enter a valid phone number.");
        if (f.Email.Length > 0 && !Validation.IsEmail(f.Email)) ModelState.AddModelError("Email", "Enter a valid email.");
        if (f.Latitude is < -90 or > 90 || f.Longitude is < -180 or > 180) ModelState.AddModelError("Latitude", "Latitude must be −90…90 and longitude −180…180.");
        if (f.Status is not ("Active" or "Inactive")) ModelState.AddModelError("Status", "Choose a status.");
        for (var d = 0; d < 7; d++)
        {
            if (f.Closed[d]) continue;
            if (!TimeSpan.TryParseExact(f.Opens[d] ?? "", "hh\\:mm", CultureInfo.InvariantCulture, out var o) || !TimeSpan.TryParseExact(f.Closes[d] ?? "", "hh\\:mm", CultureInfo.InvariantCulture, out var c) || c <= o)
                ModelState.AddModelError("Hours", $"Check the opening hours for {Days[d]}.");
        }
        Row? existing = null;
        if (f.LocationId > 0) { existing = await _db.QuerySingleAsync("SELECT * FROM dbo.RentlyLocations WHERE LocationId = @id AND IsDeleted = 0", new { id = f.LocationId }); if (existing is null) return NotFound(); }
        else if (!await Can("Locations.Create")) return Forbid();
        if (f.Status == "Inactive" && f.LocationId > 0 && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE RentlyLocationId = @id AND IsDeleted = 0 AND Status = N'Published'", new { id = f.LocationId }) > 0)
            ModelState.AddModelError("Status", "Move or unpublish the items at this location before deactivating it.");
        if (!ModelState.IsValid) return View("Form", await Build(f));
        try
        {
            var id = await _db.InTransactionAsync(async tx =>
            {
                var a = new { f.Code, f.Name, f.Address, f.Emirate, f.Latitude, f.Longitude, f.Phone, email = f.Email.Length > 0 ? f.Email : null, f.ManagerStaffId, pi = f.PickupInstructions.Length > 0 ? f.PickupInstructions : null, f.Status, id = f.LocationId };
                var lid = f.LocationId;
                if (lid == 0)
                    lid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.RentlyLocations (Code, Name, Address, Emirate, Latitude, Longitude, Phone, Email, ManagerStaffId, PickupInstructions, Status)
                                                      OUTPUT INSERTED.LocationId VALUES (@Code, @Name, @Address, @Emirate, @Latitude, @Longitude, @Phone, @email, @ManagerStaffId, @pi, @Status)", a, tx);
                else
                    await _db.ExecuteAsync(@"UPDATE dbo.RentlyLocations SET Code = @Code, Name = @Name, Address = @Address, Emirate = @Emirate, Latitude = @Latitude, Longitude = @Longitude, Phone = @Phone, Email = @email,
                                             ManagerStaffId = @ManagerStaffId, PickupInstructions = @pi, Status = @Status, UpdatedUtc = SYSUTCDATETIME() WHERE LocationId = @id", a, tx);
                await _db.ExecuteAsync("DELETE FROM dbo.RentlyLocationHours WHERE LocationId = @lid", new { lid }, tx);
                for (var d = 0; d < 7; d++)
                    await _db.ExecuteAsync("INSERT INTO dbo.RentlyLocationHours (LocationId, DayOfWeek, OpensAt, ClosesAt, IsClosed) VALUES (@lid, @d, @o, @c, @closed)",
                        new { lid, d = (byte)d, o = f.Closed[d] ? null : f.Opens[d], c = f.Closed[d] ? null : f.Closes[d], closed = f.Closed[d] }, tx);
                await _audit.LogAsync(f.LocationId == 0 ? "Added Rently location" : "Updated Rently location", "Locations", f.Code, existing is null ? null : $"{existing.Str("Name")} ({existing.Str("Status")})", $"{f.Name} ({f.Status})", tx: tx);
                return lid;
            });
            Flash("Location saved.");
            return Redirect($"/admin/locations/{id}");
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex))
        {
            ModelState.AddModelError("Code", "Another location uses this code.");
            return View("Form", await Build(f));
        }
    }

    // ---------------- Emirates (served areas) — QA F-10 ----------------

    [HttpGet("emirates")]
    [RequirePermission("Locations.View")]
    public async Task<IActionResult> EmiratesList()
    {
        ViewData["Head"] = Head(Country.Regions, $"The served areas shown in every {RegionLabel.ToLowerInvariant()} dropdown and filter across the site.", "Locations", "/admin/locations");
        return View("Emirates", await _db.QueryAsync("SELECT EmirateId, NameEn, NameAr, SortOrder, IsActive FROM dbo.Emirates ORDER BY SortOrder, NameEn"));
    }

    [HttpPost("emirates/save")]
    [RequirePermission("Locations.Edit")]
    public async Task<IActionResult> SaveEmirate(EmirateForm f)
    {
        f.NameEn = Clean(f.NameEn, 80);
        f.NameAr = Clean(f.NameAr, 80);
        if (f.NameEn.Length < 2) { FlashError("Enter the emirate name (at least 2 characters)."); return Redirect("/admin/locations/emirates"); }
        if (f.SortOrder is < 0 or > 999) f.SortOrder = 0;
        try
        {
            await _db.InTransactionAsync(async tx =>
            {
                var a = new { f.NameEn, NameAr = string.IsNullOrWhiteSpace(f.NameAr) ? null : f.NameAr, f.SortOrder, f.EmirateId };
                if (f.EmirateId == 0)
                    await _db.ExecuteAsync("INSERT INTO dbo.Emirates (NameEn, NameAr, SortOrder, IsActive) VALUES (@NameEn, @NameAr, @SortOrder, 1)", a, tx);
                else if (await _db.ExecuteAsync("UPDATE dbo.Emirates SET NameEn = @NameEn, NameAr = @NameAr, SortOrder = @SortOrder WHERE EmirateId = @EmirateId", a, tx) == 0)
                    throw new BusinessException("That emirate no longer exists.");
                await SyncEmiratesSettingAsync(tx);
                await _audit.LogAsync(f.EmirateId == 0 ? "Added emirate" : "Updated emirate", "Locations", f.NameEn, null, f.NameEn, tx: tx);
            });
            await _s.LoadAsync();
            Flash($"{RegionLabel} saved.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex)) { FlashError("Another emirate already uses that name."); }
        return Redirect("/admin/locations/emirates");
    }

    [HttpPost("emirates/{id:int}/toggle")]
    [RequirePermission("Locations.Edit")]
    public async Task<IActionResult> ToggleEmirate(int id)
    {
        var e = await _db.QuerySingleAsync("SELECT NameEn, IsActive FROM dbo.Emirates WHERE EmirateId = @id", new { id });
        if (e is null) return NotFound();
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.Emirates SET IsActive = CASE WHEN IsActive = 1 THEN 0 ELSE 1 END WHERE EmirateId = @id", new { id }, tx);
            await SyncEmiratesSettingAsync(tx);
            await _audit.LogAsync(e.Bool("IsActive") ? "Deactivated emirate" : "Activated emirate", "Locations", e.Str("NameEn"), tx: tx);
        });
        await _s.LoadAsync();
        Flash(e.Bool("IsActive") ? $"{RegionLabel} deactivated. It no longer appears in dropdowns; existing records keep their value." : $"{RegionLabel} activated.");
        return Redirect("/admin/locations/emirates");
    }

    /// <summary>Mirrors active emirate names (in sort order) into the locations.emirates setting that every
    /// public and admin emirate dropdown reads, so the table is the single source of truth.</summary>
    private Task SyncEmiratesSettingAsync(DbTx tx) =>
        _db.ExecuteAsync(@"DECLARE @csv NVARCHAR(MAX);
                           SELECT @csv = STRING_AGG(NameEn, N'|') WITHIN GROUP (ORDER BY SortOrder, NameEn) FROM dbo.Emirates WHERE IsActive = 1;
                           IF EXISTS (SELECT 1 FROM dbo.SystemSettings WHERE [Key] = N'locations.emirates')
                               UPDATE dbo.SystemSettings SET Value = @csv, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = N'System' WHERE [Key] = N'locations.emirates';
                           ELSE
                               INSERT INTO dbo.SystemSettings ([Key], Category, Value, IsSecret, UpdatedBy) VALUES (N'locations.emirates', N'locations', @csv, 0, N'System');", null, tx);
}
