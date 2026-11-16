using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;
using Xunit;

namespace Rently.IntegrationTests;

/// <summary>
/// End-to-end tests against a real SQL Server database (schema + seed applied). Each test creates its own
/// uniquely named users and listings, so the tests can run repeatedly against the same test database.
/// NEVER point RENTLY_TEST_CONNECTION at a production database.
/// </summary>
public sealed class Fixture : IAsyncLifetime
{
    public ServiceProvider Services { get; private set; } = null!;
    public IDb Db => Services.GetRequiredService<IDb>();

    public async Task InitializeAsync()
    {
        var cs = Environment.GetEnvironmentVariable("RENTLY_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(cs))
            throw new InvalidOperationException("Set the RENTLY_TEST_CONNECTION environment variable to a TEST database created with the scripts in /Database.");
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Rently"] = cs,
            ["Rently:PublicBaseUrl"] = "https://localhost:5001",
            ["Rently:UploadsPath"] = Path.Combine(Path.GetTempPath(), "rently-test-uploads"),
        }).Build();
        var s = new ServiceCollection();
        s.AddSingleton<IConfiguration>(cfg);
        s.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        s.AddMemoryCache();
        s.AddDataProtection().UseEphemeralDataProtectionProvider();
        s.AddHttpClient("stripe", c => c.BaseAddress = new Uri("https://api.stripe.com/"));
        s.AddHttpClient("sms");
        s.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        s.AddSingleton<IDb, Db>();
        s.AddSingleton<IListService, ListService>();
        s.AddSingleton<ISecretProtector, SecretProtector>();
        s.AddSingleton<ISettingsService, SettingsService>();
        s.AddSingleton<IPermissionService, PermissionService>();
        s.AddSingleton<IEmailSender, SmtpEmailSender>();
        s.AddSingleton<ISmsSender, HttpSmsSender>();
        s.AddScoped<IAuditService, AuditService>();
        s.AddScoped<INotificationService, NotificationService>();
        s.AddScoped<IFinanceService, FinanceService>();
        s.AddScoped<IBookingService, BookingService>();
        s.AddScoped<IPaymentService, PaymentService>();
        s.AddScoped<IAuthService, AuthService>();
        s.AddScoped<ICommunityService, CommunityService>();
        Services = s.BuildServiceProvider();
        await Services.GetRequiredService<ISettingsService>().EnsureDefaultsAsync();
        // Tests use Sandbox payments and don't require ID or email verification to book.
        await Db.ExecuteAsync(@"UPDATE dbo.SystemSettings SET Value = CASE [Key] WHEN N'payment.mode' THEN N'Sandbox' WHEN N'reg.requireIdForBooking' THEN N'false'
                                WHEN N'reg.requireEmailVerification' THEN N'false' WHEN N'booking.minNoticeHours' THEN N'0' ELSE Value END
                                WHERE [Key] IN (N'payment.mode', N'reg.requireIdForBooking', N'reg.requireEmailVerification', N'booking.minNoticeHours')");
        await Services.GetRequiredService<ISettingsService>().LoadAsync();
    }

    public Task DisposeAsync() { Services.Dispose(); return Task.CompletedTask; }

