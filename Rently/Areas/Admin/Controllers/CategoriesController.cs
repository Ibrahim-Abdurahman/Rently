using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Models;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;
using static Rently.Areas.Admin.AdminOps;

namespace Rently.Areas.Admin.Controllers;

public sealed class CategoryForm
{
    public int CategoryId { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? Description { get; set; }
    public string? NameAr { get; set; }
    public string? DescriptionAr { get; set; }
    public string Icon { get; set; } = "box-seam";
    public int SortOrder { get; set; }
    public bool IsFeatured { get; set; }
    public string Status { get; set; } = "Active";
    public decimal? MinDeposit { get; set; }
    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
}

public sealed class CategoryPageModel
{
    public required CategoryForm Form { get; init; }
    public Row? Existing { get; init; }
    public List<Row> Subcategories { get; init; } = new();
    public List<Row> Fields { get; init; } = new();
    public int ListingCount { get; init; }
}

[Route("admin/categories")]
public sealed partial class CategoriesController : AdminBaseController
{
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")] private static partial Regex SlugRx();
    public static readonly string[] FieldTypes = { "Text", "Number", "Select", "Yes/No" };
    private readonly IDb _db;
    private readonly IAuditService _audit;
    private readonly IFileStorage _files;
    public CategoriesController(IDb db, IAuditService audit, IFileStorage files) { _db = db; _audit = audit; _files = files; }

    [HttpGet("")]
    [RequirePermission("Categories.View")]
    public async Task<IActionResult> Index()
    {
        var rows = await _db.QueryAsync(@"SELECT c.*, (SELECT COUNT(1) FROM dbo.Listings l WHERE l.CategoryId = c.CategoryId AND l.IsDeleted = 0) AS Listings,
                                          (SELECT COUNT(1) FROM dbo.Listings l WHERE l.CategoryId = c.CategoryId AND l.IsDeleted = 0 AND l.Status = N'Published') AS Live,
                                          (SELECT COUNT(1) FROM dbo.Subcategories s WHERE s.CategoryId = c.CategoryId AND s.IsDeleted = 0) AS Subs
                                          FROM dbo.Categories c WHERE c.IsDeleted = 0 ORDER BY c.SortOrder, c.Name");
        return View(rows);
    }

    [HttpGet("new")]
    [RequirePermission("Categories.Create")]
    public IActionResult New() => View("Form", new CategoryPageModel { Form = new CategoryForm() });

    [HttpGet("{id:int}")]
    [RequirePermission("Categories.View")]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await _db.QuerySingleAsync("SELECT * FROM dbo.Categories WHERE CategoryId = @id AND IsDeleted = 0", new { id });
        if (c is null) return NotFound();
        return View("Form", await PageModel(new CategoryForm
        {
            CategoryId = id, Name = c.Str("Name"), Slug = c.Str("Slug"), Description = c.StrOrNull("Description"), NameAr = c.StrOrNull("NameAr"), DescriptionAr = c.StrOrNull("DescriptionAr"), Icon = c.Str("Icon"), SortOrder = c.Int("SortOrder"), IsFeatured = c.Bool("IsFeatured"),
            Status = c.Str("Status"), MinDeposit = c.Has("MinDeposit") ? c.Dec("MinDeposit") : null, MetaTitle = c.StrOrNull("MetaTitle"), MetaDescription = c.StrOrNull("MetaDescription"),
        }, c));
    }

    private async Task<CategoryPageModel> PageModel(CategoryForm f, Row? c) => new()
    {
        Form = f, Existing = c,
        Subcategories = f.CategoryId == 0 ? new() : await _db.QueryAsync("SELECT s.*, (SELECT COUNT(1) FROM dbo.Listings l WHERE l.SubcategoryId = s.SubcategoryId AND l.IsDeleted = 0) AS Listings FROM dbo.Subcategories s WHERE s.CategoryId = @id AND s.IsDeleted = 0 ORDER BY s.SortOrder, s.Name", new { id = f.CategoryId }),
        Fields = f.CategoryId == 0 ? new() : await _db.QueryAsync("SELECT * FROM dbo.CategoryFields WHERE CategoryId = @id ORDER BY SortOrder, Label", new { id = f.CategoryId }),
        ListingCount = f.CategoryId == 0 ? 0 : await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE CategoryId = @id AND IsDeleted = 0", new { id = f.CategoryId }),
    };

