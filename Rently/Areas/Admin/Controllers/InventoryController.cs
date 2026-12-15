using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Models;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class InventoryForm
{
    public int ListingId { get; set; }
    public string Name { get; set; } = "";
    public int CategoryId { get; set; }
    public int? SubcategoryId { get; set; }
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string Description { get; set; } = "";
    public string Condition { get; set; } = "Excellent";
    public decimal DailyPrice { get; set; }
    public decimal? WeeklyPrice { get; set; }
    public decimal? MonthlyPrice { get; set; }
    public decimal? Discount3Days { get; set; }
    public decimal? Discount7Days { get; set; }
    public decimal? Discount28Days { get; set; }
    public decimal Deposit { get; set; }
    public decimal? ReplacementValue { get; set; }
    public int MinDays { get; set; } = 1;
    public int MaxDays { get; set; } = 30;
    public int MinNoticeHours { get; set; } = 12;
    public int BufferHours { get; set; }
    public string PickupFrom { get; set; } = "09:00";
    public string PickupTo { get; set; } = "21:00";
    public string ReturnFrom { get; set; } = "09:00";
    public string ReturnTo { get; set; } = "20:00";
    public int RentlyLocationId { get; set; }
    public int? ReturnRentlyLocationId { get; set; }
    public string? PickupInstructions { get; set; }
    public string? ReturnInstructions { get; set; }
    public string? RentalTerms { get; set; }
    public string CancellationPolicy { get; set; } = "Moderate";
    public string? DamageTerms { get; set; }
    public int GraceMinutes { get; set; } = 60;
    public decimal? LateFeeHourly { get; set; }
    public decimal? LateFeeDailyMax { get; set; }
    public bool InstantBooking { get; set; } = true;
    public string? AssetTag { get; set; }
    public decimal? PurchasePrice { get; set; }
    public DateTime? PurchaseDate { get; set; }
    public string Status { get; set; } = "Draft";
    public string[] SpecName { get; set; } = Array.Empty<string>();
    public string[] SpecValue { get; set; } = Array.Empty<string>();
}

public sealed class InventoryFormModel
{
    public required InventoryForm Form { get; init; }
    public List<Row> Categories { get; init; } = new();
    public List<Row> Subcategories { get; init; } = new();
    public List<Row> Locations { get; init; } = new();
    public List<Row> Images { get; init; } = new();
}

public sealed class InventoryDetailModel
{
    public required Row Item { get; init; }
    public List<Row> Images { get; init; } = new();
    public List<Row> Maintenance { get; init; } = new();
    public List<Row> Conditions { get; init; } = new();
    public List<Row> Assignments { get; init; } = new();
    public List<Row> Bookings { get; init; } = new();
    public string CalendarJson { get; init; } = "{}";
}

[Route("admin/inventory")]
public sealed class InventoryController : AdminBaseController
{
    public static readonly string[] Conditions = { "Like new", "Excellent", "Very good", "Good", "Fair" };
    public static readonly string[] Statuses = { "Draft", "Published", "Unavailable", "Maintenance", "Damaged", "Archived" };
    public static readonly string[] Policies = { "Flexible", "Moderate", "Strict" };
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IFileStorage _files;
    private readonly ISettingsService _s;
    private readonly IBookingService _bookings;
    private readonly Fmt _fmt;
    public InventoryController(IDb db, IAuditService audit, IFileStorage files, ISettingsService s, IBookingService bookings, Fmt fmt) { _db = db; _audit = audit; _files = files; _s = s; _bookings = bookings; _fmt = fmt; }

