using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Services;

namespace Rently.Areas.Member;

[Route("member/locations")]
public sealed class LocationsController : MemberBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IAuditService _audit;
    public LocationsController(IDb db, ISettingsService s, IAuditService audit) { _db = db; _s = s; _audit = audit; }

    private async Task<IActionResult> Page(LocationForm form)
    {
        ViewData["Form"] = form;
        var rows = await _db.QueryAsync(@"SELECT m.*, (SELECT COUNT(1) FROM dbo.Listings l WHERE l.MemberLocationId = m.MemberLocationId AND l.IsDeleted = 0) AS Listings
            FROM dbo.MemberLocations m WHERE m.UserId = @uid AND m.IsDeleted = 0 ORDER BY m.IsDefault DESC, m.Name", new { uid = UserId });
        return View("Index", rows);
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(int? edit)
    {
        var form = new LocationForm();
        if (edit is { } id)
        {
            var r = await _db.QuerySingleAsync("SELECT * FROM dbo.MemberLocations WHERE MemberLocationId = @id AND UserId = @uid AND IsDeleted = 0", new { id, uid = UserId });
            if (r is null) return NotFound();
            form = new LocationForm { MemberLocationId = id, Name = r.Str("Name"), Address = r.Str("Address"), PublicArea = r.Str("PublicArea"), Emirate = r.Str("Emirate"), Instructions = r.StrOrNull("Instructions"), IsDefault = r.Bool("IsDefault") };
        }
        return await Page(form);
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save(LocationForm form)
    {
        form.Name = MemberSupport.Cut(form.Name, 60); form.Address = MemberSupport.Cut(form.Address, 300); form.PublicArea = MemberSupport.Cut(form.PublicArea, 80);
        if (form.Name is null) ModelState.AddModelError(nameof(form.Name), "Give the location a name, e.g. Home.");
        if (form.Address is null || form.Address.Length < 8) ModelState.AddModelError(nameof(form.Address), "Enter the full pickup address.");
        if (form.PublicArea is null) ModelState.AddModelError(nameof(form.PublicArea), "Enter the area renters see before booking, e.g. JLT.");
        if (!_s.GetList(SettingKeys.Emirates).Contains(form.Emirate)) ModelState.AddModelError(nameof(form.Emirate), "Choose an emirate.");
        if (!ModelState.IsValid) return await Page(form);
        var uid = UserId;
        try
        {
        await _db.InTransactionAsync(async tx =>
        {
            var count = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0", new { uid }, tx);
            var makeDefault = form.IsDefault || count == 0 || (form.MemberLocationId > 0 && count == 1);
            if (makeDefault) await _db.ExecuteAsync("UPDATE dbo.MemberLocations SET IsDefault = 0 WHERE UserId = @uid", new { uid }, tx);
            var args = new { uid, id = form.MemberLocationId, form.Name, form.Address, form.PublicArea, form.Emirate, instr = MemberSupport.Cut(form.Instructions, 600), def = makeDefault };
            if (form.MemberLocationId > 0)
            {
                var n = await _db.ExecuteAsync(@"UPDATE dbo.MemberLocations SET Name = @Name, Address = @Address, PublicArea = @PublicArea, Emirate = @Emirate, Instructions = @instr, IsDefault = @def
                                                 WHERE MemberLocationId = @id AND UserId = @uid AND IsDeleted = 0", args, tx);
                if (n == 0) throw new BusinessException("Location not found.");
                // Keep the public area shown on listings in step with the location.
                await _db.ExecuteAsync("UPDATE dbo.Listings SET PublicArea = @PublicArea, Emirate = @Emirate WHERE MemberLocationId = @id AND OwnerUserId = @uid", args, tx);
            }
            else
                await _db.ExecuteAsync(@"INSERT INTO dbo.MemberLocations (UserId, Name, Address, PublicArea, Emirate, Instructions, IsDefault) VALUES (@uid, @Name, @Address, @PublicArea, @Emirate, @instr, @def)", args, tx);
            await _audit.LogAsync(form.MemberLocationId > 0 ? "Edited pickup location" : "Added pickup location", "Members", "U-" + uid, null, form.Name, tx: tx);
        });
        }
        catch (BusinessException ex) { FlashError(ex.Message); return Redirect("/member/locations"); }
        Flash("Pickup location saved. Existing bookings keep the address they were confirmed with.");
        return Redirect("/member/locations");
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var used = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE MemberLocationId = @id AND OwnerUserId = @uid AND IsDeleted = 0 AND Status NOT IN (N'Archived')", new { id, uid = UserId });
        if (used > 0) { FlashError("This location is used by a listing. Move those listings to another location first."); return Redirect("/member/locations"); }
        // Remove the location and, if it was the default, promote the most recent remaining location so the member always has a default.
        var n = await _db.ExecuteAsync(@"UPDATE dbo.MemberLocations SET IsDeleted = 1, IsDefault = 0 WHERE MemberLocationId = @id AND UserId = @uid AND IsDeleted = 0;
            IF @@ROWCOUNT > 0 AND NOT EXISTS (SELECT 1 FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0 AND IsDefault = 1)
                UPDATE dbo.MemberLocations SET IsDefault = 1 WHERE MemberLocationId = (SELECT TOP 1 MemberLocationId FROM dbo.MemberLocations WHERE UserId = @uid AND IsDeleted = 0 ORDER BY MemberLocationId DESC);",
            new { id, uid = UserId });
        if (n > 0) { await _audit.LogAsync("Removed pickup location", "Members", "U-" + UserId); Flash("Location removed."); }
        return Redirect("/member/locations");
    }
}