    public async Task<int> CreateUserAsync(string name, bool member = false)
    {
        var email = $"it-{Guid.NewGuid():N}@example.test";
        var id = await Db.ScalarAsync<int>(@"INSERT INTO dbo.Users (Email, EmailNormalized, PasswordHash, FullName, Mobile, Country, Status, EmailVerified, IdentityVerified, IsMember)
                                             OUTPUT INSERTED.UserId VALUES (@email, @email, N'x', @name, N'+971500000000', N'United Arab Emirates', N'Active', 1, 1, @member)", new { email, name, member });
        if (member)
            await Db.ExecuteAsync("INSERT INTO dbo.MemberProfiles (UserId, DisplayName, PublicArea, Emirate) VALUES (@id, @name, N'Al Barsha', N'Dubai')", new { id, name });
        return id;
    }

    public async Task<int> CreateListingAsync(int ownerId, decimal daily = 100, decimal deposit = 500)
    {
        var loc = await Db.ScalarAsync<int>(@"INSERT INTO dbo.MemberLocations (UserId, Name, Address, PublicArea, Emirate, IsDefault) OUTPUT INSERTED.MemberLocationId
                                              VALUES (@ownerId, N'Home', N'Villa 1, Street 2', N'Al Barsha', N'Dubai', 1)", new { ownerId });
        var cat = await Db.ScalarAsync<int>("SELECT TOP 1 CategoryId FROM dbo.Categories ORDER BY CategoryId");
        return await Db.ScalarAsync<int>(@"INSERT INTO dbo.Listings (OwnerType, OwnerUserId, MemberLocationId, CategoryId, Name, Description, Condition, DailyPrice, Deposit, MinDays, MaxDays,
                                           MinNoticeHours, PickupFrom, PickupTo, ReturnFrom, ReturnTo, PublicArea, Emirate, Status, InstantBooking, PublishedUtc)
                                           OUTPUT INSERTED.ListingId VALUES ('M', @ownerId, @loc, @cat, N'Integration test camera', N'A test listing used by automated integration tests only.', N'Excellent',
                                           @daily, @deposit, 1, 30, 0, '00:00', '23:59', '00:00', '23:59', N'Al Barsha', N'Dubai', N'Published', 1, SYSUTCDATETIME())",
            new { ownerId, loc, cat, daily, deposit });
    }

    public BookingRequest Request(int listingId, int startDaysFromNow, int days)
    {
        var fmt = new Fmt(Services.GetRequiredService<ISettingsService>());
        var start = fmt.Local(DateTime.UtcNow.Date.AddDays(startDaysFromNow).AddHours(6));
        return new BookingRequest { ListingId = listingId, StartLocal = start, EndLocal = start.AddDays(days), IdempotencyKey = Guid.NewGuid().ToString("N"), AcceptTerms = true };
    }
}

public sealed class BookingFlowTests : IClassFixture<Fixture>
{
    private readonly Fixture _f;
    public BookingFlowTests(Fixture f) { _f = f; }

    [Fact]
    public async Task Reservation_holds_dates_and_a_second_overlapping_booking_is_refused()
    {
        var owner = await _f.CreateUserAsync("Owner One", member: true);
        var r1 = await _f.CreateUserAsync("Renter One");
        var r2 = await _f.CreateUserAsync("Renter Two");
        var listing = await _f.CreateListingAsync(owner);
        using var scope = _f.Services.CreateScope();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingService>();
        var first = await bookings.CreateReservationAsync(r1, _f.Request(listing, 5, 2));
        Assert.True(first > 0);
        await Assert.ThrowsAsync<BusinessException>(() => bookings.CreateReservationAsync(r2, _f.Request(listing, 6, 2)));
    }

    [Fact]
    public async Task Concurrent_checkouts_for_the_same_dates_confirm_only_one()
    {
        var owner = await _f.CreateUserAsync("Owner Two", member: true);
        var listing = await _f.CreateListingAsync(owner);
        var renters = new List<int>();
        for (var i = 0; i < 6; i++) renters.Add(await _f.CreateUserAsync("Racer " + i));
        var tasks = renters.Select(async r =>
        {
            using var scope = _f.Services.CreateScope();
            try { await scope.ServiceProvider.GetRequiredService<IBookingService>().CreateReservationAsync(r, _f.Request(listing, 10, 3)); return true; }
            catch (BusinessException) { return false; }
        });
        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(x => x));
    }

    [Fact]
    public async Task Same_idempotency_key_returns_the_same_booking()
    {
        var owner = await _f.CreateUserAsync("Owner Three", member: true);
        var renter = await _f.CreateUserAsync("Renter Three");
        var listing = await _f.CreateListingAsync(owner);
        using var scope = _f.Services.CreateScope();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingService>();
        var req = _f.Request(listing, 15, 1);
        var a = await bookings.CreateReservationAsync(renter, req);
        var b = await bookings.CreateReservationAsync(renter, req);
        Assert.Equal(a, b);
    }

