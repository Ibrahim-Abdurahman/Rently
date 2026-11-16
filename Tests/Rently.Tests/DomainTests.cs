using Rently.Services;
using Xunit;

namespace Rently.Tests;

public class PricingTests
{
    private static readonly DateTime T0 = new(2026, 11, 10, 6, 0, 0, DateTimeKind.Utc);
    private static PriceInput Item(decimal daily = 100, decimal? weekly = null, decimal? monthly = null, decimal deposit = 500, decimal? d3 = null, decimal? d7 = null, decimal? d28 = null) =>
        new(daily, weekly, monthly, d3, d7, d28, deposit, Array.Empty<(string, decimal, bool)>());
    private static PriceRules Rules(decimal commission = 5) => new(ServiceFee: 15, VatRate: 5, AllowDiscounts: true, MaxDiscount: 40, CommissionRate: commission);

    [Theory]
    [InlineData(24, 1)]
    [InlineData(1, 1)]
    [InlineData(25, 2)]
    [InlineData(48, 2)]
    [InlineData(72, 3)]
    public void Days_round_up_to_started_24h_periods(int hours, int expected) => Assert.Equal(expected, Pricing.Days(T0, T0.AddHours(hours)));

    [Fact]
    public void Days_rejects_end_before_start() => Assert.Throws<ArgumentException>(() => Pricing.Days(T0, T0.AddHours(-1)));

    [Fact]
    public void Rental_uses_weekly_and_daily_blocks()
    {
        var (amount, basis) = Pricing.Rental(9, 100, 500, null);
        Assert.Equal(700m, amount); // 1 week (500) + 2 days (200)
        Assert.Equal("1 week + 2 days", basis);
    }

    [Fact]
    public void Rental_caps_partial_week_at_weekly_price()
    {
        var (amount, _) = Pricing.Rental(6, 100, 500, null);
        Assert.Equal(500m, amount); // 6 days would be 600 but the week costs 500
    }

    [Fact]
    public void Rental_uses_monthly_price_for_30_days()
    {
        var (amount, basis) = Pricing.Rental(30, 100, 500, 1500);
        Assert.Equal(1500m, amount);
        Assert.Equal("1 month", basis);
    }

