using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Reflection;
using Microsoft.Data.SqlClient;

namespace Rently.Data;

/// <summary>
/// A database row returned by a query. Column names are case-insensitive.
/// </summary>
public sealed class Row : Dictionary<string, object?>
{
    public Row() : base(StringComparer.OrdinalIgnoreCase) { }

    public bool Has(string col) => TryGetValue(col, out var v) && v is not null && v is not DBNull;
    public string Str(string col) => Has(col) ? Convert.ToString(this[col], CultureInfo.InvariantCulture) ?? "" : "";
    public string? StrOrNull(string col) => Has(col) ? Str(col) : null;
    public int Int(string col) => Has(col) ? Convert.ToInt32(this[col], CultureInfo.InvariantCulture) : 0;
    public int? IntOrNull(string col) => Has(col) ? Int(col) : null;
    public long Long(string col) => Has(col) ? Convert.ToInt64(this[col], CultureInfo.InvariantCulture) : 0;
    public decimal Dec(string col) => Has(col) ? Convert.ToDecimal(this[col], CultureInfo.InvariantCulture) : 0m;
    public bool Bool(string col) => Has(col) && Convert.ToBoolean(this[col], CultureInfo.InvariantCulture);
    public DateTime Date(string col) => Has(col) ? DateTime.SpecifyKind(Convert.ToDateTime(this[col], CultureInfo.InvariantCulture), DateTimeKind.Utc) : DateTime.MinValue;
    public DateTime? DateOrNull(string col) => Has(col) ? Date(col) : null;
    public Guid Guid(string col) => Has(col) ? (Guid)this[col]! : System.Guid.Empty;
}

/// <summary>An open connection and transaction, passed to code that must run atomically.</summary>
public sealed class DbTx
{
    internal DbTx(SqlConnection c, SqlTransaction t) { Connection = c; Transaction = t; }
    internal SqlConnection Connection { get; }
    internal SqlTransaction Transaction { get; }
}

public class DatabaseUnavailableException : Exception
{
    public DatabaseUnavailableException(Exception inner) : base("The database is not available.", inner) { }
}

public interface IDb
{
    Task<List<Row>> QueryAsync(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default);
    Task<Row?> QuerySingleAsync(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default);
    Task<int> ExecuteAsync(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default);
    Task<T?> ScalarAsync<T>(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default);
    Task<T> InTransactionAsync<T>(Func<DbTx, Task<T>> work, IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default);
    Task InTransactionAsync(Func<DbTx, Task> work, IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default);
    Task<bool> CanConnectAsync(CancellationToken ct = default);
}

/// <summary>
/// The only gateway to SQL Server. Every value is sent as a SqlParameter; SQL text is never built from user input.
/// Dynamic ORDER BY / column choices must come from allow-lists (see <see cref="ListQuery"/>).
/// </summary>
public sealed class Db : IDb
{
    private readonly string _cs;
    private readonly ILogger<Db> _log;

