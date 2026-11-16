using System.Globalization;
using System.Text;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Services;

namespace Rently.Controllers;

/// <summary>Search filters for /browse and /c/{slug}. Every value is validated or allow-listed before use.</summary>
public sealed class BrowseFilter
{
    public string? Q { get; set; }
    public string? Cat { get; set; }
    public string? Sub { get; set; }
    public string? Emirate { get; set; }
    public string? Owner { get; set; }
    public decimal? Min { get; set; }
    public decimal? Max { get; set; }
    public decimal? Rating { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Sort { get; set; }
    public int Page { get; set; } = 1;
}

public sealed class BrowseVm
{
    public required BrowseFilter Filter { get; init; }
    public List<Row> Items { get; init; } = new();
    public int Total { get; init; }
    public int PageSize { get; init; }
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
    public List<Row> Categories { get; init; } = new();
    public List<Row> Subcategories { get; init; } = new();
    public Row? Category { get; init; }
    public string[] Emirates { get; init; } = Array.Empty<string>();
    public HashSet<int> Favourites { get; init; } = new();
}

public sealed class HomeVm
{
    public List<Row> Sections { get; init; } = new();
    public List<Row> Banners { get; init; } = new();
    public List<Row> Categories { get; init; } = new();
    public List<Row> Featured { get; init; } = new();
    public List<Row> Rently { get; init; } = new();
    public List<Row> Popular { get; init; } = new();
    public List<Row> Faq { get; init; } = new();
    public string[] Emirates { get; init; } = Array.Empty<string>();
    public HashSet<int> Favourites { get; init; } = new();
}

public sealed class ItemVm
{
    public required Row Listing { get; init; }
    public List<Row> Images { get; init; } = new();
    public List<Row> Specs { get; init; } = new();
    public List<Row> Charges { get; init; } = new();
    public List<Row> Reviews { get; init; } = new();
    public List<Row> Similar { get; init; } = new();
    public Row? Owner { get; init; }
    public Row? Location { get; init; }
    public string CalendarJson { get; init; } = "{\"blocks\":[]}";
    public bool IsFavourite { get; init; }
    public bool ShowExactAddress { get; init; }
    public string IdempotencyKey { get; init; } = Guid.NewGuid().ToString("N");
    public int[] RatingBars { get; init; } = new int[5];
    public HashSet<int> Favourites { get; init; } = new();
}

public sealed class ContactInput
{
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public string Topic { get; set; } = "";
    public string? BookingRef { get; set; }
    public string Body { get; set; } = "";
}

/// <summary>Public catalogue queries. Only published, non-deleted listings of approved members (or Rently) are ever returned.</summary>
public static class CatalogQuery
{
    public const string CardSelect = @"SELECT l.ListingId, l.Name, l.DailyPrice, l.Rating, l.ReviewCount, l.OwnerType, l.PublicArea, l.Emirate, l.BookingCount, l.CreatedUtc,
        c.Name AS CategoryName, c.NameAr AS CategoryNameAr, img.FileId AS Img, img.StaticPath AS ImgPath,
        CASE WHEN EXISTS (SELECT 1 FROM dbo.AvailabilityBlocks a WHERE a.ListingId = l.ListingId AND a.StartUtc <= SYSUTCDATETIME() AND a.EndUtc > SYSUTCDATETIME()
             AND (a.BlockType <> N'Reservation' OR a.ExpiresUtc > SYSUTCDATETIME())) THEN 1 ELSE 0 END AS BusyNow
        FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId
        LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId
        OUTER APPLY (SELECT TOP 1 i.FileId, i.StaticPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY i.SortOrder) img";

    public const string Visible = " l.IsDeleted = 0 AND l.Status = N'Published' AND (l.OwnerType = 'R' OR mp.Status = N'Approved') ";

    private static readonly Dictionary<string, string> Sorts = new()
    {
        ["newest"] = "l.CreatedUtc DESC",
        ["price-asc"] = "l.DailyPrice ASC, l.ListingId",
        ["price-desc"] = "l.DailyPrice DESC, l.ListingId",
        ["rating"] = "l.Rating DESC, l.ReviewCount DESC",
        ["popular"] = "l.BookingCount DESC, l.Rating DESC",
    };
    public static readonly (string Key, string Label)[] SortOptions =
        { ("", "Best match"), ("newest", "Newest"), ("price-asc", "Price: low to high"), ("price-desc", "Price: high to low"), ("rating", "Top rated"), ("popular", "Most rented") };