    [Fact]
    public async Task Sandbox_payment_confirms_booking_records_5_percent_commission_earning_and_held_deposit()
    {
        var owner = await _f.CreateUserAsync("Owner Four", member: true);
        var renter = await _f.CreateUserAsync("Renter Four");
        var listing = await _f.CreateListingAsync(owner, daily: 200, deposit: 1000);
        using var scope = _f.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var id = await sp.GetRequiredService<IBookingService>().CreateReservationAsync(renter, _f.Request(listing, 20, 2));
        var start = await sp.GetRequiredService<IPaymentService>().StartBookingCheckoutAsync(id, renter);
        Assert.True(start.Sandbox);
        await sp.GetRequiredService<IPaymentService>().SandboxCompleteAsync(start.PaymentRef, renter, success: true);

        var b = (await _f.Db.QuerySingleAsync("SELECT * FROM dbo.Bookings WHERE BookingId = @id", new { id }))!;
        Assert.Equal("Confirmed", b.Str("Status"));
        Assert.Equal(400m, b.Dec("CommissionBase"));
        Assert.Equal(20m, b.Dec("CommissionAmount"));
        Assert.Equal(380m, b.Dec("MemberEarningAmount"));
        var commission = await _f.Db.ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.CommissionTransactions WHERE BookingId = @id", new { id });
        Assert.Equal(20m, commission);
        var earning = (await _f.Db.QuerySingleAsync("SELECT NetAmount, Status FROM dbo.MemberEarnings WHERE BookingId = @id", new { id }))!;
        Assert.Equal(380m, earning.Dec("NetAmount"));
        Assert.Equal("Pending", earning.Str("Status"));
        var dep = (await _f.Db.QuerySingleAsync("SELECT Amount, Status FROM dbo.SecurityDeposits WHERE BookingId = @id", new { id }))!;
        Assert.Equal(1000m, dep.Dec("Amount"));
        Assert.Equal("Held", dep.Str("Status"));
        var payment = (await _f.Db.QuerySingleAsync("SELECT Provider, Mode, Amount FROM dbo.Payments WHERE BookingId = @id", new { id }))!;
        Assert.Equal("Sandbox", payment.Str("Provider"));
        Assert.Equal(b.Dec("TotalAmount") + 1000m, payment.Dec("Amount"));
    }

