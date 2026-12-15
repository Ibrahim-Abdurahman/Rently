namespace Rently.Services;

/// <summary>Booking statuses and the only transitions allowed between them.</summary>
public static class BookingStatus
{
    public const string PendingPayment = "Pending Payment", PendingOwnerApproval = "Pending Owner Approval", Confirmed = "Confirmed", ReadyForPickup = "Ready for Pickup",
        Collected = "Collected", ActiveRental = "Active Rental", ExtensionRequested = "Extension Requested", ReturnDue = "Return Due", Overdue = "Overdue",
        Returned = "Returned", Completed = "Completed", CancellationRequested = "Cancellation Requested", Cancelled = "Cancelled", RefundPending = "Refund Pending",
        Refunded = "Refunded", Disputed = "Disputed", Rejected = "Rejected", Expired = "Expired";

    public static readonly string[] All = { PendingPayment, PendingOwnerApproval, Confirmed, ReadyForPickup, Collected, ActiveRental, ExtensionRequested, ReturnDue, Overdue, Returned, Completed, CancellationRequested, Cancelled, RefundPending, Refunded, Disputed, Rejected, Expired };

    private static readonly Dictionary<string, string[]> Next = new()
    {
        [PendingPayment] = new[] { PendingOwnerApproval, Confirmed, Cancelled, Expired },
        [PendingOwnerApproval] = new[] { Confirmed, Rejected, Cancelled, Expired },
        [Confirmed] = new[] { ReadyForPickup, Collected, ActiveRental, CancellationRequested, Cancelled },
        [ReadyForPickup] = new[] { Collected, ActiveRental, CancellationRequested, Cancelled },
        [Collected] = new[] { ActiveRental },
        [ActiveRental] = new[] { ExtensionRequested, ReturnDue, Overdue, Returned, Disputed },
        [ExtensionRequested] = new[] { ActiveRental, ReturnDue, Overdue, Returned },
        [ReturnDue] = new[] { Returned, Overdue, ExtensionRequested },
        [Overdue] = new[] { Returned, Disputed },
        [Returned] = new[] { Completed, Disputed },
        [Disputed] = new[] { Completed, Returned },
        [CancellationRequested] = new[] { Cancelled, Confirmed, ReadyForPickup },
        [Cancelled] = new[] { RefundPending, Refunded },
        [Rejected] = new[] { RefundPending, Refunded },
        [Expired] = new[] { RefundPending, Refunded },
        [RefundPending] = new[] { Refunded },
        [Completed] = new[] { Disputed },
        [Refunded] = Array.Empty<string>(),
    };

    public static bool CanMove(string from, string to) => Next.TryGetValue(from, out var n) && n.Contains(to);
    public static IReadOnlyList<string> NextOf(string from) => Next.TryGetValue(from, out var n) ? n : Array.Empty<string>();

    /// <summary>Statuses that hold the item (block the calendar).</summary>
    public static readonly string[] Holding = { PendingOwnerApproval, Confirmed, ReadyForPickup, Collected, ActiveRental, ExtensionRequested, ReturnDue, Overdue, CancellationRequested };
    public static bool IsCancellable(string s) => s is PendingOwnerApproval or Confirmed or ReadyForPickup or CancellationRequested;
    public static bool IsInProgress(string s) => s is ActiveRental or ExtensionRequested or ReturnDue or Overdue;
}

public sealed record PriceInput(decimal Daily, decimal? Weekly, decimal? Monthly, decimal? Discount3, decimal? Discount7, decimal? Discount28, decimal Deposit,
    IReadOnlyList<(string Name, decimal Amount, bool PerDay)> Charges);

public sealed record PriceRules(decimal ServiceFee, decimal VatRate, bool AllowDiscounts, decimal MaxDiscount, decimal CommissionRate);

public sealed record Promo(string Code, bool IsPercent, decimal Value, decimal? MinAmount, int? MinDays);