    public static async Task<(List<Row> Rows, int Total)> SearchAsync(IDb db, BrowseFilter f, string[] emirates, Fmt fmt, int pageSize)
    {
        var args = new Dictionary<string, object?>();
        var where = new StringBuilder(" WHERE" + Visible);
        var q = f.Q?.Trim();
        if (!string.IsNullOrEmpty(q))
        {
            if (q.Length > 100) q = q[..100];
            args["q"] = "%" + q.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
            where.Append(" AND (l.Name LIKE @q OR l.Brand LIKE @q OR l.Model LIKE @q OR l.Description LIKE @q OR c.Name LIKE @q OR c.NameAr LIKE @q)");
        }
        if (!string.IsNullOrEmpty(f.Cat)) { args["cat"] = f.Cat; where.Append(" AND c.Slug = @cat"); }
        if (!string.IsNullOrEmpty(f.Sub)) { args["sub"] = f.Sub; where.Append(" AND EXISTS (SELECT 1 FROM dbo.Subcategories s WHERE s.SubcategoryId = l.SubcategoryId AND s.Slug = @sub)"); }
        if (!string.IsNullOrEmpty(f.Emirate))
        {
            if (emirates.Contains(f.Emirate)) { args["em"] = f.Emirate; where.Append(" AND l.Emirate = @em"); }
            else f.Emirate = null;
        }
        if (f.Owner is "M" or "R") { args["own"] = f.Owner; where.Append(" AND l.OwnerType = @own"); } else f.Owner = null;
        // A minimum above the maximum is a typo, not a request for nothing: swap them (the form then shows the corrected range).
        if (f.Min is > 0 && f.Max is > 0 && f.Min > f.Max) (f.Min, f.Max) = (f.Max, f.Min);
        if (f.Min is > 0) { args["min"] = f.Min.Value; where.Append(" AND l.DailyPrice >= @min"); }
        if (f.Max is > 0) { args["max"] = f.Max.Value; where.Append(" AND l.DailyPrice <= @max"); }
        if (f.Rating is 3m or 4m or 4.5m) { args["rt"] = f.Rating.Value; where.Append(" AND l.Rating >= @rt"); } else f.Rating = null;
        if (f.From is { } from && f.To is { } to && to >= from)
        {
            args["af"] = fmt.ToUtc(from.Date);
            args["at"] = fmt.ToUtc(to.Date.AddDays(1));
            where.Append(@" AND NOT EXISTS (SELECT 1 FROM dbo.AvailabilityBlocks a WHERE a.ListingId = l.ListingId AND a.StartUtc < @at AND a.EndUtc > @af
                            AND (a.BlockType <> N'Reservation' OR a.ExpiresUtc > SYSUTCDATETIME()))");
        }
        var order = f.Sort is not null && Sorts.TryGetValue(f.Sort, out var o) ? o : (string.IsNullOrEmpty(q) ? "l.BookingCount DESC, l.Rating DESC, l.CreatedUtc DESC" : "CASE WHEN l.Name LIKE @q THEN 0 ELSE 1 END, l.Rating DESC");
        if (f.Sort is not null && !Sorts.ContainsKey(f.Sort)) f.Sort = null;
        if (f.Page < 1) f.Page = 1;
        var total = await db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Listings l JOIN dbo.Categories c ON c.CategoryId = l.CategoryId LEFT JOIN dbo.MemberProfiles mp ON mp.UserId = l.OwnerUserId" + where, args);
        args["off"] = (f.Page - 1) * pageSize;
        args["size"] = pageSize;
        var rows = await db.QueryAsync(CardSelect + where + " ORDER BY " + order + " OFFSET @off ROWS FETCH NEXT @size ROWS ONLY", args);
        return (rows, total);
    }

    public static async Task<HashSet<int>> FavouritesAsync(IDb db, int userId) =>
        userId == 0 ? new HashSet<int>() : (await db.QueryAsync("SELECT ListingId FROM dbo.Favourites WHERE UserId = @userId", new { userId })).Select(r => r.Int("ListingId")).ToHashSet();

    public static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string BrowseUrl(BrowseFilter f, string path, params (string Key, string? Value)[] changes)
    {
        var d = new Dictionary<string, string?>
        {
            ["q"] = f.Q, ["cat"] = path == "/browse" ? f.Cat : null, ["sub"] = f.Sub, ["emirate"] = f.Emirate, ["owner"] = f.Owner,
            ["min"] = f.Min?.ToString(CultureInfo.InvariantCulture), ["max"] = f.Max?.ToString(CultureInfo.InvariantCulture), ["rating"] = f.Rating?.ToString(CultureInfo.InvariantCulture),
            ["from"] = f.From is { } a ? Iso(a) : null, ["to"] = f.To is { } b ? Iso(b) : null, ["sort"] = f.Sort, ["page"] = f.Page > 1 ? f.Page.ToString(CultureInfo.InvariantCulture) : null,
        };
        foreach (var (k, v) in changes) d[k] = v;
        var parts = d.Where(kv => !string.IsNullOrEmpty(kv.Value)).Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value!));
        var qs = string.Join("&", parts);
        return path + (qs.Length > 0 ? "?" + qs : "");
    }
}

public static class PublicName
{
    /// <summary>"Aisha Al Marzouqi" → "Aisha A." (public pages never show full names of renters).</summary>
    public static string Short(string? full)
    {
        var p = (full ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return p.Length == 0 ? Loc.Current["Renter"] : p.Length == 1 ? p[0] : p[0] + " " + p[^1][0] + ".";
    }
}