    [HttpGet("")]
    [RequirePermission("Inventory.View")]
    public async Task<IActionResult> Index()
    {
        var locs = (await _db.QueryAsync("SELECT LocationId, Name FROM dbo.RentlyLocations WHERE IsDeleted = 0 ORDER BY Name")).Select(r => (r.Int("LocationId").ToString(), r.Str("Name"))).ToList();
        var def = new ListDef
        {
            Name = "Rently inventory",
            Select = @"SELECT l.ListingId, l.PublicRef, l.Name, l.AssetTag, l.Status, l.Condition, l.DailyPrice, l.BookingCount, l.UpdatedUtc, c.Name AS CategoryName, rl.Name AS LocationName,
                       img.FileId AS Img, img.StaticPath AS ImgPath,
                       CASE WHEN EXISTS (SELECT 1 FROM dbo.Bookings b WHERE b.ListingId = l.ListingId AND b.Status IN (N'Active Rental', N'Return Due', N'Overdue', N'Extension Requested')) THEN N'Rented out' ELSE N'In store' END AS Whereabouts
                       FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = l.RentlyLocationId
                       OUTER APPLY (SELECT TOP 1 FileId, StaticPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img",
            Where = "l.IsDeleted = 0 AND l.OwnerType = 'R'",
            Columns = new[]
            {
                new Col("Name", "Item", ColKind.Item, SubKey: "PublicRef", ImageKey: "Img"), new Col("AssetTag", "Asset tag"), new Col("CategoryName", "Category"), new Col("LocationName", "Location"),
                new Col("Condition", "Condition"), new Col("Whereabouts", "Now", ColKind.Status), new Col("DailyPrice", "Per day", ColKind.Money), new Col("BookingCount", "Bookings", ColKind.Number), new Col("Status", "Status", ColKind.Status),
            },
            SearchSql = new[] { "l.Name", "l.PublicRef", "l.AssetTag", "l.Brand" },
            Filters = new[] { new Filter("loc", "Location", "l.RentlyLocationId", locs) },
            StatusSql = "Status",
            Tabs = new[]
            {
                new StatusTab("all", "All", Array.Empty<string>()), new StatusTab("published", "Published", new[] { "Published" }), new StatusTab("maintenance", "Maintenance", new[] { "Maintenance" }),
                new StatusTab("damaged", "Damaged", new[] { "Damaged" }), new StatusTab("unavailable", "Unavailable / draft", new[] { "Unavailable", "Draft", "Temporarily Unavailable", "Hidden", "Suspended" }), new StatusTab("archived", "Archived", new[] { "Archived" }),
            },
            DefaultSort = "x.UpdatedUtc DESC",
        };
        ViewData["Head"] = Head("Rently inventory", "Items Rently owns, stores and maintains.", "Inventory", actions: Link("/admin/inventory/new", "Add item", "btn btn-primary"));
        ViewData["Table"] = new TableOptions { RowHref = "/admin/inventory/{ListingId}", EmptyIcon = "box-seam", EmptyTitle = "No Rently-owned items", EmptyText = "Add the first item Rently owns." };
        return await ListPage(def, ListView, null, "Rently inventory");
    }

    private async Task<InventoryFormModel> FormModel(InventoryForm f) => new()
    {
        Form = f,
        Categories = await _db.QueryAsync("SELECT CategoryId, Name, MinDeposit FROM dbo.Categories WHERE IsDeleted = 0 ORDER BY SortOrder"),
        Subcategories = await _db.QueryAsync("SELECT SubcategoryId, CategoryId, Name FROM dbo.Subcategories WHERE IsDeleted = 0 ORDER BY CategoryId, SortOrder"),
        Locations = await _db.QueryAsync("SELECT LocationId, Name, Emirate FROM dbo.RentlyLocations WHERE IsDeleted = 0 AND Status = N'Active' ORDER BY Name"),
        Images = f.ListingId == 0 ? new() : await _db.QueryAsync("SELECT ImageId, FileId, StaticPath, SortOrder FROM dbo.ListingImages WHERE ListingId = @id ORDER BY SortOrder", new { id = f.ListingId }),
    };

    [HttpGet("new")]
    [RequirePermission("Inventory.Create")]
    public async Task<IActionResult> New() => View("Form", await FormModel(new InventoryForm
    {
        GraceMinutes = _s.GetInt(SettingKeys.LateGraceMinutes, 60), LateFeeHourly = _s.GetDec(SettingKeys.LateHourlyFee, 20), LateFeeDailyMax = _s.GetDec(SettingKeys.LateDailyMax, 150),
    }));

    [HttpGet("{id:int}/edit")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var l = await _db.QuerySingleAsync("SELECT * FROM dbo.Listings WHERE ListingId = @id AND OwnerType = 'R' AND IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        var specs = await _db.QueryAsync("SELECT Name, Value FROM dbo.ListingSpecifications WHERE ListingId = @id ORDER BY SortOrder", new { id });
        decimal? D(string k) => l.Has(k) ? l.Dec(k) : null;
        string T(string k) => l.Str(k).Length >= 5 ? l.Str(k)[..5] : l.Str(k);
        var f = new InventoryForm
        {
            ListingId = id, Name = l.Str("Name"), CategoryId = l.Int("CategoryId"), SubcategoryId = l.IntOrNull("SubcategoryId"), Brand = l.StrOrNull("Brand"), Model = l.StrOrNull("Model"),
            Description = l.Str("Description"), Condition = l.Str("Condition"), DailyPrice = l.Dec("DailyPrice"), WeeklyPrice = D("WeeklyPrice"), MonthlyPrice = D("MonthlyPrice"),
            Discount3Days = D("Discount3Days"), Discount7Days = D("Discount7Days"), Discount28Days = D("Discount28Days"), Deposit = l.Dec("Deposit"), ReplacementValue = D("ReplacementValue"),
            MinDays = l.Int("MinDays"), MaxDays = l.Int("MaxDays"), MinNoticeHours = l.Int("MinNoticeHours"), BufferHours = l.Int("BufferHours"),
            PickupFrom = T("PickupFrom"), PickupTo = T("PickupTo"), ReturnFrom = T("ReturnFrom"), ReturnTo = T("ReturnTo"),
            RentlyLocationId = l.Int("RentlyLocationId"), ReturnRentlyLocationId = l.IntOrNull("ReturnRentlyLocationId"), PickupInstructions = l.StrOrNull("PickupInstructions"),
            ReturnInstructions = l.StrOrNull("ReturnInstructions"), RentalTerms = l.StrOrNull("RentalTerms"), CancellationPolicy = l.Str("CancellationPolicy"), DamageTerms = l.StrOrNull("DamageTerms"),
            GraceMinutes = l.Int("GraceMinutes"), LateFeeHourly = D("LateFeeHourly"), LateFeeDailyMax = D("LateFeeDailyMax"), InstantBooking = l.Bool("InstantBooking"),
            AssetTag = l.StrOrNull("AssetTag"), PurchasePrice = D("PurchasePrice"), PurchaseDate = l.DateOrNull("PurchaseDate"), Status = l.Str("Status"),
            SpecName = specs.Select(s => s.Str("Name")).ToArray(), SpecValue = specs.Select(s => s.Str("Value")).ToArray(),
        };
        return View("Form", await FormModel(f));
    }

    private static bool Time(string s) => TimeSpan.TryParseExact(s, "hh\\:mm", CultureInfo.InvariantCulture, out _);

    private async Task Validate(InventoryForm f, int imageCountAfter)
    {
        f.Name = Clean(f.Name, 80); f.Brand = Clean(f.Brand, 60); f.Model = Clean(f.Model, 60); f.Description = Clean(f.Description, 4000);
        f.PickupInstructions = HtmlSanitizer.Sanitize(Clean(f.PickupInstructions, 1000)); f.ReturnInstructions = HtmlSanitizer.Sanitize(Clean(f.ReturnInstructions, 1000)); f.RentalTerms = HtmlSanitizer.Sanitize(Clean(f.RentalTerms, 2000)); f.DamageTerms = HtmlSanitizer.Sanitize(Clean(f.DamageTerms, 1000)); f.AssetTag = Clean(f.AssetTag, 40);
        void E(string k, string m) => ModelState.AddModelError(k, m);
        if (f.Name.Length < 3) E("Name", "Enter the item name.");
        if (f.Description.Length < 30) E("Description", "Describe the item in at least 30 characters.");
        if (!Conditions.Contains(f.Condition)) E("Condition", "Choose a condition.");
        if (!Statuses.Contains(f.Status)) E("Status", "Choose a status.");
        if (!Policies.Contains(f.CancellationPolicy)) E("CancellationPolicy", "Choose a cancellation policy.");
        var cat = await _db.QuerySingleAsync("SELECT MinDeposit FROM dbo.Categories WHERE CategoryId = @c AND IsDeleted = 0", new { c = f.CategoryId });
        if (cat is null) E("CategoryId", "Choose a category.");
        if (f.SubcategoryId is { } sc && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Subcategories WHERE SubcategoryId = @sc AND CategoryId = @c", new { sc, c = f.CategoryId }) == 0) E("SubcategoryId", "Choose a subcategory of the selected category.");
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.RentlyLocations WHERE LocationId = @l AND IsDeleted = 0", new { l = f.RentlyLocationId }) == 0) E("RentlyLocationId", "Choose the storage location.");
        if (f.ReturnRentlyLocationId is { } rl && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.RentlyLocations WHERE LocationId = @rl AND IsDeleted = 0", new { rl }) == 0) E("ReturnRentlyLocationId", "Choose a valid return location.");
        if (f.DailyPrice is <= 0 or > 100000) E("DailyPrice", "Enter a daily price above zero.");
        if (f.WeeklyPrice is <= 0 || f.MonthlyPrice is <= 0) E("WeeklyPrice", "Weekly and monthly prices must be above zero when set.");
        var maxDisc = _s.GetDec(SettingKeys.MaxDiscount, 40);
        foreach (var (k, v) in new[] { ("Discount3Days", f.Discount3Days), ("Discount7Days", f.Discount7Days), ("Discount28Days", f.Discount28Days) })
            if (v is < 0 || v > maxDisc) E(k, $"Discounts must be between 0% and {maxDisc}%.");
        var dmin = Math.Max(_s.GetDec(SettingKeys.DepositMin, 0), cat?.Dec("MinDeposit") ?? 0);
        var dmax = _s.GetDec(SettingKeys.DepositMax, 10000);
        if (f.Deposit < dmin || f.Deposit > dmax) E("Deposit", $"Deposit must be between {_fmt.Money(dmin)} and {_fmt.Money(dmax)}.");
        if (f.MinDays < 1 || f.MaxDays < f.MinDays || f.MaxDays > _s.GetInt(SettingKeys.BookingMaxDays, 90)) E("MaxDays", $"Rental length must be 1–{_s.GetInt(SettingKeys.BookingMaxDays, 90)} days, minimum not above maximum.");
        if (f.MinNoticeHours is < 0 or > 720 || f.BufferHours is < 0 or > 168 || f.GraceMinutes is < 0 or > 600) E("MinNoticeHours", "Check notice, buffer and grace values.");
        if (!Time(f.PickupFrom) || !Time(f.PickupTo) || !Time(f.ReturnFrom) || !Time(f.ReturnTo) || string.CompareOrdinal(f.PickupFrom, f.PickupTo) >= 0 || string.CompareOrdinal(f.ReturnFrom, f.ReturnTo) >= 0) E("PickupFrom", "Enter valid pickup and return windows (from before to).");
        if (f.LateFeeHourly is < 0 || f.LateFeeDailyMax is < 0) E("LateFeeHourly", "Late fees can't be negative.");
        if (f.PurchasePrice is < 0) E("PurchasePrice", "Purchase price can't be negative.");
        if (f.Status == "Published" && imageCountAfter == 0) E("photos", "Add at least one photo before publishing.");
    }

    [HttpPost("save")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> Save(InventoryForm f, List<IFormFile>? photos)
    {
        photos ??= new();
        Row? existing = null;
        var existingImages = 0;
        if (f.ListingId > 0)
        {
            existing = await _db.QuerySingleAsync("SELECT * FROM dbo.Listings WHERE ListingId = @id AND OwnerType = 'R' AND IsDeleted = 0", new { id = f.ListingId });
            if (existing is null) return NotFound();
            existingImages = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.ListingImages WHERE ListingId = @id", new { id = f.ListingId });
        }
        else if (!await Can("Inventory.Create")) return Forbid();
        var maxImages = _s.GetInt(SettingKeys.ListingMaxImages, 10);
        var newPhotos = photos.Where(p => p.Length > 0).ToList();
        if (existingImages + newPhotos.Count > maxImages) ModelState.AddModelError("photos", $"An item can have at most {maxImages} photos.");
        await Validate(f, existingImages + newPhotos.Count);
        if (!ModelState.IsValid) return View("Form", await FormModel(f));
        var loc = await _db.QuerySingleAsync("SELECT Name, Emirate FROM dbo.RentlyLocations WHERE LocationId = @l", new { l = f.RentlyLocationId });
        var actor = CurrentActor;
        try
        {
            var id = await _db.InTransactionAsync(async tx =>
            {
                var a = new
                {
                    f.Name, f.CategoryId, f.SubcategoryId, brand = Null(f.Brand), model = Null(f.Model), f.Description, f.Condition, f.DailyPrice, f.WeeklyPrice, f.MonthlyPrice, f.Discount3Days, f.Discount7Days, f.Discount28Days,
                    f.Deposit, f.ReplacementValue, f.MinDays, f.MaxDays, f.MinNoticeHours, f.BufferHours, f.PickupFrom, f.PickupTo, f.ReturnFrom, f.ReturnTo, f.RentlyLocationId, f.ReturnRentlyLocationId,
                    area = loc!.Str("Name"), emirate = loc.Str("Emirate"), pi = Null(f.PickupInstructions), ri = Null(f.ReturnInstructions), rt = Null(f.RentalTerms), f.CancellationPolicy, dt = Null(f.DamageTerms),
                    f.GraceMinutes, f.LateFeeHourly, f.LateFeeDailyMax, f.InstantBooking, tag = Null(f.AssetTag), f.PurchasePrice, pd = f.PurchaseDate?.Date, id = f.ListingId,
                };
                int lid;
                if (f.ListingId == 0)
                {
                    lid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Listings (OwnerType, RentlyLocationId, ReturnRentlyLocationId, CategoryId, SubcategoryId, Name, Brand, Model, Description, Condition, DailyPrice, WeeklyPrice, MonthlyPrice,
                        Discount3Days, Discount7Days, Discount28Days, Deposit, ReplacementValue, MinDays, MaxDays, MinNoticeHours, BufferHours, PickupFrom, PickupTo, ReturnFrom, ReturnTo, AppointmentRequired, PublicArea, Emirate,
                        PickupInstructions, ReturnInstructions, RentalTerms, CancellationPolicy, DamageTerms, GraceMinutes, LateFeeHourly, LateFeeDailyMax, InstantBooking, Status, AssetTag, PurchasePrice, PurchaseDate)
                        OUTPUT INSERTED.ListingId VALUES ('R', @RentlyLocationId, @ReturnRentlyLocationId, @CategoryId, @SubcategoryId, @Name, @brand, @model, @Description, @Condition, @DailyPrice, @WeeklyPrice, @MonthlyPrice,
                        @Discount3Days, @Discount7Days, @Discount28Days, @Deposit, @ReplacementValue, @MinDays, @MaxDays, @MinNoticeHours, @BufferHours, @PickupFrom, @PickupTo, @ReturnFrom, @ReturnTo, 0, @area, @emirate,
                        @pi, @ri, @rt, @CancellationPolicy, @dt, @GraceMinutes, @LateFeeHourly, @LateFeeDailyMax, @InstantBooking, N'Draft', @tag, @PurchasePrice, @pd)", a, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.InventoryAssignments (ListingId, LocationId, ByStaffId) VALUES (@lid, @loc, @sid)", new { lid, loc = f.RentlyLocationId, sid = StaffId }, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.InventoryConditionHistory (ListingId, Condition, Note, ByStaffId) VALUES (@lid, @c, N'Added to inventory', @sid)", new { lid, c = f.Condition, sid = StaffId }, tx);
                }
                else
                {
                    lid = f.ListingId;
                    await _db.ExecuteAsync(@"UPDATE dbo.Listings SET RentlyLocationId = @RentlyLocationId, ReturnRentlyLocationId = @ReturnRentlyLocationId, CategoryId = @CategoryId, SubcategoryId = @SubcategoryId, Name = @Name,
                        Brand = @brand, Model = @model, Description = @Description, Condition = @Condition, DailyPrice = @DailyPrice, WeeklyPrice = @WeeklyPrice, MonthlyPrice = @MonthlyPrice, Discount3Days = @Discount3Days,
                        Discount7Days = @Discount7Days, Discount28Days = @Discount28Days, Deposit = @Deposit, ReplacementValue = @ReplacementValue, MinDays = @MinDays, MaxDays = @MaxDays, MinNoticeHours = @MinNoticeHours,
                        BufferHours = @BufferHours, PickupFrom = @PickupFrom, PickupTo = @PickupTo, ReturnFrom = @ReturnFrom, ReturnTo = @ReturnTo, PublicArea = @area, Emirate = @emirate, PickupInstructions = @pi,
                        ReturnInstructions = @ri, RentalTerms = @rt, CancellationPolicy = @CancellationPolicy, DamageTerms = @dt, GraceMinutes = @GraceMinutes, LateFeeHourly = @LateFeeHourly, LateFeeDailyMax = @LateFeeDailyMax,
                        InstantBooking = @InstantBooking, AssetTag = @tag, PurchasePrice = @PurchasePrice, PurchaseDate = @pd, UpdatedUtc = SYSUTCDATETIME() WHERE ListingId = @id", a, tx);
                    if (existing!.Int("RentlyLocationId") != f.RentlyLocationId)
                    {
                        await _db.ExecuteAsync("UPDATE dbo.InventoryAssignments SET EndedUtc = SYSUTCDATETIME() WHERE ListingId = @lid AND EndedUtc IS NULL; INSERT INTO dbo.InventoryAssignments (ListingId, LocationId, ByStaffId) VALUES (@lid, @loc, @sid)",
                            new { lid, loc = f.RentlyLocationId, sid = StaffId }, tx);
                    }
                    if (existing.Str("Condition") != f.Condition)
                        await _db.ExecuteAsync("INSERT INTO dbo.InventoryConditionHistory (ListingId, Condition, Note, ByStaffId) VALUES (@lid, @c, N'Condition updated', @sid)", new { lid, c = f.Condition, sid = StaffId }, tx);
                }
                await _db.ExecuteAsync("DELETE FROM dbo.ListingSpecifications WHERE ListingId = @lid", new { lid }, tx);
                for (var i = 0; i < Math.Min(f.SpecName.Length, 20); i++)
                {
                    var n = Clean(f.SpecName[i], 60); var v = Clean(i < f.SpecValue.Length ? f.SpecValue[i] : "", 200);
                    if (n.Length > 0 && v.Length > 0) await _db.ExecuteAsync("INSERT INTO dbo.ListingSpecifications (ListingId, Name, Value, SortOrder) VALUES (@lid, @n, @v, @i)", new { lid, n, v, i }, tx);
                }
                var order = existingImages;
                foreach (var p in newPhotos)
                {
                    var sf = await _files.SaveAsync(p, "listing", false, null, StaffId, false, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.ListingImages (ListingId, FileId, SortOrder) VALUES (@lid, @fid, @o)", new { lid, fid = sf.FileId, o = ++order }, tx);
                }
                var oldStatus = existing?.Str("Status") ?? "Draft";
                if (oldStatus != f.Status) await ChangeListingStatusAsync(_db, _audit, lid, f.Status, "Set by staff", actor, tx);
                await _audit.LogAsync(f.ListingId == 0 ? "Added Rently-owned item" : "Updated Rently-owned item", "Inventory", "RN-" + lid,
                    existing is null ? null : $"{existing.Str("Name")}, {_fmt.Money(existing.Dec("DailyPrice"))}/day, deposit {_fmt.Money(existing.Dec("Deposit"))}",
                    $"{f.Name}, {_fmt.Money(f.DailyPrice)}/day, deposit {_fmt.Money(f.Deposit)}", tx: tx);
                return lid;
            });
            Flash("Item saved.");
            return Redirect($"/admin/inventory/{id}");
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError("photos", ex.Message);
            return View("Form", await FormModel(f));
        }
    }

    private static string? Null(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    [HttpPost("{id:int}/photos/{imageId:int}/delete")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> DeletePhoto(int id, int imageId)
    {
        var n = await _db.ExecuteAsync("DELETE i FROM dbo.ListingImages i JOIN dbo.Listings l ON l.ListingId = i.ListingId WHERE i.ImageId = @imageId AND i.ListingId = @id AND l.OwnerType = 'R'", new { id, imageId });
        if (n > 0) await _audit.LogAsync("Removed item photo", "Inventory", "RN-" + id);
        Flash("Photo removed.");
        return Redirect($"/admin/inventory/{id}/edit");
    }

    [HttpPost("{id:int}/photos/{imageId:int}/primary")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> PrimaryPhoto(int id, int imageId)
    {
        await _db.ExecuteAsync("UPDATE dbo.ListingImages SET SortOrder = CASE WHEN ImageId = @imageId THEN 0 ELSE SortOrder + 1 END WHERE ListingId = @id", new { id, imageId });
        Flash("Main photo updated.");
        return Redirect($"/admin/inventory/{id}/edit");
    }

    [HttpGet("{id:int}")]
    [RequirePermission("Inventory.View")]
    public async Task<IActionResult> Details(int id)
    {
        var l = await _db.QuerySingleAsync(@"SELECT l.*, c.Name AS CategoryName, rl.Name AS LocationName, rr.Name AS ReturnLocationName FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId
                                             LEFT JOIN dbo.RentlyLocations rl ON rl.LocationId = l.RentlyLocationId LEFT JOIN dbo.RentlyLocations rr ON rr.LocationId = l.ReturnRentlyLocationId
                                             WHERE l.ListingId = @id AND l.OwnerType = 'R' AND l.IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        return View(new InventoryDetailModel
        {
            Item = l,
            Images = await _db.QueryAsync("SELECT FileId, StaticPath FROM dbo.ListingImages WHERE ListingId = @id ORDER BY SortOrder", new { id }),
            Maintenance = await _db.QueryAsync("SELECT m.*, s.FullName AS StaffName FROM dbo.InventoryMaintenance m LEFT JOIN dbo.StaffAccounts s ON s.StaffId = m.ByStaffId WHERE m.ListingId = @id ORDER BY m.MaintenanceId DESC", new { id }),
            Conditions = await _db.QueryAsync("SELECT TOP 30 h.*, s.FullName AS StaffName, b.BookingRef FROM dbo.InventoryConditionHistory h LEFT JOIN dbo.StaffAccounts s ON s.StaffId = h.ByStaffId LEFT JOIN dbo.Bookings b ON b.BookingId = h.BookingId WHERE h.ListingId = @id ORDER BY h.Id DESC", new { id }),
            Assignments = await _db.QueryAsync("SELECT a.*, r.Name AS LocationName, s.FullName AS StaffName FROM dbo.InventoryAssignments a JOIN dbo.RentlyLocations r ON r.LocationId = a.LocationId LEFT JOIN dbo.StaffAccounts s ON s.StaffId = a.ByStaffId WHERE a.ListingId = @id ORDER BY a.AssignmentId DESC", new { id }),
            Bookings = await _db.QueryAsync("SELECT TOP 20 b.BookingId, b.BookingRef, b.Status, b.StartUtc, b.EndUtc, u.FullName FROM dbo.Bookings b JOIN dbo.Users u ON u.UserId = b.RenterUserId WHERE b.ListingId = @id ORDER BY b.StartUtc DESC", new { id }),
            CalendarJson = await ListingAdminQueries.CalendarJsonAsync(_db, _fmt, id),
        });
    }

    [HttpPost("{id:int}/maintenance")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> AddMaintenance(int id, string? issue, DateTime? startDate, DateTime? expectedEnd, decimal cost, string? vendor)
    {
        issue = Clean(issue, 600); vendor = Clean(vendor, 120);
        var back = $"/admin/inventory/{id}";
        if (issue.Length < 5) { FlashError("Describe the issue."); return Redirect(back); }
        if (startDate is not { } start || start.Year < 2000) { FlashError("Choose the maintenance start date."); return Redirect(back); }
        return await AddMaintenanceCore(id, issue, start, expectedEnd, cost, vendor, back);
    }

    private async Task<IActionResult> AddMaintenanceCore(int id, string issue, DateTime startDate, DateTime? expectedEnd, decimal cost, string vendor, string back)
    {
        if (cost < 0) { FlashError("Cost can't be negative."); return Redirect(back); }
        var end = (expectedEnd ?? startDate).Date;
        if (end < startDate.Date) { FlashError("The expected end can't be before the start."); return Redirect(back); }
        var l = await _db.QuerySingleAsync("SELECT Status, PublicRef FROM dbo.Listings WHERE ListingId = @id AND OwnerType = 'R' AND IsDeleted = 0", new { id });
        if (l is null) return NotFound();
        var sUtc = _fmt.ToUtc(startDate.Date);
        var eUtc = _fmt.ToUtc(end.AddDays(1));
        if (!await _bookings.IsAvailableAsync(id, sUtc, eUtc)) { FlashError("The item is booked or blocked during those dates. Choose dates without bookings, or cancel the booking first."); return Redirect(back); }
        var actor = CurrentActor;
        await _db.InTransactionAsync(async tx =>
        {
            var mid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.InventoryMaintenance (ListingId, Issue, StartDate, ExpectedEnd, Cost, Vendor, ByStaffId) OUTPUT INSERTED.MaintenanceId
                                                  VALUES (@id, @issue, @s, @e, @cost, @vendor, @sid)", new { id, issue, s = startDate.Date, e = end, cost, vendor = vendor.Length > 0 ? vendor : null, sid = StaffId }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.AvailabilityBlocks (ListingId, StartUtc, EndUtc, BlockType, Reason) VALUES (@id, @sUtc, @eUtc, N'Maintenance', @r)", new { id, sUtc, eUtc, r = "MT-" + mid }, tx);
            if (startDate.Date <= _fmt.Local(DateTime.UtcNow).Date && l.Str("Status") == "Published") await ChangeListingStatusAsync(_db, _audit, id, "Maintenance", issue, actor, tx);
            await _audit.LogAsync("Logged maintenance", "Inventory", l.Str("PublicRef"), null, $"MT-{mid}: {issue} ({startDate:yyyy-MM-dd} – {end:yyyy-MM-dd})", tx: tx);
        });
        Flash("Maintenance logged and the dates blocked.");
        return Redirect(back);
    }

    [HttpPost("{id:int}/maintenance/{mid:int}/complete")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> CompleteMaintenance(int id, int mid, decimal? cost, string? condition)
    {
        var back = $"/admin/inventory/{id}";
        var m = await _db.QuerySingleAsync("SELECT Status, Cost FROM dbo.InventoryMaintenance WHERE MaintenanceId = @mid AND ListingId = @id", new { mid, id });
        if (m is null) return NotFound();
        if (m.Str("Status") == "Completed") { FlashError("Already completed."); return Redirect(back); }
        if (cost is < 0) { FlashError("Cost can't be negative."); return Redirect(back); }
        if (condition is not null && !Conditions.Contains(condition)) condition = null;
        var actor = CurrentActor;
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.InventoryMaintenance SET Status = N'Completed', CompletedUtc = SYSUTCDATETIME(), Cost = COALESCE(@cost, Cost) WHERE MaintenanceId = @mid", new { mid, cost }, tx);
            await _db.ExecuteAsync("DELETE FROM dbo.AvailabilityBlocks WHERE ListingId = @id AND BlockType = N'Maintenance' AND Reason = @r", new { id, r = "MT-" + mid }, tx);
            if (condition is not null)
            {
                await _db.ExecuteAsync("UPDATE dbo.Listings SET Condition = @condition WHERE ListingId = @id", new { id, condition }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.InventoryConditionHistory (ListingId, Condition, Note, ByStaffId) VALUES (@id, @condition, @n, @sid)", new { id, condition, n = "After maintenance MT-" + mid, sid = StaffId }, tx);
            }
            var openOthers = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.InventoryMaintenance WHERE ListingId = @id AND Status <> N'Completed'", new { id }, tx);
            if (openOthers == 0 && await _db.ScalarAsync<string>("SELECT Status FROM dbo.Listings WHERE ListingId = @id", new { id }, tx) == "Maintenance")
                await ChangeListingStatusAsync(_db, _audit, id, "Published", "Maintenance completed", actor, tx);
            await _audit.LogAsync("Completed maintenance", "Inventory", "RN-" + id, "MT-" + mid, "Completed, cost " + _fmt.Money(cost ?? m.Dec("Cost")), tx: tx);
        });
        Flash("Maintenance completed and the dates released.");
        return Redirect(back);
    }

    [HttpPost("{id:int}/status")]
    [RequirePermission("Inventory.Edit")]
    public async Task<IActionResult> SetStatus(int id, string status, string? reason)
    {
        reason = Clean(reason, 600);
        if (!Statuses.Contains(status)) { FlashError("Choose a valid status."); return Redirect($"/admin/inventory/{id}"); }
        if (reason.Length < 3) { FlashError("Enter a reason."); return Redirect($"/admin/inventory/{id}"); }
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE ListingId = @id AND OwnerType = 'R' AND IsDeleted = 0", new { id }) == 0) return NotFound();
        if (status == "Published" && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.ListingImages WHERE ListingId = @id", new { id }) == 0) { FlashError("Add a photo before publishing."); return Redirect($"/admin/inventory/{id}"); }
        await ChangeListingStatusAsync(_db, _audit, id, status, reason, CurrentActor);
        if (status == "Damaged")
            await _db.ExecuteAsync("INSERT INTO dbo.InventoryConditionHistory (ListingId, Condition, Note, ByStaffId) VALUES (@id, N'Damaged', @reason, @sid)", new { id, reason, sid = StaffId });
        Flash($"Status set to {status}. Existing bookings are not cancelled automatically – review them below.");
        return Redirect($"/admin/inventory/{id}");
    }
}