    [HttpPost("save")]
    [RequirePermission("Categories.Edit")]
    public async Task<IActionResult> Save(CategoryForm f, IFormFile? image)
    {
        f.Name = Clean(f.Name, 80); f.Slug = Clean(f.Slug, 60).ToLowerInvariant(); f.Description = Clean(f.Description, 400); f.NameAr = Clean(f.NameAr, 80); f.DescriptionAr = Clean(f.DescriptionAr, 400); f.Icon = Clean(f.Icon, 40).ToLowerInvariant();
        f.MetaTitle = Clean(f.MetaTitle, 120); f.MetaDescription = Clean(f.MetaDescription, 300);
        if (f.Name.Length < 2) ModelState.AddModelError("Name", "Enter a category name.");
        if (!SlugRx().IsMatch(f.Slug)) ModelState.AddModelError("Slug", "Use lowercase letters, numbers and hyphens only (e.g. outdoor-camping).");
        if (!SlugRx().IsMatch(f.Icon)) ModelState.AddModelError("Icon", "Use a Bootstrap Icons name like camera or box-seam.");
        if (f.Status is not ("Active" or "Hidden")) ModelState.AddModelError("Status", "Choose a status.");
        if (f.MinDeposit is < 0 or > 100000) ModelState.AddModelError("MinDeposit", "Minimum deposit must be between 0 and 100,000.");
        if (f.SortOrder is < 0 or > 9999) ModelState.AddModelError("SortOrder", "Sort order must be between 0 and 9999.");
        Row? existing = null;
        if (f.CategoryId > 0) { existing = await _db.QuerySingleAsync("SELECT * FROM dbo.Categories WHERE CategoryId = @id AND IsDeleted = 0", new { id = f.CategoryId }); if (existing is null) return NotFound(); }
        else if (!await Can("Categories.Create")) return Forbid();
        if (!ModelState.IsValid) return View("Form", await PageModel(f, existing));
        try
        {
            var id = await _db.InTransactionAsync(async tx =>
            {
                Guid? fileId = null;
                if (image is { Length: > 0 }) fileId = (await _files.SaveAsync(image, "category", false, null, StaffId, false, tx)).FileId;
                var args = new { f.Name, f.Slug, desc = f.Description is { Length: > 0 } ? f.Description : null, nameAr = f.NameAr is { Length: > 0 } ? f.NameAr : null, descAr = f.DescriptionAr is { Length: > 0 } ? f.DescriptionAr : null, f.Icon, f.SortOrder, f.IsFeatured, f.Status, f.MinDeposit,
                                 mt = f.MetaTitle is { Length: > 0 } ? f.MetaTitle : null, md = f.MetaDescription is { Length: > 0 } ? f.MetaDescription : null, fileId, id = f.CategoryId };
                var cid = f.CategoryId;
                if (cid == 0)
                    cid = await _db.ScalarAsync<int>(@"INSERT INTO dbo.Categories (Slug, Name, Description, NameAr, DescriptionAr, Icon, ImageFileId, SortOrder, IsFeatured, Status, MinDeposit, MetaTitle, MetaDescription)
                                                      OUTPUT INSERTED.CategoryId VALUES (@Slug, @Name, @desc, @nameAr, @descAr, @Icon, @fileId, @SortOrder, @IsFeatured, @Status, @MinDeposit, @mt, @md)", args, tx);
                else
                    await _db.ExecuteAsync(@"UPDATE dbo.Categories SET Slug = @Slug, Name = @Name, Description = @desc, NameAr = @nameAr, DescriptionAr = @descAr, Icon = @Icon, ImageFileId = COALESCE(@fileId, ImageFileId), SortOrder = @SortOrder,
                                             IsFeatured = @IsFeatured, Status = @Status, MinDeposit = @MinDeposit, MetaTitle = @mt, MetaDescription = @md WHERE CategoryId = @id", args, tx);
                if (f.IsFeatured)
                    await _db.ExecuteAsync("IF NOT EXISTS (SELECT 1 FROM dbo.FeaturedCategories WHERE CategoryId = @cid) INSERT INTO dbo.FeaturedCategories (CategoryId, SortOrder) VALUES (@cid, @so)", new { cid, so = f.SortOrder }, tx);
                else
                    await _db.ExecuteAsync("DELETE FROM dbo.FeaturedCategories WHERE CategoryId = @cid", new { cid }, tx);
                await _audit.LogAsync(f.CategoryId == 0 ? "Created category" : "Updated category", "Categories", f.Slug,
                    existing is null ? null : $"{existing.Str("Name")} / {existing.Str("NameAr")} ({existing.Str("Status")})", $"{f.Name} / {f.NameAr} ({f.Status})", tx: tx);
                return cid;
            });
            Flash("Category saved.");
            return Redirect($"/admin/categories/{id}");
        }
        catch (BusinessException ex) { ModelState.AddModelError("image", ex.Message); return View("Form", await PageModel(f, existing)); }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex)) { ModelState.AddModelError("Slug", "Another category already uses this slug."); return View("Form", await PageModel(f, existing)); }
    }

