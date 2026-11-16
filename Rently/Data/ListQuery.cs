using System.Text;

namespace Rently.Data;

public enum ColKind { Text, Money, Date, DateTime, Status, Ownership, Person, Item, Link, Number, Percent, Bool }

/// <summary>A column shown in a data table. <see cref="Sql"/> is a fixed expression from code, never from input.</summary>
public sealed record Col(string Key, string Header, ColKind Kind = ColKind.Text, string? Sql = null, bool Sortable = true, string? LinkFormat = null, string? SubKey = null, string? ImageKey = null);

/// <summary>A filter the user can choose. Only values listed in <see cref="Options"/> are accepted.</summary>
public sealed record Filter(string Key, string Label, string Sql, IReadOnlyList<(string Value, string Label)> Options);

/// <summary>A status tab. <see cref="Statuses"/> are fixed values matched against the column alias <see cref="ListDef.StatusSql"/>.</summary>
public sealed record StatusTab(string Slug, string Label, string[] Statuses);

public sealed class ListDef
{
    public required string Name { get; init; }
    /// <summary>SELECT ... FROM ... (no WHERE). Must alias every column used in <see cref="Columns"/>.</summary>
    public required string Select { get; init; }
    /// <summary>Optional fixed WHERE fragment, may reference parameters supplied in <see cref="BaseArgs"/>.</summary>
    public string? Where { get; init; }
    public Dictionary<string, object?> BaseArgs { get; init; } = new();
    public required IReadOnlyList<Col> Columns { get; init; }
    public string[] SearchSql { get; init; } = Array.Empty<string>();
    public IReadOnlyList<Filter> Filters { get; init; } = Array.Empty<Filter>();
    public string? StatusSql { get; init; }
    public IReadOnlyList<StatusTab> Tabs { get; init; } = Array.Empty<StatusTab>();
    /// <summary>Column alias holding the status, e.g. "Status".</summary>
    public string DefaultSort { get; init; } = "1 DESC";
    public string? DateSql { get; init; }
}

public sealed class ListRequest
{
    public string? Q { get; set; }
    public string? Sort { get; set; }
    public string? Dir { get; set; }
    public int Page { get; set; } = 1;
    public int Size { get; set; } = 25;
    public string? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public Dictionary<string, string?> Filters { get; set; } = new();
}

public sealed class PagedResult
{
    public required ListDef Def { get; init; }
    public required ListRequest Request { get; init; }
    public List<Row> Rows { get; init; } = new();
    public int Total { get; init; }
    public Dictionary<string, int> TabCounts { get; init; } = new();
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)Request.Size));
}

public interface IListService
{
    Task<PagedResult> RunAsync(ListDef def, ListRequest req, bool export = false, CancellationToken ct = default);
}

public sealed class ListService : IListService
{
    private static readonly int[] Sizes = { 10, 25, 50, 100 };
    private readonly IDb _db;
    public ListService(IDb db) { _db = db; }

    public async Task<PagedResult> RunAsync(ListDef def, ListRequest req, bool export = false, CancellationToken ct = default)
    {
        if (!Sizes.Contains(req.Size)) req.Size = 25;
        if (req.Page < 1) req.Page = 1;
        var args = new Dictionary<string, object?>(def.BaseArgs);
        var where = new StringBuilder(" WHERE 1=1");
        if (!string.IsNullOrWhiteSpace(def.Where)) where.Append(" AND (").Append(def.Where).Append(')');

        var q = req.Q?.Trim();
        if (!string.IsNullOrEmpty(q) && def.SearchSql.Length > 0)
        {
            if (q.Length > 100) q = q[..100];
            args["q"] = "%" + q.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
            where.Append(" AND (").Append(string.Join(" OR ", def.SearchSql.Select(s => s + " LIKE @q"))).Append(')');
        }
        var i = 0;
        foreach (var f in def.Filters)
        {
            if (!req.Filters.TryGetValue(f.Key, out var v) || string.IsNullOrEmpty(v)) continue;
            if (!f.Options.Any(o => o.Value == v)) continue; // allow-list
            var n = "f" + i++;
            args[n] = v;
            where.Append(" AND ").Append(f.Sql).Append(" = @").Append(n);
        }
        if (def.DateSql is not null)
        {
            if (req.From is { } from) { args["dfrom"] = from.Date; where.Append(" AND ").Append(def.DateSql).Append(" >= @dfrom"); }
            if (req.To is { } to) { args["dto"] = to.Date.AddDays(1); where.Append(" AND ").Append(def.DateSql).Append(" < @dto"); }
        }

        var inner = def.Select + where;
        var outerWhere = new StringBuilder(" WHERE 1=1");
        var tab = def.Tabs.FirstOrDefault(t => t.Slug == req.Status);
        if (tab is not null && tab.Statuses.Length > 0 && def.StatusSql is not null)
            outerWhere.Append(" AND x.[").Append(def.StatusSql).Append("] IN (").Append(Db.InList(tab.Statuses, args, "st")).Append(')');

        // ORDER BY uses a column alias from the allow-list only; never raw input.
        var col = def.Columns.FirstOrDefault(c => c.Sortable && string.Equals(c.Key, req.Sort, StringComparison.OrdinalIgnoreCase));
        var order = col is null ? def.DefaultSort : "x.[" + col.Key + "]" + (string.Equals(req.Dir, "asc", StringComparison.OrdinalIgnoreCase) ? " ASC" : " DESC");

        var total = await _db.ScalarAsync<int>($"SELECT COUNT(1) FROM ({inner}) x{outerWhere}", args, null, ct);
        var sql = $"SELECT x.* FROM ({inner}) x{outerWhere} ORDER BY {order}" + (export ? "" : " OFFSET @off ROWS FETCH NEXT @size ROWS ONLY");
        if (!export) { args["off"] = (req.Page - 1) * req.Size; args["size"] = req.Size; }
        var rows = await _db.QueryAsync(sql, args, null, ct);

        var counts = new Dictionary<string, int>();
        if (def.Tabs.Count > 0 && def.StatusSql is not null)
        {
            var grouped = await _db.QueryAsync($"SELECT x.[{def.StatusSql}] AS s, COUNT(1) AS n FROM ({inner}) x GROUP BY x.[{def.StatusSql}]", args, null, ct);
            foreach (var t in def.Tabs)
                counts[t.Slug] = t.Statuses.Length == 0 ? grouped.Sum(g => g.Int("n")) : grouped.Where(g => t.Statuses.Contains(g.Str("s"))).Sum(g => g.Int("n"));
        }
        return new PagedResult { Def = def, Request = req, Rows = rows, Total = total, TabCounts = counts };
    }

}