public sealed record Quote(int Days, string Basis, decimal Rental, decimal Discount, string? DiscountLabel, decimal Fees, decimal ServiceFee, decimal VatRate, decimal Vat,
    decimal Total, decimal Deposit, decimal PayNow, decimal CommissionRate, decimal CommissionBase, decimal Commission, decimal OwnerEarning, IReadOnlyList<(string Name, decimal Amount)> FeeLines)
{
    /// <summary>Non-fatal note shown with the quote, e.g. a valid promo code that wasn't applied because the
    /// rental is below its minimum spend or length. Null when there is nothing to say.</summary>
    public string? PromoNote { get; init; }
}

/// <summary>Pure money rules. All amounts are AED rounded half away from zero to 2 decimals.</summary>
public static class Pricing
{
    public static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Whole rental days, rounded up (24-hour periods). Minimum 1.</summary>
    public static int Days(DateTime startUtc, DateTime endUtc)
    {
        if (endUtc <= startUtc) throw new ArgumentException("End must be after start.");
        return Math.Max(1, (int)Math.Ceiling((endUtc - startUtc).TotalHours / 24.0 - 1e-9));
    }

    /// <summary>Cheapest combination of monthly (30 days), weekly (7 days) and daily prices. Partial blocks are capped at the next unit's price.</summary>
    public static (decimal Amount, string Basis) Rental(int days, decimal daily, decimal? weekly, decimal? monthly)
    {
        decimal total = 0; var parts = new List<string>(); var rest = days;
        if (monthly is > 0 && rest >= 30) { var m = rest / 30; total += m * monthly.Value; rest -= m * 30; parts.Add(m == 1 ? "1 month" : $"{m} months"); }
        if (weekly is > 0 && rest >= 7) { var w = rest / 7; total += w * weekly.Value; rest -= w * 7; parts.Add(w == 1 ? "1 week" : $"{w} weeks"); }
        if (rest > 0)
        {
            var dayCost = rest * daily;
            if (weekly is > 0 && dayCost > weekly.Value) { total += weekly.Value; parts.Add("1 week"); }
            else { total += dayCost; parts.Add(rest == 1 ? "1 day" : $"{rest} days"); }
        }
        var months = (days + 29) / 30;
        if (monthly is > 0 && total > monthly.Value * months) { total = monthly.Value * months; parts = new() { months == 1 ? "1 month" : $"{months} months" }; }
        return (R(total), string.Join(" + ", parts));
    }

    public static Quote Calculate(DateTime startUtc, DateTime endUtc, PriceInput p, PriceRules rules, Promo? promo, bool memberOwned)
    {
        var days = Days(startUtc, endUtc);
        var (rental, basis) = Rental(days, p.Daily, p.Weekly, p.Monthly);

        decimal pct = 0; string? label = null;
        if (rules.AllowDiscounts)
        {
            if (days >= 28 && p.Discount28 is > 0) { pct = p.Discount28.Value; label = "28+ day discount"; }
            else if (days >= 7 && p.Discount7 is > 0) { pct = p.Discount7.Value; label = "7+ day discount"; }
            else if (days >= 3 && p.Discount3 is > 0) { pct = p.Discount3.Value; label = "3+ day discount"; }
            pct = Math.Min(pct, rules.MaxDiscount);
        }
        var discount = R(rental * pct / 100m);
        if (promo is not null && (promo.MinDays is null || days >= promo.MinDays) && (promo.MinAmount is null || rental >= promo.MinAmount))
        {
            var promoAmount = promo.IsPercent ? R((rental - discount) * promo.Value / 100m) : promo.Value;
            discount += promoAmount;
            label = label is null ? "Promo " + promo.Code : label + " + promo " + promo.Code;
        }
        discount = Math.Min(discount, rental);

        var feeLines = p.Charges.Select(c => (c.Name, R(c.PerDay ? c.Amount * days : c.Amount))).ToList();
        var fees = feeLines.Sum(f => f.Item2);
        var serviceFee = R(rules.ServiceFee);
        var taxable = rental - discount + fees + serviceFee;
        var vat = R(taxable * rules.VatRate / 100m);
        var total = taxable + vat;

        var commissionBase = rental - discount + fees;
        var rate = memberOwned ? rules.CommissionRate : 0m;
        var commission = memberOwned ? R(commissionBase * rate / 100m) : 0m;
        var ownerEarning = memberOwned ? commissionBase - commission : 0m;
        return new Quote(days, basis, rental, discount, label, fees, serviceFee, rules.VatRate, vat, total, R(p.Deposit), total + R(p.Deposit), rate, commissionBase, commission, ownerEarning, feeLines);
    }

