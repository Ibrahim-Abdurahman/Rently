using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Member;

[Route("member/listings")]
public sealed class ListingsController : MemberBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IFileStorage _files;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly IBookingService _bookings;
    private readonly Fmt _fmt;

    public ListingsController(IDb db, ISettingsService s, IFileStorage files, IAuditService audit, INotificationService notify, IBookingService bookings, Fmt fmt)
    { _fmt = fmt; _db = db; _s = s; _files = files; _audit = audit; _notify = notify; _bookings = bookings; }

    private ListDef Def() => new()
    {
        Name = "My listings",
        Select = @"SELECT l.ListingId, l.PublicRef, l.Name, c.Name AS Category, l.DailyPrice, l.Deposit, l.Status, l.BookingCount, l.Rating, l.ViewCount, l.CreatedUtc, l.UpdatedUtc,
                   img.Img, img.ImgPath FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId
                   OUTER APPLY (SELECT TOP 1 FileId AS Img, StaticPath AS ImgPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY SortOrder) img",
        Where = "l.OwnerUserId = @uid AND l.IsDeleted = 0",
        BaseArgs = new() { ["uid"] = UserId },
        Columns = new[]
        {
            new Col("Name", "Item", ColKind.Item, SubKey: "PublicRef", ImageKey: "Img"),
            new Col("Category", "Category"),
            new Col("DailyPrice", "Daily price", ColKind.Money),
            new Col("Deposit", "Deposit", ColKind.Money),
            new Col("BookingCount", "Bookings", ColKind.Number),
            new Col("Rating", "Rating", ColKind.Number),
            new Col("Status", "Status", ColKind.Status),
            new Col("UpdatedUtc", "Updated", ColKind.Date),
        },
        SearchSql = new[] { "l.Name", "l.Brand", "l.Model", "l.PublicRef" },
        StatusSql = "Status",
        Tabs = new[]
        {
            new StatusTab("all", "All", Array.Empty<string>()),
            new StatusTab("published", "Published", new[] { "Published" }),
            new StatusTab("pending", "Pending approval", new[] { "Pending Approval" }),
            new StatusTab("draft", "Drafts", new[] { "Draft" }),
            new StatusTab("paused", "Paused", new[] { "Temporarily Unavailable" }),
            new StatusTab("rejected", "Rejected", new[] { "Rejected" }),
            new StatusTab("archived", "Archived", new[] { "Archived" }),
            new StatusTab("suspended", "Suspended / hidden", new[] { "Suspended", "Hidden" }),
        },
        DefaultSort = "x.CreatedUtc DESC",
    };

    [HttpGet("")]
    public Task<IActionResult> Index() => ListPage(Def(), "Index", null, "My listings");

    private async Task<Row?> Own(int id) =>
        await _db.QuerySingleAsync("SELECT * FROM dbo.Listings WHERE ListingId = @id AND OwnerUserId = @uid AND IsDeleted = 0", new { id, uid = UserId });

    private async Task<ListingFormPage> BuildPage(ListingForm form, string status, int? listingId)
    {
        return new ListingFormPage
        {
            Form = form,
            Status = status,
            Categories = await _db.QueryAsync("SELECT CategoryId, Name, NameAr FROM dbo.Categories WHERE IsDeleted = 0 AND Status = N'Active' ORDER BY SortOrder, Name"),
            Subcategories = await _db.QueryAsync("SELECT SubcategoryId, CategoryId, Name, NameAr FROM dbo.Subcategories WHERE IsDeleted = 0 AND Status = N'Active' ORDER BY CategoryId, SortOrder, Name"),
            Locations = await _db.QueryAsync("SELECT MemberLocationId, Name, PublicArea, Emirate, IsDefault FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0 ORDER BY IsDefault DESC, Name", new { uid = UserId }),
            Images = listingId is { } id ? await _db.QueryAsync("SELECT ImageId, FileId AS Img, StaticPath AS ImgPath, SortOrder FROM dbo.ListingImages WHERE ListingId = @id ORDER BY SortOrder", new { id }) : new List<Row>(),
            Suspended = await MemberSupport.ProfileStatusAsync(_db, UserId) != "Approved",
        };
    }

    [HttpGet("new")]
    public async Task<IActionResult> New()
    {
        var form = new ListingForm
        {
            GraceMinutes = _s.GetInt(SettingKeys.LateGraceMinutes, 60),
            LateFeeHourly = _s.GetDec(SettingKeys.LateHourlyFee, 20),
            LateFeeDailyMax = _s.GetDec(SettingKeys.LateDailyMax, 150),
            InstantBooking = _s.GetBool(SettingKeys.BookingAllowInstant, true),
            MaxDays = Math.Min(30, _s.GetInt(SettingKeys.BookingMaxDays, 90)),
        };
        var page = await BuildPage(form, "Draft", null);
        form.MemberLocationId = page.Locations.FirstOrDefault()?.Int("MemberLocationId");
        if (page.Locations.Count == 0) FlashError("Add a pickup location first. Renters only see the area until a booking is confirmed.");
        ViewData["Title"] = "Add new listing";
        return View("Form", page);
    }

    [HttpGet("{id:int}/edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var l = await Own(id);
        if (l is null) return NotFound();
        var specs = await _db.QueryAsync("SELECT Name, Value FROM dbo.ListingSpecifications WHERE ListingId = @id ORDER BY SortOrder", new { id });
        var charges = await _db.QueryAsync("SELECT Name, Amount, Basis FROM dbo.ListingAdditionalCharges WHERE ListingId = @id ORDER BY ChargeId", new { id });
        var f = new ListingForm
        {
            ListingId = id, Name = l.Str("Name"), Brand = l.StrOrNull("Brand"), Model = l.StrOrNull("Model"), CategoryId = l.Int("CategoryId"), SubcategoryId = l.IntOrNull("SubcategoryId"),
            Condition = l.Str("Condition"), Description = l.Str("Description"), DailyPrice = l.Dec("DailyPrice"),
            WeeklyPrice = l.Has("WeeklyPrice") ? l.Dec("WeeklyPrice") : null, MonthlyPrice = l.Has("MonthlyPrice") ? l.Dec("MonthlyPrice") : null,
            Discount3Days = l.Has("Discount3Days") ? l.Dec("Discount3Days") : null, Discount7Days = l.Has("Discount7Days") ? l.Dec("Discount7Days") : null, Discount28Days = l.Has("Discount28Days") ? l.Dec("Discount28Days") : null,
            Deposit = l.Dec("Deposit"), ReplacementValue = l.Has("ReplacementValue") ? l.Dec("ReplacementValue") : null,
            MinDays = l.Int("MinDays"), MaxDays = l.Int("MaxDays"), MinNoticeHours = l.Int("MinNoticeHours"), BufferHours = l.Int("BufferHours"),
            PickupFrom = MemberSupport.HourMin(l.Str("PickupFrom")), PickupTo = MemberSupport.HourMin(l.Str("PickupTo")), ReturnFrom = MemberSupport.HourMin(l.Str("ReturnFrom")), ReturnTo = MemberSupport.HourMin(l.Str("ReturnTo")),
            InstantBooking = l.Bool("InstantBooking"), CancellationPolicy = l.Str("CancellationPolicy"), GraceMinutes = l.Int("GraceMinutes"),
            LateFeeHourly = l.Has("LateFeeHourly") ? l.Dec("LateFeeHourly") : null, LateFeeDailyMax = l.Has("LateFeeDailyMax") ? l.Dec("LateFeeDailyMax") : null,
            MemberLocationId = l.IntOrNull("MemberLocationId"), PickupInstructions = l.StrOrNull("PickupInstructions"), ReturnInstructions = l.StrOrNull("ReturnInstructions"),
            RentalTerms = l.StrOrNull("RentalTerms"), DamageTerms = l.StrOrNull("DamageTerms"), ExtraInstructions = l.StrOrNull("ExtraInstructions"),
            Specs = specs.Select(s => new SpecRow { Name = s.Str("Name"), Value = s.Str("Value") }).ToList(),
            Charges = charges.Select(c => new ChargeRow { Name = c.Str("Name"), Amount = c.Dec("Amount"), Basis = c.Str("Basis") }).ToList(),
        };
        ViewData["Title"] = "Edit " + l.Str("Name");
        return View("Form", await BuildPage(f, l.Str("Status"), id));
    }

    private void Validate(ListingForm f, List<Row> locations)
    {
        f.Name = MemberSupport.Cut(f.Name, 200); f.Description = MemberSupport.Cut(f.Description, 4000);
        if (f.Name is null || f.Name.Length < 3) ModelState.AddModelError(nameof(f.Name), "Enter an item name (3–80 characters).");
        else if (f.Name.Length > 80) ModelState.AddModelError(nameof(f.Name), "Keep the name to 80 characters.");
        if (f.Description is null || f.Description.Length < 40) ModelState.AddModelError(nameof(f.Description), "Describe the item in at least 40 characters.");
        if (!MemberSupport.Conditions.Contains(f.Condition)) ModelState.AddModelError(nameof(f.Condition), "Choose the condition.");
        if (!MemberSupport.Policies.Contains(f.CancellationPolicy)) ModelState.AddModelError(nameof(f.CancellationPolicy), "Choose a cancellation policy.");
        if (f.DailyPrice is not > 0) ModelState.AddModelError(nameof(f.DailyPrice), "Enter a daily price above zero.");
        if (f.WeeklyPrice is <= 0) ModelState.AddModelError(nameof(f.WeeklyPrice), "Weekly price must be above zero, or leave it empty.");
        if (f.MonthlyPrice is <= 0) ModelState.AddModelError(nameof(f.MonthlyPrice), "Monthly price must be above zero, or leave it empty.");
        if (f.DailyPrice > 100000 || f.WeeklyPrice > 500000 || f.MonthlyPrice > 1000000) ModelState.AddModelError(nameof(f.DailyPrice), "That price looks too high.");
        var allow = _s.GetBool(SettingKeys.AllowDiscounts, true);
        var max = _s.GetDec(SettingKeys.MaxDiscount, 40);
        if (!allow) { f.Discount3Days = f.Discount7Days = f.Discount28Days = null; }
        foreach (var (v, n) in new[] { (f.Discount3Days, nameof(f.Discount3Days)), (f.Discount7Days, nameof(f.Discount7Days)), (f.Discount28Days, nameof(f.Discount28Days)) })
            if (v is < 0 || v > max) ModelState.AddModelError(n, $"Discounts must be between 0 and {max:0.##}%.");
        var dmin = _s.GetDec(SettingKeys.DepositMin, 0); var dmax = _s.GetDec(SettingKeys.DepositMax, 10000);
        if (f.Deposit is null || f.Deposit < dmin || f.Deposit > dmax) ModelState.AddModelError(nameof(f.Deposit), $"The deposit must be between {dmin:0.##} and {dmax:0.##}.");
        if (f.ReplacementValue is < 0) ModelState.AddModelError(nameof(f.ReplacementValue), "Replacement value can't be negative.");
        var maxDays = _s.GetInt(SettingKeys.BookingMaxDays, 90);
        if (f.MinDays < 1) ModelState.AddModelError(nameof(f.MinDays), "Minimum rental is at least 1 day.");
        if (f.MaxDays < f.MinDays || f.MaxDays > maxDays) ModelState.AddModelError(nameof(f.MaxDays), $"Maximum rental must be between the minimum and {maxDays} days.");
        if (f.MinNoticeHours is < 0 or > 720) ModelState.AddModelError(nameof(f.MinNoticeHours), "Notice must be between 0 and 720 hours.");
        if (f.BufferHours is < 0 or > 168) ModelState.AddModelError(nameof(f.BufferHours), "Buffer must be between 0 and 168 hours.");
        if (f.GraceMinutes is < 0 or > 600) ModelState.AddModelError(nameof(f.GraceMinutes), "Grace period must be between 0 and 600 minutes.");
        if (f.LateFeeHourly is < 0 || f.LateFeeDailyMax is < 0) ModelState.AddModelError(nameof(f.LateFeeHourly), "Late fees can't be negative.");
        var pf = MemberSupport.ParseTime(f.PickupFrom); var pt = MemberSupport.ParseTime(f.PickupTo); var rf = MemberSupport.ParseTime(f.ReturnFrom); var rt = MemberSupport.ParseTime(f.ReturnTo);
        if (pf is null || pt is null || pf >= pt) ModelState.AddModelError(nameof(f.PickupFrom), "Choose a valid pickup window.");
        if (rf is null || rt is null || rf >= rt) ModelState.AddModelError(nameof(f.ReturnFrom), "Choose a valid return window.");
        if (!_s.GetBool(SettingKeys.BookingAllowInstant, true)) f.InstantBooking = false;
        if (f.MemberLocationId is null || !locations.Any(l => l.Int("MemberLocationId") == f.MemberLocationId)) ModelState.AddModelError(nameof(f.MemberLocationId), "Choose one of your pickup locations.");
        f.Specs = f.Specs.Where(s => !string.IsNullOrWhiteSpace(s.Name) || !string.IsNullOrWhiteSpace(s.Value)).Take(12).ToList();
        if (f.Specs.Any(s => string.IsNullOrWhiteSpace(s.Name) || string.IsNullOrWhiteSpace(s.Value))) ModelState.AddModelError(nameof(f.Specs), "Each specification needs a name and a value.");
        f.Charges = f.Charges.Where(c => !string.IsNullOrWhiteSpace(c.Name) || c.Amount is not null).Take(5).ToList();
        if (f.Charges.Any(c => string.IsNullOrWhiteSpace(c.Name) || c.Amount is null or < 0 or > 10000 || c.Basis is not ("Per booking" or "Per day")))
            ModelState.AddModelError(nameof(f.Charges), "Each extra charge needs a name, an amount (0–10,000) and a basis.");
    }

    [HttpPost("new")]
    public Task<IActionResult> Create(ListingForm form, List<IFormFile> photos) => Save(null, form, photos);

    [HttpPost("{id:int}/edit")]
    public Task<IActionResult> Update(int id, ListingForm form, List<IFormFile> photos) => Save(id, form, photos);

    private async Task<IActionResult> Save(int? id, ListingForm form, List<IFormFile> photos)
    {
        Row? existing = null;
        if (id is { } eid)
        {
            existing = await Own(eid);
            if (existing is null) return NotFound();
            if (existing.Str("Status") is "Suspended" or "Hidden") { FlashError("This listing was suspended by Rently and can't be edited. Contact support."); return Redirect($"/member/listings/{eid}"); }
        }
        form.ListingId = id ?? 0;
        var submit = form.Submit == "submit";
        var suspended = await MemberSupport.ProfileStatusAsync(_db, UserId) != "Approved";
        var locations = await _db.QueryAsync("SELECT MemberLocationId, PublicArea, Emirate FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0", new { uid = UserId });
        Validate(form, locations);
        if (form.CategoryId <= 0 || await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Categories WHERE CategoryId = @c AND IsDeleted = 0 AND Status = N'Active'", new { c = form.CategoryId }) == 0)
            ModelState.AddModelError(nameof(form.CategoryId), "Choose a category.");
        if (form.SubcategoryId is { } sc && await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Subcategories WHERE SubcategoryId = @sc AND CategoryId = @c AND IsDeleted = 0", new { sc, c = form.CategoryId }) == 0)
            ModelState.AddModelError(nameof(form.SubcategoryId), "That subcategory doesn't belong to the chosen category.");
        if (submit && suspended) ModelState.AddModelError("", "Your member account is suspended, so listings can't be submitted. You can still save drafts.");

        var images = id is { } i2 ? await _db.QueryAsync("SELECT ImageId, FileId, SortOrder FROM dbo.ListingImages WHERE ListingId = @i2 ORDER BY SortOrder", new { i2 }) : new List<Row>();
        var keepCount = images.Count(r => !form.DeleteImages.Contains(r.Int("ImageId")));
        var newPhotos = photos.Where(p => p.Length > 0).ToList();
        var maxImg = _s.GetInt(SettingKeys.ListingMaxImages, 10);
        var minImg = _s.GetInt(SettingKeys.ListingMinImages, 3);
        if (keepCount + newPhotos.Count > maxImg) ModelState.AddModelError("photos", $"A listing can have at most {maxImg} photos.");
        if (submit && keepCount + newPhotos.Count < minImg) ModelState.AddModelError("photos", $"Add at least {minImg} photos before submitting.");

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = id is null ? "Add new listing" : "Edit listing";
            return View("Form", await BuildPage(form, existing?.Str("Status") ?? "Draft", id));
        }

        var loc = locations.First(l => l.Int("MemberLocationId") == form.MemberLocationId);
        var oldStatus = existing?.Str("Status");
        string newStatus;
        var photosChanged = newPhotos.Count > 0 || form.DeleteImages.Count > 0 || images.Any(r => form.ImageOrder.TryGetValue(r.Int("ImageId"), out var o) && o != r.Int("SortOrder"));
        var materialChange = existing is not null && (photosChanged || existing.Int("CategoryId") != form.CategoryId || existing.Str("Description") != form.Description);
        if (submit)
        {
            if (oldStatus == "Published")
                newStatus = _s.GetBool(SettingKeys.ListingReapproveOnEdit, true) && materialChange && _s.GetBool(SettingKeys.ListingRequireApproval, true) ? "Pending Approval" : "Published";
            else newStatus = _s.GetBool(SettingKeys.ListingRequireApproval, true) ? "Pending Approval" : "Published";
        }
        else
        {
            newStatus = oldStatus switch
            {
                null => "Draft",
                "Published" => _s.GetBool(SettingKeys.ListingReapproveOnEdit, true) && materialChange && _s.GetBool(SettingKeys.ListingRequireApproval, true) ? "Pending Approval" : "Published",
                "Rejected" => "Draft",
                _ => oldStatus
            };
        }

        int listingId;
        try
        {
            listingId = await _db.InTransactionAsync(async tx =>
            {
                var args = new Dictionary<string, object?>
                {
                    ["uid"] = UserId, ["Name"] = form.Name, ["Brand"] = MemberSupport.Cut(form.Brand, 60), ["Model"] = MemberSupport.Cut(form.Model, 60), ["CategoryId"] = form.CategoryId, ["SubcategoryId"] = form.SubcategoryId,
                    ["Description"] = form.Description, ["Condition"] = form.Condition, ["DailyPrice"] = form.DailyPrice, ["WeeklyPrice"] = form.WeeklyPrice, ["MonthlyPrice"] = form.MonthlyPrice,
                    ["Discount3Days"] = form.Discount3Days, ["Discount7Days"] = form.Discount7Days, ["Discount28Days"] = form.Discount28Days, ["Deposit"] = form.Deposit, ["ReplacementValue"] = form.ReplacementValue,
                    ["MinDays"] = form.MinDays, ["MaxDays"] = form.MaxDays, ["MinNoticeHours"] = form.MinNoticeHours, ["BufferHours"] = form.BufferHours,
                    ["PickupFrom"] = MemberSupport.ParseTime(form.PickupFrom), ["PickupTo"] = MemberSupport.ParseTime(form.PickupTo), ["ReturnFrom"] = MemberSupport.ParseTime(form.ReturnFrom), ["ReturnTo"] = MemberSupport.ParseTime(form.ReturnTo),
                    ["PublicArea"] = loc.Str("PublicArea"), ["Emirate"] = loc.Str("Emirate"), ["MemberLocationId"] = form.MemberLocationId,
                    ["PickupInstructions"] = MemberSupport.RichCut(form.PickupInstructions, 1000), ["ReturnInstructions"] = MemberSupport.RichCut(form.ReturnInstructions, 1000), ["RentalTerms"] = MemberSupport.RichCut(form.RentalTerms, 2000),
                    ["CancellationPolicy"] = form.CancellationPolicy, ["DamageTerms"] = MemberSupport.RichCut(form.DamageTerms, 1000), ["ExtraInstructions"] = MemberSupport.Cut(form.ExtraInstructions, 1000),
                    ["GraceMinutes"] = form.GraceMinutes, ["LateFeeHourly"] = form.LateFeeHourly, ["LateFeeDailyMax"] = form.LateFeeDailyMax, ["InstantBooking"] = form.InstantBooking, ["Status"] = newStatus,
                };
                int lid;
                if (id is null)
                {
                    lid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Listings (OwnerType, OwnerUserId, MemberLocationId, CategoryId, SubcategoryId, Name, Brand, Model, Description, Condition, DailyPrice, WeeklyPrice, MonthlyPrice,
                        Discount3Days, Discount7Days, Discount28Days, Deposit, ReplacementValue, MinDays, MaxDays, MinNoticeHours, BufferHours, PickupFrom, PickupTo, ReturnFrom, ReturnTo, PublicArea, Emirate,
                        PickupInstructions, ReturnInstructions, RentalTerms, CancellationPolicy, DamageTerms, ExtraInstructions, GraceMinutes, LateFeeHourly, LateFeeDailyMax, InstantBooking, Status, PublishedUtc)
                        OUTPUT INSERTED.ListingId VALUES ('M', @uid, @MemberLocationId, @CategoryId, @SubcategoryId, @Name, @Brand, @Model, @Description, @Condition, @DailyPrice, @WeeklyPrice, @MonthlyPrice,
                        @Discount3Days, @Discount7Days, @Discount28Days, @Deposit, @ReplacementValue, @MinDays, @MaxDays, @MinNoticeHours, @BufferHours, @PickupFrom, @PickupTo, @ReturnFrom, @ReturnTo, @PublicArea, @Emirate,
                        @PickupInstructions, @ReturnInstructions, @RentalTerms, @CancellationPolicy, @DamageTerms, @ExtraInstructions, @GraceMinutes, @LateFeeHourly, @LateFeeDailyMax, @InstantBooking, @Status,
                        CASE WHEN @Status = N'Published' THEN SYSUTCDATETIME() END)", args, tx);
                }
                else
                {
                    lid = id.Value; args["id"] = lid;
                    await _db.ExecuteAsync(@"UPDATE dbo.Listings SET MemberLocationId = @MemberLocationId, CategoryId = @CategoryId, SubcategoryId = @SubcategoryId, Name = @Name, Brand = @Brand, Model = @Model,
                        Description = @Description, Condition = @Condition, DailyPrice = @DailyPrice, WeeklyPrice = @WeeklyPrice, MonthlyPrice = @MonthlyPrice, Discount3Days = @Discount3Days, Discount7Days = @Discount7Days,
                        Discount28Days = @Discount28Days, Deposit = @Deposit, ReplacementValue = @ReplacementValue, MinDays = @MinDays, MaxDays = @MaxDays, MinNoticeHours = @MinNoticeHours, BufferHours = @BufferHours,
                        PickupFrom = @PickupFrom, PickupTo = @PickupTo, ReturnFrom = @ReturnFrom, ReturnTo = @ReturnTo, PublicArea = @PublicArea, Emirate = @Emirate, PickupInstructions = @PickupInstructions,
                        ReturnInstructions = @ReturnInstructions, RentalTerms = @RentalTerms, CancellationPolicy = @CancellationPolicy, DamageTerms = @DamageTerms, ExtraInstructions = @ExtraInstructions,
                        GraceMinutes = @GraceMinutes, LateFeeHourly = @LateFeeHourly, LateFeeDailyMax = @LateFeeDailyMax, InstantBooking = @InstantBooking, Status = @Status, StatusReason = CASE WHEN @Status <> Status THEN NULL ELSE StatusReason END,
                        PublishedUtc = CASE WHEN @Status = N'Published' AND PublishedUtc IS NULL THEN SYSUTCDATETIME() ELSE PublishedUtc END, UpdatedUtc = SYSUTCDATETIME()
                        WHERE ListingId = @id AND OwnerUserId = @uid", args, tx);
                    await _db.ExecuteAsync("DELETE FROM dbo.ListingSpecifications WHERE ListingId = @lid; DELETE FROM dbo.ListingAdditionalCharges WHERE ListingId = @lid", new { lid }, tx);
                }
                for (var i = 0; i < form.Specs.Count; i++)
                    await _db.ExecuteAsync("INSERT INTO dbo.ListingSpecifications (ListingId, Name, Value, SortOrder) VALUES (@lid, @n, @v, @i)",
                        new { lid, n = MemberSupport.Cut(form.Specs[i].Name, 60), v = MemberSupport.Cut(form.Specs[i].Value, 200), i }, tx);
                foreach (var c in form.Charges)
                    await _db.ExecuteAsync("INSERT INTO dbo.ListingAdditionalCharges (ListingId, Name, Amount, Basis) VALUES (@lid, @n, @a, @b)", new { lid, n = MemberSupport.Cut(c.Name, 60), a = c.Amount, b = c.Basis }, tx);

                // Photos: delete, reorder, then append new uploads.
                foreach (var del in form.DeleteImages.Where(d => images.Any(r => r.Int("ImageId") == d)))
                    await _db.ExecuteAsync("DELETE FROM dbo.ListingImages WHERE ImageId = @del AND ListingId = @lid", new { del, lid }, tx);
                var kept = images.Where(r => !form.DeleteImages.Contains(r.Int("ImageId")))
                    .OrderBy(r => form.ImageOrder.TryGetValue(r.Int("ImageId"), out var o) ? o : r.Int("SortOrder")).ThenBy(r => r.Int("SortOrder")).ToList();
                var order = 0;
                foreach (var k in kept) await _db.ExecuteAsync("UPDATE dbo.ListingImages SET SortOrder = @o WHERE ImageId = @iid", new { o = order++, iid = k.Int("ImageId") }, tx);
                foreach (var p in newPhotos)
                {
                    var f = await _files.SaveAsync(p, "listing", false, UserId, null, false, tx);
                    await _db.ExecuteAsync("INSERT INTO dbo.ListingImages (ListingId, FileId, SortOrder) VALUES (@lid, @fid, @o)", new { lid, fid = f.FileId, o = order++ }, tx);
                }
                if (oldStatus != newStatus)
                    await _db.ExecuteAsync(@"INSERT INTO dbo.ListingStatusHistory (ListingId, OldStatus, NewStatus, Reason, ActorType, ActorId, ActorName) VALUES (@lid, @o, @n, @r, N'User', @uid, @name)",
                        new { lid, o = oldStatus, n = newStatus, r = submit ? "Submitted by owner" : oldStatus is null ? "Created" : "Edited by owner", uid = UserId, name = User.DisplayName() }, tx);
                await _audit.LogAsync(id is null ? "Created listing" : "Edited listing", "Listings", "RN-" + lid, oldStatus, newStatus, tx: tx);
                if (newStatus == "Pending Approval" && oldStatus != "Pending Approval")
                    await _notify.NotifyAdminsAsync("listing.submitted", new Dictionary<string, string?> { ["item"] = form.Name, ["member"] = User.DisplayName() }, $"/admin/listings/{lid}", tx);
                return lid;
            });
        }
        catch (BusinessException ex)
        {
            ModelState.AddModelError("photos", ex.Message);
            ViewData["Title"] = id is null ? "Add new listing" : "Edit listing";
            return View("Form", await BuildPage(form, existing?.Str("Status") ?? "Draft", id));
        }
        Flash(newStatus switch
        {
            "Pending Approval" => "Listing submitted. We'll review it and let you know.",
            "Published" => "Listing saved and live.",
            _ => "Draft saved."
        });
        return Redirect($"/member/listings/{listingId}");
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var l = await _db.QuerySingleAsync(@"SELECT l.*, c.Name AS CategoryName, c.NameAr AS CategoryNameAr, s.Name AS SubcategoryName, s.NameAr AS SubcategoryNameAr, ml.Name AS LocationName, ml.Address AS LocationAddress FROM dbo.Listings l
            JOIN dbo.Categories c ON c.CategoryId = l.CategoryId LEFT JOIN dbo.Subcategories s ON s.SubcategoryId = l.SubcategoryId LEFT JOIN dbo.MemberLocations ml ON ml.MemberLocationId = l.MemberLocationId
            WHERE l.ListingId = @id AND l.OwnerUserId = @uid AND l.IsDeleted = 0", new { id, uid = UserId });
        if (l is null) return NotFound();
        ViewData["Images"] = await _db.QueryAsync("SELECT FileId AS Img, StaticPath AS ImgPath FROM dbo.ListingImages WHERE ListingId = @id ORDER BY SortOrder", new { id });
        ViewData["Specs"] = await _db.QueryAsync("SELECT Name, Value FROM dbo.ListingSpecifications WHERE ListingId = @id ORDER BY SortOrder", new { id });
        ViewData["Charges"] = await _db.QueryAsync("SELECT Name, Amount, Basis FROM dbo.ListingAdditionalCharges WHERE ListingId = @id", new { id });
        ViewData["History"] = await _db.QueryAsync("SELECT TOP 20 OldStatus, NewStatus, Reason, ActorType, ActorName, CreatedUtc FROM dbo.ListingStatusHistory WHERE ListingId = @id ORDER BY Id DESC", new { id });
        var blocks = await _db.QueryAsync(@"SELECT a.BlockId, a.StartUtc, a.EndUtc, a.BlockType, a.Reason, b.BookingRef, a.BookingId FROM dbo.AvailabilityBlocks a LEFT JOIN dbo.Bookings b ON b.BookingId = a.BookingId
            WHERE a.ListingId = @id AND a.EndUtc > SYSUTCDATETIME() AND (a.BlockType <> N'Reservation' OR a.ExpiresUtc > SYSUTCDATETIME()) ORDER BY a.StartUtc", new { id });
        ViewData["Blocks"] = blocks;
        ViewData["Calendar"] = JsonSerializer.Serialize(new
        {
            blocks = blocks.Select(b => new
            {
                s = _fmt.Local(b.Date("StartUtc")).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                e = _fmt.Local(b.Date("EndUtc").AddSeconds(-1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                t = b.Str("BlockType")
            })
        });
        ViewData["Title"] = l.Str("Name");
        return View(l);
    }

    private async Task<IActionResult> ChangeStatus(int id, string[] from, string to, string message, string action)
    {
        var l = await Own(id);
        if (l is null) return NotFound();
        if (!from.Contains(l.Str("Status"))) { FlashError($"A {l.Str("Status").ToLowerInvariant()} listing can't be changed this way."); return Redirect($"/member/listings/{id}"); }
        if (to == "Published" && await MemberSupport.ProfileStatusAsync(_db, UserId) != "Approved") { FlashError("Your member account is suspended."); return Redirect($"/member/listings/{id}"); }
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.Listings SET Status = @to, UpdatedUtc = SYSUTCDATETIME() WHERE ListingId = @id AND OwnerUserId = @uid", new { id, to, uid = UserId }, tx);
            await _db.ExecuteAsync("INSERT INTO dbo.ListingStatusHistory (ListingId, OldStatus, NewStatus, Reason, ActorType, ActorId, ActorName) VALUES (@id, @o, @to, @r, N'User', @uid, @name)",
                new { id, o = l.Str("Status"), to, r = action, uid = UserId, name = User.DisplayName() }, tx);
            await _audit.LogAsync(action, "Listings", "RN-" + id, l.Str("Status"), to, tx: tx);
        });
        Flash(message);
        return Redirect($"/member/listings/{id}");
    }

    [HttpPost("{id:int}/pause")]
    public Task<IActionResult> Pause(int id) => ChangeStatus(id, new[] { "Published" }, "Temporarily Unavailable", "Listing paused. It's hidden from search; existing bookings are not affected.", "Paused listing");

    [HttpPost("{id:int}/unpause")]
    public Task<IActionResult> Unpause(int id) => ChangeStatus(id, new[] { "Temporarily Unavailable" }, "Published", "Listing is live again.", "Unpaused listing");

    [HttpPost("{id:int}/archive")]
    public Task<IActionResult> Archive(int id) => ChangeStatus(id, new[] { "Published", "Temporarily Unavailable", "Draft", "Rejected" }, "Archived", "Listing archived.", "Archived listing");

    [HttpPost("{id:int}/restore")]
    public Task<IActionResult> Restore(int id) => ChangeStatus(id, new[] { "Archived" }, "Draft", "Listing restored as a draft. Submit it again to publish.", "Restored listing to draft");

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var l = await Own(id);
        if (l is null) return NotFound();
        var args = new Dictionary<string, object?> { ["id"] = id };
        var active = await _db.ScalarAsync<int>($"SELECT COUNT(1) FROM dbo.Bookings WHERE ListingId = @id AND Status IN ({Db.InList(BookingStatus.Holding.Append(BookingStatus.PendingPayment), args, "s")})", args);
        if (active > 0) { FlashError("This listing has active or upcoming bookings. Archive it instead, or wait until they finish."); return Redirect($"/member/listings/{id}"); }
        await _db.ExecuteAsync("UPDATE dbo.Listings SET IsDeleted = 1, Status = N'Archived', UpdatedUtc = SYSUTCDATETIME() WHERE ListingId = @id AND OwnerUserId = @uid", new { id, uid = UserId });
        await _db.ExecuteAsync("DELETE FROM dbo.AvailabilityBlocks WHERE ListingId = @id AND BlockType IN (N'Blocked', N'Maintenance')", new { id });
        await _audit.LogAsync("Deleted listing", "Listings", "RN-" + id, l.Str("Status"), "Deleted");
        Flash("Listing deleted.");
        return Redirect("/member/listings");
    }

    [HttpPost("{id:int}/blocks")]
    public async Task<IActionResult> AddBlock(int id, DateTime? start, DateTime? end, string? type, string? reason)
    {
        var l = await Own(id);
        if (l is null) return NotFound();
        if (start is null || end is null || end < start) { FlashError("Choose a start and end date."); return Redirect($"/member/listings/{id}#availability"); }
        if (type is not ("Blocked" or "Maintenance")) type = "Blocked";
        var s = _fmt.ToUtc(start.Value.Date);
        var e = _fmt.ToUtc(end.Value.Date.AddDays(1));
        if (e <= DateTime.UtcNow) { FlashError("Choose dates in the future."); return Redirect($"/member/listings/{id}#availability"); }
        if (e - s > TimeSpan.FromDays(366)) { FlashError("Block at most one year at a time."); return Redirect($"/member/listings/{id}#availability"); }
        var free = await _db.ScalarAsync<int>(@"SELECT COUNT(1) FROM dbo.AvailabilityBlocks WHERE ListingId = @id AND BlockType IN (N'Booking', N'Reservation')
            AND (BlockType <> N'Reservation' OR ExpiresUtc > SYSUTCDATETIME()) AND StartUtc < @e AND EndUtc > @s", new { id, s, e });
        if (free > 0) { FlashError("Those dates overlap a booking. Cancel or move the booking first."); return Redirect($"/member/listings/{id}#availability"); }
        await _db.ExecuteAsync("INSERT INTO dbo.AvailabilityBlocks (ListingId, StartUtc, EndUtc, BlockType, Reason) VALUES (@id, @s, @e, @type, @reason)", new { id, s, e, type, reason = MemberSupport.Cut(reason, 200) });
        await _audit.LogAsync("Blocked dates", "Listings", "RN-" + id, null, $"{type} {start:yyyy-MM-dd}–{end:yyyy-MM-dd}");
        Flash("Dates blocked.");
        return Redirect($"/member/listings/{id}#availability");
    }

    [HttpPost("{id:int}/blocks/{blockId:long}/remove")]
    public async Task<IActionResult> RemoveBlock(int id, long blockId)
    {
        var n = await _db.ExecuteAsync(@"DELETE a FROM dbo.AvailabilityBlocks a JOIN dbo.Listings l ON l.ListingId = a.ListingId
            WHERE a.BlockId = @blockId AND a.ListingId = @id AND l.OwnerUserId = @uid AND a.BlockType IN (N'Blocked', N'Maintenance')", new { blockId, id, uid = UserId });
        if (n == 0) { FlashError("That block can't be removed."); }
        else { await _audit.LogAsync("Unblocked dates", "Listings", "RN-" + id); Flash("Dates released."); }
        return Redirect($"/member/listings/{id}#availability");
    }
}