    public Db(IConfiguration cfg, ILogger<Db> log)
    {
        _cs = cfg.GetConnectionString("Rently") ?? throw new InvalidOperationException("ConnectionStrings:Rently is not configured.");
        _log = log;
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var c = new SqlConnection(_cs);
        try { await c.OpenAsync(ct); return c; }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            await c.DisposeAsync();
            _log.LogError(ex, "Database connection failed");
            throw new DatabaseUnavailableException(ex);
        }
    }

    private static DbCommand Build(SqlConnection c, SqlTransaction? t, string sql, object? args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = t;
        cmd.CommandTimeout = 60;
        foreach (var p in ToParameters(args)) cmd.Parameters.Add(p);
        return cmd;
    }

    /// <summary>Converts an anonymous object or dictionary to SQL parameters (@PropertyName).</summary>
    public static IEnumerable<SqlParameter> ToParameters(object? args)
    {
        if (args is null) yield break;
        if (args is IDictionary<string, object?> dict)
        {
            foreach (var kv in dict) yield return Param(kv.Key, kv.Value);
            yield break;
        }
        foreach (var prop in args.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            yield return Param(prop.Name, prop.GetValue(args));
    }

    private static SqlParameter Param(string name, object? value)
    {
        var p = new SqlParameter(name.StartsWith('@') ? name : "@" + name, value ?? DBNull.Value);
        // Money is 2 dp, but exchange rates (DECIMAL(18,6)) and the like carry more: keep the value's own scale, up to 6.
        if (value is decimal d) { p.Precision = 18; p.Scale = (byte)Math.Clamp((int)d.Scale, 2, 6); }
        if (value is string s) p.Size = s.Length <= 4000 ? 4000 : -1;
        return p;
    }

    private static async Task<List<Row>> Read(DbCommand cmd, CancellationToken ct)
    {
        var list = new List<Row>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var row = new Row();
            for (var i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            list.Add(row);
        }
        return list;
    }

    public async Task<List<Row>> QueryAsync(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default)
    {
        if (tx is not null) { await using var c1 = Build(tx.Connection, tx.Transaction, sql, args); return await Read(c1, ct); }
        await using var conn = await OpenAsync(ct);
        await using var cmd = Build(conn, null, sql, args);
        return await Read(cmd, ct);
    }

    public async Task<Row?> QuerySingleAsync(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default)
        => (await QueryAsync(sql, args, tx, ct)).FirstOrDefault();

    public async Task<int> ExecuteAsync(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default)
    {
        if (tx is not null) { await using var c1 = Build(tx.Connection, tx.Transaction, sql, args); return await c1.ExecuteNonQueryAsync(ct); }
        await using var conn = await OpenAsync(ct);
        await using var cmd = Build(conn, null, sql, args);
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<T?> ScalarAsync<T>(string sql, object? args = null, DbTx? tx = null, CancellationToken ct = default)
    {
        object? v;
        if (tx is not null) { await using var c1 = Build(tx.Connection, tx.Transaction, sql, args); v = await c1.ExecuteScalarAsync(ct); }
        else
        {
            await using var conn = await OpenAsync(ct);
            await using var cmd = Build(conn, null, sql, args);
            v = await cmd.ExecuteScalarAsync(ct);
        }
        if (v is null || v is DBNull) return default;
        var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
        return (T)Convert.ChangeType(v, target, CultureInfo.InvariantCulture);
    }

    public async Task<T> InTransactionAsync<T>(Func<DbTx, Task<T>> work, IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default)
    {
        await using var conn = await OpenAsync(ct);
        await using var t = conn.BeginTransaction(isolation);
        try
        {
            var result = await work(new DbTx(conn, t));
            await t.CommitAsync(ct);
            return result;
        }
        catch
        {
            try { await t.RollbackAsync(ct); } catch (Exception rex) { _log.LogWarning(rex, "Rollback failed"); }
            throw;
        }
    }

    public Task InTransactionAsync(Func<DbTx, Task> work, IsolationLevel isolation = IsolationLevel.ReadCommitted, CancellationToken ct = default)
        => InTransactionAsync<bool>(async tx => { await work(tx); return true; }, isolation, ct);

    public async Task<bool> CanConnectAsync(CancellationToken ct = default)
    {
        try { return await ScalarAsync<int>("SELECT 1", null, null, ct) == 1; }
        catch { return false; }
    }

    /// <summary>Builds "@p0,@p1,..." for IN clauses and adds the values to <paramref name="args"/>.</summary>
    public static string InList<T>(IEnumerable<T> values, Dictionary<string, object?> args, string prefix = "in")
    {
        var names = new List<string>();
        var i = 0;
        foreach (var v in values) { var n = $"{prefix}{i++}"; args[n] = v; names.Add("@" + n); }
        return names.Count == 0 ? "NULL" : string.Join(",", names);
    }
}

/// <summary>Maps SQL Server error numbers to friendly outcomes so raw SQL errors are never shown.</summary>
public static class SqlErrors
{
    public static bool IsDuplicate(Exception ex) => ex is SqlException s && (s.Number == 2627 || s.Number == 2601);
    public static bool IsForeignKey(Exception ex) => ex is SqlException s && s.Number == 547;
    public static bool IsDeadlock(Exception ex) => ex is SqlException s && s.Number == 1205;
}
