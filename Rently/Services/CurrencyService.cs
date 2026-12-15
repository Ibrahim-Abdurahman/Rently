using System.Globalization;
using Microsoft.AspNetCore.Http;
using Rently.Data;

namespace Rently.Services;

/// <summary>A currency the shopfront can trade in. All money in Rently is stored and settled in the base currency (AED);
/// visitors in another market see, book and pay in their own currency at the admin-entered manual rate.</summary>
public sealed record Currency(string Code, string NameEn, string? NameAr, string Symbol, int DecimalPlaces, decimal RateToBase, bool IsBase, bool IsActive, int SortOrder);

/// <summary>A market: the country a visitor shops from. It decides the currency they see and pay in and the
/// tax (VAT) rate applied at checkout. Backed by dbo.TaxRates.</summary>
public sealed record Market(string Country, string? NameAr, decimal VatRate, string CurrencyCode, bool IsActive, int SortOrder);

public interface ICurrencyService
{
    /// <summary>Cookie that holds the visitor's chosen market (country).</summary>
    const string MarketCookie = "rently.market";
    /// <summary>Legacy cookie from the display-only currency switch; still honoured when no market cookie is set.</summary>
    const string Cookie = "rently.cur";

    Task LoadAsync(CancellationToken ct = default);

    IReadOnlyList<Currency> Active { get; }
    Currency Base { get; }
    Currency? Find(string? code);

    IReadOnlyList<Market> Markets { get; }
    Market? FindMarket(string? country);
    /// <summary>The market the visitor is shopping in: their chosen one, else the operating country, else the base currency's.</summary>
    Market CurrentMarket(HttpContext ctx);
    /// <summary>The currency code of the visitor's market.</summary>
    string CurrentCode(HttpContext ctx);

    /// <summary>Convert a base-currency (AED) amount into <paramref name="code"/>, rounded to that currency's precision.</summary>
    decimal FromBase(decimal baseAmount, string code);
    /// <summary>Convert a base-currency amount using a stored rate snapshot (AED per unit) instead of today's rate.</summary>
    decimal FromBaseAt(decimal baseAmount, string code, decimal rateToBase);
    /// <summary>Format a base-currency (AED) amount in the given currency at today's rate, e.g. "$ 32.70" or "AED 120.00".</summary>
    string Format(decimal baseAmount, string code);
    /// <summary>Format a base-currency amount in <paramref name="code"/> at a stored rate snapshot.</summary>
    string FormatAt(decimal baseAmount, string code, decimal rateToBase);
    /// <summary>Format an amount that is already expressed in <paramref name="code"/> (no conversion).</summary>
    string FormatNative(decimal amount, string code);
    /// <summary>Format a base-currency amount in the visitor's market currency.</summary>
    string Show(HttpContext ctx, decimal baseAmount);
    /// <summary>Format a booking's base-currency amount in the currency the booking was charged in, using the rate frozen on
    /// the booking (columns ChargeCurrency / ChargeFxRate). Falls back to the base currency for older bookings.</summary>
    string Charged(Row booking, decimal baseAmount);
    /// <summary>The currency a booking was charged in (ChargeCurrency), or the base currency when not set.</summary>
    Currency ChargeCurrencyOf(Row booking);
}