    [Fact]
    public void Quote_member_owned_has_5_percent_commission_on_net_rental_and_deposit_separate()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(2), Item(), Rules(), null, memberOwned: true);
        Assert.Equal(2, q.Days);
        Assert.Equal(200m, q.Rental);
        Assert.Equal(15m, q.ServiceFee);
        Assert.Equal(10.75m, q.Vat);          // 5% of (200 + 15)
        Assert.Equal(225.75m, q.Total);
        Assert.Equal(500m, q.Deposit);
        Assert.Equal(725.75m, q.PayNow);       // total + deposit
        Assert.Equal(200m, q.CommissionBase);  // excludes service fee, VAT and deposit
        Assert.Equal(10m, q.Commission);       // 5% of 200
        Assert.Equal(190m, q.OwnerEarning);
    }

    [Fact]
    public void Quote_rently_owned_has_no_member_commission()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(2), Item(), Rules(), null, memberOwned: false);
        Assert.Equal(0m, q.Commission);
        Assert.Equal(0m, q.OwnerEarning);
        Assert.Equal(0m, q.CommissionRate);
    }

    [Fact]
    public void Quote_applies_long_rental_discount_capped_by_settings()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(7), Item(daily: 100, d7: 60), Rules(), null, true);
        Assert.Equal(700m, q.Rental);
        Assert.Equal(280m, q.Discount); // capped at 40%
        Assert.Equal(420m, q.CommissionBase);
        Assert.Equal(21m, q.Commission);
    }

    [Fact]
    public void Quote_applies_percent_promo_after_listing_discount()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(3), Item(daily: 100, d3: 10), Rules(), new Promo("WELCOME", true, 10, null, null), true);
        Assert.Equal(300m, q.Rental);
        Assert.Equal(57m, q.Discount); // 30 + 10% of 270
    }

    [Fact]
    public void Quote_ignores_promo_below_minimum_days()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(1), Item(), Rules(), new Promo("LONG", false, 50, null, 5), true);
        Assert.Equal(0m, q.Discount);
    }

    [Fact]
    public void Quote_discount_never_exceeds_rental()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(1), Item(daily: 20), Rules(), new Promo("BIG", false, 100, null, null), true);
        Assert.Equal(20m, q.Discount);
        Assert.Equal(0m, q.Commission);
    }

    [Fact]
    public void Quote_per_day_charges_scale_with_days_and_are_commissioned()
    {
        var item = new PriceInput(100, null, null, null, null, null, 0, new[] { ("Delivery", 50m, false), ("Cleaning", 10m, true) });
        var q = Pricing.Calculate(T0, T0.AddDays(3), item, Rules(), null, true);
        Assert.Equal(80m, q.Fees); // 50 + 3 × 10
        Assert.Equal(380m, q.CommissionBase);
        Assert.Equal(19m, q.Commission);
    }

    [Fact]
    public void Quote_uses_rate_passed_in_so_rate_changes_only_affect_new_bookings()
    {
        var q = Pricing.Calculate(T0, T0.AddDays(2), Item(), Rules(commission: 7.5m), null, true);
        Assert.Equal(7.5m, q.CommissionRate);
        Assert.Equal(15m, q.Commission);
    }

    [Fact]
    public void Full_refund_when_cancelled_before_free_window()
    {
        var r = Pricing.CancellationRefund(200, 0, 15, 5, hoursBeforePickup: 72, freeHours: 48, partialPercent: 50, refundServiceFee: true, byOwnerOrAdmin: false);
        Assert.Equal(200m, r.Rent);
        Assert.Equal(15m, r.Fee);
        Assert.Equal(10.75m, r.Vat);
        Assert.Equal(225.75m, r.Total);
    }

    [Fact]
    public void Partial_refund_inside_window_excludes_service_fee()
    {
        var r = Pricing.CancellationRefund(200, 0, 15, 5, 10, 48, 50, true, false);
        Assert.Equal(100m, r.Rent);
        Assert.Equal(0m, r.Fee);
        Assert.Equal(5m, r.Vat);
        Assert.Equal(105m, r.Total);
    }

    [Fact]
    public void No_refund_after_pickup_time()
    {
        var r = Pricing.CancellationRefund(200, 0, 15, 5, -1, 48, 50, true, false);
        Assert.Equal(0m, r.Total);
    }

    [Fact]
    public void Owner_or_admin_cancellation_is_always_full()
    {
        var r = Pricing.CancellationRefund(200, 30, 15, 5, -5, 48, 50, false, byOwnerOrAdmin: true);
        Assert.Equal(230m, r.Rent);
        Assert.Equal(15m, r.Fee);
        Assert.Equal(257.25m, r.Total);
    }

    [Fact]
    public void Late_fee_is_zero_inside_grace_period() => Assert.Equal(0m, Pricing.LateFee(T0, T0.AddMinutes(59), 60, 20, 150));

    [Fact]
    public void Late_fee_charges_started_hours() => Assert.Equal(40m, Pricing.LateFee(T0, T0.AddMinutes(90), 60, 20, 150));

    [Fact]
    public void Late_fee_is_capped_per_day() => Assert.Equal(150m + 40m, Pricing.LateFee(T0, T0.AddHours(25.5), 60, 20, 150));

    [Theory]
    [InlineData(0, 10, 5, 15, true)]
    [InlineData(0, 10, 10, 15, false)]
    [InlineData(5, 10, 0, 5, false)]
    [InlineData(0, 10, 2, 3, true)]
    public void Overlap_treats_ranges_as_half_open(int a1, int a2, int b1, int b2, bool expected) =>
        Assert.Equal(expected, Pricing.Overlaps(T0.AddHours(a1), T0.AddHours(a2), T0.AddHours(b1), T0.AddHours(b2)));

    [Theory]
    [InlineData("10.00", 1000)]
    [InlineData("10.005", 1001)]
    [InlineData("0.01", 1)]
    [InlineData("1234.56", 123456)]
    public void Stripe_amounts_are_in_fils(string aed, long fils) => Assert.Equal(fils, Pricing.ToMinorUnits(decimal.Parse(aed, System.Globalization.CultureInfo.InvariantCulture)));
}

public class BookingStatusTests
{
    [Theory]
    [InlineData("Pending Payment", "Confirmed", true)]
    [InlineData("Pending Payment", "Pending Owner Approval", true)]
    [InlineData("Pending Owner Approval", "Rejected", true)]
    [InlineData("Confirmed", "Active Rental", true)]
    [InlineData("Active Rental", "Returned", true)]
    [InlineData("Returned", "Completed", true)]
    [InlineData("Completed", "Confirmed", false)]
    [InlineData("Cancelled", "Confirmed", false)]
    [InlineData("Pending Payment", "Completed", false)]
    [InlineData("Refunded", "Cancelled", false)]
    [InlineData("Active Rental", "Cancelled", false)]
    public void Transitions_follow_the_state_machine(string from, string to, bool ok) => Assert.Equal(ok, BookingStatus.CanMove(from, to));

    [Fact]
    public void Every_status_has_a_transition_entry()
    {
        foreach (var s in BookingStatus.All) Assert.NotNull(BookingStatus.NextOf(s));
    }

    [Fact]
    public void Cancellable_only_before_pickup()
    {
        Assert.True(BookingStatus.IsCancellable("Confirmed"));
        Assert.False(BookingStatus.IsCancellable("Active Rental"));
        Assert.False(BookingStatus.IsCancellable("Completed"));
    }
}
