using System.Globalization;
using Microsoft.AspNetCore.Http;
using Rently.Data;

namespace Rently.Services;

/// <summary>A display currency. All money in Rently is stored and settled in the base currency (AED);
/// these let the shopfront show approximate prices in other currencies at admin-entered manual rates.</summary>
public sealed record Currency(string Code, string NameEn, string? NameAr, string Symbol, int DecimalPlaces, decimal RateToBase, bool IsBase, bool IsActive, int SortOrder);

public interface ICurrencyService
{
    /// <summary>Cookie that holds the visitor's chosen display currency.</summary>
    const string Cookie = "rently.cur";
    Task LoadAsync(CancellationToken ct = default);
    IReadOnlyList<Currency> Active { get; }
    Currency Base { get; }
    Currency? Find(string? code);
    /// <summary>The visitor's chosen display currency code, or the base currency when none/invalid.</summary>
    string CurrentCode(HttpContext ctx);
    /// <summary>Convert a base-currency (AED) amount into <paramref name="code"/>, rounded to that currency's precision.</summary>
    decimal FromBase(decimal baseAmount, string code);
    /// <summary>Format a base-currency (AED) amount in the given display currency, e.g. "$ 32.70" or "AED 120.00".</summary>
    string Format(decimal baseAmount, string code);
    /// <summary>Format a base-currency amount in the visitor's chosen display currency.</summary>
    string Show(HttpContext ctx, decimal baseAmount);
}

public sealed class CurrencyService : ICurrencyService
{
    private readonly IDb _db;
    private readonly ILogger<CurrencyService> _log;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Currency AedFallback = new("AED", "UAE Dirham", "درهم إماراتي", "AED", 2, 1m, true, true, 0);
    private volatile List<Currency> _all = new() { AedFallback };

    public CurrencyService(IDb db, ILogger<CurrencyService> log) { _db = db; _log = log; }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var rows = await _db.QueryAsync("SELECT Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, IsActive, SortOrder FROM dbo.Currencies ORDER BY SortOrder, Code", null, null, ct);
            if (rows.Count > 0)
                _all = rows.Select(r => new Currency(r.Str("Code"), r.Str("NameEn"), r.StrOrNull("NameAr"), r.Str("Symbol"),
                    r.Int("DecimalPlaces"), r.Dec("RateToBase"), r.Bool("IsBase"), r.Bool("IsActive"), r.Int("SortOrder"))).ToList();
        }
        catch (Exception ex)
        {
            // Table missing (pre-migration) or unreachable: fall back to AED only so the shopfront still works.
            _log.LogWarning(ex, "Could not load currencies; using AED only.");
            _all = new() { AedFallback };
        }
    }

    public IReadOnlyList<Currency> Active => _all.Where(c => c.IsActive).ToList();
    public Currency Base => _all.FirstOrDefault(c => c.IsBase) ?? _all.FirstOrDefault() ?? AedFallback;
    public Currency? Find(string? code) => code is null ? null : _all.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));

    public string CurrentCode(HttpContext ctx)
    {
        var code = ctx.Request.Cookies.TryGetValue(ICurrencyService.Cookie, out var c) ? c : null;
        var cur = Find(code);
        return cur is { IsActive: true } ? cur.Code : Base.Code;
    }

    public decimal FromBase(decimal baseAmount, string code)
    {
        var cur = Find(code) ?? Base;
        if (cur.IsBase || cur.RateToBase <= 0) return decimal.Round(baseAmount, cur.DecimalPlaces, MidpointRounding.AwayFromZero);
        return decimal.Round(baseAmount / cur.RateToBase, cur.DecimalPlaces, MidpointRounding.AwayFromZero);
    }

    public string Format(decimal baseAmount, string code)
    {
        var cur = Find(code) ?? Base;
        var value = FromBase(baseAmount, code);
        var num = value.ToString("#,##0." + new string('0', cur.DecimalPlaces), Inv);
        return cur.Symbol + " " + num;
    }

    public string Show(HttpContext ctx, decimal baseAmount) => Format(baseAmount, CurrentCode(ctx));
}