    [Fact]
    public async Task Owner_cancellation_refunds_everything_and_reverses_commission()
    {
        var owner = await _f.CreateUserAsync("Owner Five", member: true);
        var renter = await _f.CreateUserAsync("Renter Five");
        var listing = await _f.CreateListingAsync(owner, daily: 100, deposit: 300);
        using var scope = _f.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var id = await sp.GetRequiredService<IBookingService>().CreateReservationAsync(renter, _f.Request(listing, 25, 2));
        var start = await sp.GetRequiredService<IPaymentService>().StartBookingCheckoutAsync(id, renter);
        await sp.GetRequiredService<IPaymentService>().SandboxCompleteAsync(start.PaymentRef, renter, true);
        await sp.GetRequiredService<IBookingService>().CancelAsync(id, Actor.Staff(1, "Test"), "Item damaged before rental", byOwnerOrAdmin: true);

        var total = await _f.Db.ScalarAsync<decimal>("SELECT TotalAmount FROM dbo.Bookings WHERE BookingId = @id", new { id });
        var refunds = await _f.Db.QueryAsync("SELECT Kind, Amount FROM dbo.Refunds WHERE BookingId = @id", new { id });
        Assert.Equal(total, refunds.Where(r => r.Str("Kind") == "Rental").Sum(r => r.Dec("Amount")));
        Assert.Equal(300m, refunds.Where(r => r.Str("Kind") == "Deposit").Sum(r => r.Dec("Amount")));
        Assert.Equal(0m, await _f.Db.ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.CommissionTransactions WHERE BookingId = @id", new { id }));
        Assert.Equal("Cancelled", await _f.Db.ScalarAsync<string>("SELECT Status FROM dbo.MemberEarnings WHERE BookingId = @id", new { id }));

        // Sandbox refunds are processed by the background job
        await sp.GetRequiredService<IPaymentService>().ProcessPendingRefundsAsync(CancellationToken.None);
        Assert.Equal(0, await _f.Db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Refunds WHERE BookingId = @id AND Status <> N'Completed'", new { id }));
    }

    [Fact]
    public async Task Payment_arriving_after_the_renter_cancelled_is_refunded_in_full()
    {
        var owner = await _f.CreateUserAsync("Owner Six", member: true);
        var renter = await _f.CreateUserAsync("Renter Six");
        var listing = await _f.CreateListingAsync(owner, daily: 150, deposit: 400);
        using var scope = _f.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var bookings = sp.GetRequiredService<IBookingService>();
        var payments = sp.GetRequiredService<IPaymentService>();
        var id = await bookings.CreateReservationAsync(renter, _f.Request(listing, 30, 2));
        var start = await payments.StartBookingCheckoutAsync(id, renter);

        // Renter cancels in one tab while the payment page is still open in another, then completes the payment.
        await bookings.CancelAsync(id, Actor.User(renter, "Renter Six"), "Changed my plans", false, restrictToRenter: renter);
        await payments.SandboxCompleteAsync(start.PaymentRef, renter, success: true);

        var b = (await _f.Db.QuerySingleAsync("SELECT Status, PaymentStatus FROM dbo.Bookings WHERE BookingId = @id", new { id }))!;
        Assert.Equal("Cancelled", b.Str("Status"));
        Assert.Equal("Refund pending", b.Str("PaymentStatus"));
        var paid = await _f.Db.ScalarAsync<decimal>("SELECT Amount FROM dbo.Payments WHERE BookingId = @id AND Status = N'Successful'", new { id });
        Assert.Equal(paid, await _f.Db.ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.Refunds WHERE BookingId = @id", new { id }));
        // No commission, earning or deposit was recorded for money that wasn't kept.
        Assert.Equal(0, await _f.Db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.CommissionTransactions WHERE BookingId = @id", new { id }));
        Assert.Equal(0, await _f.Db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.SecurityDeposits WHERE BookingId = @id", new { id }));

        await payments.ProcessPendingRefundsAsync(CancellationToken.None);
        await sp.GetRequiredService<IFinanceService>().ProcessDueAsync(CancellationToken.None);
        Assert.Equal("Refunded", await _f.Db.ScalarAsync<string>("SELECT Status FROM dbo.Bookings WHERE BookingId = @id", new { id }));
    }

    [Fact]
    public async Task Simultaneous_claims_on_one_booking_open_only_one_dispute()
    {
        var owner = await _f.CreateUserAsync("Owner Seven", member: true);
        var renter = await _f.CreateUserAsync("Renter Seven");
        var listing = await _f.CreateListingAsync(owner);
        int id;
        using (var scope = _f.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            id = await sp.GetRequiredService<IBookingService>().CreateReservationAsync(renter, _f.Request(listing, 35, 2));
            var start = await sp.GetRequiredService<IPaymentService>().StartBookingCheckoutAsync(id, renter);
            await sp.GetRequiredService<IPaymentService>().SandboxCompleteAsync(start.PaymentRef, renter, true);
        }
        await _f.Db.ExecuteAsync("UPDATE dbo.Bookings SET Status = N'Active Rental' WHERE BookingId = @id", new { id });

        var tasks = Enumerable.Range(0, 5).Select(async i =>
        {
            using var scope = _f.Services.CreateScope();
            var sp = scope.ServiceProvider;
            // OpenAsync never touches file storage when no files are attached.
            var disputes = new DisputeService(sp.GetRequiredService<IDb>(), sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<IAuditService>(),
                sp.GetRequiredService<INotificationService>(), sp.GetRequiredService<IFinanceService>(), null!);
            try { await disputes.OpenAsync(id, "Owner", owner, "Owner Seven", "Damage", 100m, "The lens was scratched when it came back " + i, null); return true; }
            catch (BusinessException) { return false; }
        });
        var results = await Task.WhenAll(tasks);
        Assert.Equal(1, results.Count(x => x));
        Assert.Equal(1, await _f.Db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.Disputes WHERE BookingId = @id", new { id }));
    }

    [Fact]
    public async Task Audit_log_is_append_only()
    {
        await _f.Db.ExecuteAsync("INSERT INTO dbo.AuditLogs (ActorType, ActorName, Action, Module) VALUES (N'System', N'Test', N'Integration test entry', N'Tests')");
        await Assert.ThrowsAnyAsync<Exception>(() => _f.Db.ExecuteAsync("DELETE FROM dbo.AuditLogs WHERE Module = N'Tests'"));
        await Assert.ThrowsAnyAsync<Exception>(() => _f.Db.ExecuteAsync("UPDATE dbo.AuditLogs SET Action = N'x' WHERE Module = N'Tests'"));
    }

    [Fact]
    public async Task Settings_are_seeded_with_defaults_and_commission_is_5_percent()
    {
        var s = _f.Services.GetRequiredService<ISettingsService>();
        Assert.Equal(5m, s.CurrentCommissionRate());
        Assert.Equal(5m, s.GetDec(SettingKeys.VatRate));
        Assert.Equal(SettingsCatalog.AllFields().Count(), await _f.Db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.SystemSettings"));
    }
}