    public sealed record RefundSplit(decimal Rent, decimal Vat, decimal Fee, decimal Total, string Rule);

    /// <summary>
    /// Customer cancellation refund. Full refund (optionally including service fee) when cancelled at least freeHours before pickup;
    /// partialPercent of rental + fees (and proportional VAT) when later but before pickup; nothing after pickup time.
    /// Owner or admin cancellations always refund in full. Deposits are refunded separately and always in full on cancellation.
    /// </summary>
    public static RefundSplit CancellationRefund(decimal rentalNet, decimal fees, decimal serviceFee, decimal vatRate, double hoursBeforePickup,
        int freeHours, decimal partialPercent, bool refundServiceFee, bool byOwnerOrAdmin)
    {
        var rent = rentalNet + fees;
        if (byOwnerOrAdmin || hoursBeforePickup >= freeHours)
        {
            var fee = byOwnerOrAdmin || refundServiceFee ? serviceFee : 0m;
            var vat = R((rent + fee) * vatRate / 100m);
            return new RefundSplit(rent, vat, fee, rent + vat + fee, byOwnerOrAdmin ? "Full refund (cancelled by owner or Rently)" : $"Full refund (cancelled {freeHours}+ hours before pickup)");
        }
        if (hoursBeforePickup > 0)
        {
            var part = R(rent * partialPercent / 100m);
            var vat = R(part * vatRate / 100m);
            return new RefundSplit(part, vat, 0m, part + vat, $"{partialPercent:0.##}% of rental (cancelled less than {freeHours} hours before pickup)");
        }
        return new RefundSplit(0, 0, 0, 0, "No refund after the pickup time");
    }

    /// <summary>Late fee: nothing within the grace period, then the hourly fee per started hour, capped per started day.</summary>
    public static decimal LateFee(DateTime dueUtc, DateTime returnedUtc, int graceMinutes, decimal hourly, decimal dailyCap)
    {
        var late = returnedUtc - dueUtc;
        if (late.TotalMinutes <= graceMinutes || hourly <= 0) return 0m;
        var hours = (int)Math.Ceiling(late.TotalHours);
        var fullDays = hours / 24;
        var remHours = hours % 24;
        var cap = dailyCap > 0 ? dailyCap : decimal.MaxValue;
        return R(fullDays * Math.Min(24 * hourly, cap) + Math.Min(remHours * hourly, cap));
    }

    /// <summary>True when [aStart,aEnd) and [bStart,bEnd) overlap. Touching ranges do not overlap.</summary>
    public static bool Overlaps(DateTime aStart, DateTime aEnd, DateTime bStart, DateTime bEnd) => aStart < bEnd && bStart < aEnd;

    /// <summary>Converts AED to fils for Stripe.</summary>
    public static long ToMinorUnits(decimal amount) => (long)Math.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);
    /// <summary>Minor units for a currency with <paramref name="decimals"/> decimal places (e.g. 3 for KWD/BHD/OMR, 0 for JPY).</summary>
    public static long ToMinorUnits(decimal amount, int decimals) => (long)Math.Round(amount * (decimal)Math.Pow(10, Math.Clamp(decimals, 0, 4)), 0, MidpointRounding.AwayFromZero);
}