public sealed class CurrencyService : ICurrencyService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly ILogger<CurrencyService> _log;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Currency AedFallback = new("AED", "UAE Dirham", "درهم إماراتي", "AED", 2, 1m, true, true, 0);
    private volatile List<Currency> _all = new() { AedFallback };
    private volatile List<Market> _markets = new();

    public CurrencyService(IDb db, ISettingsService s, ILogger<CurrencyService> log)
    {
        _db = db; _s = s; _log = log;
        // The General settings page picks the platform currency and operating country from the live tables.
        Rently.Infrastructure.SettingsCatalog.DynamicOptions = key => key switch
        {
            SettingKeys.Currency => _all.OrderBy(c => c.SortOrder).ThenBy(c => c.Code).Select(c => c.Code).ToArray(),
            SettingKeys.OperatingCountry => _markets.Where(m => m.IsActive).OrderBy(m => m.SortOrder).ThenBy(m => m.Country).Select(m => m.Country).ToArray(),
            _ => null,
        };
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var rows = await _db.QueryAsync("SELECT Code, NameEn, NameAr, Symbol, DecimalPlaces, RateToBase, IsBase, IsActive, SortOrder FROM dbo.Currencies ORDER BY SortOrder, Code", null, null, ct);
            if (rows.Count > 0)
                _all = rows.Select(r => new Currency(r.Str("Code").Trim(), r.Str("NameEn"), r.StrOrNull("NameAr"), r.Str("Symbol"),
                    r.Int("DecimalPlaces"), r.Dec("RateToBase"), r.Bool("IsBase"), r.Bool("IsActive"), r.Int("SortOrder"))).ToList();
        }
        catch (Exception ex)
        {
            // Table missing (pre-migration) or unreachable: fall back to AED only so the shopfront still works.
            _log.LogWarning(ex, "Could not load currencies; using AED only.");
            _all = new() { AedFallback };
        }
        try
        {
            var rows = await _db.QueryAsync("SELECT Country, NameAr, RatePercent, CurrencyCode, IsActive, SortOrder FROM dbo.TaxRates ORDER BY SortOrder, Country", null, null, ct);
            _markets = rows.Select(r => new Market(r.Str("Country"), r.StrOrNull("NameAr"), r.Dec("RatePercent"), r.Str("CurrencyCode").Trim(), r.Bool("IsActive"), r.Int("SortOrder"))).ToList();
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Could not load markets; using the operating country only.");
            _markets = new();
        }
    }

    public IReadOnlyList<Currency> Active => _all.Where(c => c.IsActive).ToList();
    public Currency Base => _all.FirstOrDefault(c => c.IsBase) ?? _all.FirstOrDefault() ?? AedFallback;
    public Currency? Find(string? code) => code is null ? null : _all.FirstOrDefault(c => string.Equals(c.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Active markets whose currency is also active (a market with a switched-off currency can't be shopped in).</summary>
    public IReadOnlyList<Market> Markets => _markets.Where(m => m.IsActive && Find(m.CurrencyCode) is { IsActive: true }).ToList();
    public Market? FindMarket(string? country) => string.IsNullOrWhiteSpace(country) ? null
        : _markets.FirstOrDefault(m => string.Equals(m.Country, country.Trim(), StringComparison.OrdinalIgnoreCase));

    private Market DefaultMarket()
    {
        var op = FindMarket(_s.Get(SettingKeys.OperatingCountry));
        if (op is { IsActive: true } && Find(op.CurrencyCode) is { IsActive: true }) return op;
        var first = Markets.FirstOrDefault(m => m.CurrencyCode == Base.Code) ?? Markets.FirstOrDefault();
        return first ?? new Market(_s.Get(SettingKeys.OperatingCountry) is { Length: > 0 } c ? c : "United Arab Emirates", null, _s.GetDec(SettingKeys.VatRate, 5), Base.Code, true, 0);
    }

    public Market CurrentMarket(HttpContext ctx)
    {
        if (ctx.Request.Cookies.TryGetValue(ICurrencyService.MarketCookie, out var country) && FindMarket(country) is { IsActive: true } m && Find(m.CurrencyCode) is { IsActive: true })
            return m;
        // Legacy display-currency cookie: pick the first market that trades in that currency.
        if (ctx.Request.Cookies.TryGetValue(ICurrencyService.Cookie, out var code) && Find(code) is { IsActive: true } cur && Markets.FirstOrDefault(x => x.CurrencyCode == cur.Code) is { } byCur)
            return byCur;
        return DefaultMarket();
    }

    public string CurrentCode(HttpContext ctx) => CurrentMarket(ctx).CurrencyCode;

    public decimal FromBase(decimal baseAmount, string code) => FromBaseAt(baseAmount, code, (Find(code) ?? Base).RateToBase);

    public decimal FromBaseAt(decimal baseAmount, string code, decimal rateToBase)
    {
        var cur = Find(code) ?? Base;
        if (cur.IsBase || rateToBase <= 0) return decimal.Round(baseAmount, cur.DecimalPlaces, MidpointRounding.AwayFromZero);
        return decimal.Round(baseAmount / rateToBase, cur.DecimalPlaces, MidpointRounding.AwayFromZero);
    }

    public string Format(decimal baseAmount, string code) => FormatNative(FromBase(baseAmount, code), code);
    public string FormatAt(decimal baseAmount, string code, decimal rateToBase) => FormatNative(FromBaseAt(baseAmount, code, rateToBase), code);

    public string FormatNative(decimal amount, string code)
    {
        var cur = Find(code);
        if (cur is null) return (code ?? Base.Code).Trim().ToUpperInvariant() + " " + amount.ToString("#,##0.00", Inv);
        var num = amount.ToString("#,##0." + new string('0', cur.DecimalPlaces), Inv);
        return cur.Symbol + " " + num;
    }

    public string Show(HttpContext ctx, decimal baseAmount) => Format(baseAmount, CurrentCode(ctx));

    public Currency ChargeCurrencyOf(Row booking)
    {
        var code = booking.Has("ChargeCurrency") ? booking.StrOrNull("ChargeCurrency") : null;
        return Find(code) ?? Base;
    }

    public string Charged(Row booking, decimal baseAmount)
    {
        var cur = ChargeCurrencyOf(booking);
        if (cur.IsBase) return FormatNative(decimal.Round(baseAmount, cur.DecimalPlaces, MidpointRounding.AwayFromZero), cur.Code);
        var rate = booking.Has("ChargeFxRate") ? booking.Dec("ChargeFxRate") : 0m;
        return rate > 0 ? FormatAt(baseAmount, cur.Code, rate) : Format(baseAmount, cur.Code);
    }
}