    [HttpPost("{id:int}/delete")]
    [RequirePermission("Categories.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var n = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE CategoryId = @id AND IsDeleted = 0", new { id });
        if (n > 0) { FlashError($"This category has {n} listing(s). Hide it instead, or move the listings first."); return Redirect($"/admin/categories/{id}"); }
        await _db.ExecuteAsync("DELETE FROM dbo.FeaturedCategories WHERE CategoryId = @id; UPDATE dbo.Categories SET IsDeleted = 1, Status = N'Hidden' WHERE CategoryId = @id", new { id });
        await _audit.LogAsync("Deleted category", "Categories", "C-" + id);
        Flash("Category deleted.");
        return Redirect("/admin/categories");
    }

    [HttpPost("{id:int}/subcategories")]
    [RequirePermission("Categories.Edit")]
    public async Task<IActionResult> SaveSub(int id, int subcategoryId, string name, string? nameAr, string slug, int sortOrder, string status)
    {
        name = Clean(name, 80); nameAr = Clean(nameAr, 80); string? ar = nameAr.Length > 0 ? nameAr : null; slug = Clean(slug, 60).ToLowerInvariant();
        if (name.Length < 2 || !SlugRx().IsMatch(slug) || status is not ("Active" or "Hidden")) { FlashError("Enter a name, a slug (lowercase, hyphens) and a status."); return Redirect($"/admin/categories/{id}#subs"); }
        try
        {
            if (subcategoryId == 0)
                await _db.ExecuteAsync("INSERT INTO dbo.Subcategories (CategoryId, Slug, Name, NameAr, SortOrder, Status) VALUES (@id, @slug, @name, @ar, @sortOrder, @status)", new { id, slug, name, ar, sortOrder, status });
            else
                await _db.ExecuteAsync("UPDATE dbo.Subcategories SET Slug = @slug, Name = @name, NameAr = @ar, SortOrder = @sortOrder, Status = @status WHERE SubcategoryId = @subcategoryId AND CategoryId = @id", new { id, subcategoryId, slug, name, ar, sortOrder, status });
            await _audit.LogAsync(subcategoryId == 0 ? "Added subcategory" : "Updated subcategory", "Categories", "C-" + id, null, $"{name} / {ar} ({status})");
            Flash("Subcategory saved.");
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex)) { FlashError("That slug is already used in this category."); }
        return Redirect($"/admin/categories/{id}#subs");
    }

    [HttpPost("{id:int}/subcategories/{subId:int}/delete")]
    [RequirePermission("Categories.Delete")]
    public async Task<IActionResult> DeleteSub(int id, int subId)
    {
        if (await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings WHERE SubcategoryId = @subId AND IsDeleted = 0", new { subId }) > 0)
        { FlashError("This subcategory has listings. Hide it instead."); return Redirect($"/admin/categories/{id}#subs"); }
        await _db.ExecuteAsync("UPDATE dbo.Subcategories SET IsDeleted = 1 WHERE SubcategoryId = @subId AND CategoryId = @id", new { id, subId });
        await _audit.LogAsync("Deleted subcategory", "Categories", "C-" + id, "SC-" + subId, null);
        Flash("Subcategory deleted.");
        return Redirect($"/admin/categories/{id}#subs");
    }

    [HttpPost("{id:int}/fields")]
    [RequirePermission("Categories.Edit")]
    public async Task<IActionResult> AddField(int id, string label, string fieldType, string? options, bool isRequired, bool isFilterable, int sortOrder)
    {
        label = Clean(label, 80); options = Clean(options, 600);
        if (label.Length < 2 || !FieldTypes.Contains(fieldType)) { FlashError("Enter a label and choose a field type."); return Redirect($"/admin/categories/{id}#fields"); }
        if (fieldType == "Select" && options.Split(',', StringSplitOptions.RemoveEmptyEntries).Length < 2) { FlashError("A select field needs at least two comma-separated options."); return Redirect($"/admin/categories/{id}#fields"); }
        await _db.ExecuteAsync("INSERT INTO dbo.CategoryFields (CategoryId, Label, FieldType, Options, IsRequired, IsFilterable, SortOrder) VALUES (@id, @label, @fieldType, @opts, @isRequired, @isFilterable, @sortOrder)",
            new { id, label, fieldType, opts = fieldType == "Select" ? options : null, isRequired, isFilterable, sortOrder });
        await _audit.LogAsync("Added category field", "Categories", "C-" + id, null, $"{label} ({fieldType})");
        Flash("Field added.");
        return Redirect($"/admin/categories/{id}#fields");
    }

    [HttpPost("{id:int}/fields/{fieldId:int}/delete")]
    [RequirePermission("Categories.Delete")]
    public async Task<IActionResult> DeleteField(int id, int fieldId)
    {
        await _db.ExecuteAsync("DELETE FROM dbo.CategoryFields WHERE FieldId = @fieldId AND CategoryId = @id", new { id, fieldId });
        await _audit.LogAsync("Removed category field", "Categories", "C-" + id, "F-" + fieldId, null);
        Flash("Field removed.");
        return Redirect($"/admin/categories/{id}#fields");
    }
}
