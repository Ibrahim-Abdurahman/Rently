using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;

namespace Rently.Services;

/// <summary>
/// Runs every minute: releases expired checkout holds, expires unanswered owner requests, marks return-due and overdue
/// rentals, settles deposits after the claim window, completes bookings, makes earnings available, sends reminders,
/// sends queued refunds to the gateway and delivers queued email/SMS. Each step is independent; one failure doesn't stop the others.
/// </summary>
public sealed class BackgroundJobs : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BackgroundJobs> _log;
    public BackgroundJobs(IServiceScopeFactory scopes, ILogger<BackgroundJobs> log) { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(15), ct);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            using var scope = _scopes.CreateScope();
            var sp = scope.ServiceProvider;
            bool ready;
            try { ready = await sp.GetRequiredService<ISettingsService>().IsInitializedAsync(); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "Background jobs waiting for the database"); ready = false; }
            if (!ready) continue;
            await Step("reservations", () => sp.GetRequiredService<IBookingService>().ExpireReservationsAsync(ct));
            await Step("owner approvals", () => sp.GetRequiredService<IBookingService>().ExpireOwnerApprovalsAsync(ct));
            await Step("return statuses", () => sp.GetRequiredService<IBookingService>().UpdateReturnStatusesAsync(ct));
            await Step("finance", () => sp.GetRequiredService<IFinanceService>().ProcessDueAsync(ct));
            await Step("refunds", () => sp.GetRequiredService<IPaymentService>().ProcessPendingRefundsAsync(ct));
            await Step("reminders", () => RemindersAsync(sp, ct));
            await Step("notifications", () => sp.GetRequiredService<INotificationService>().DispatchPendingAsync(ct));
            await Step("housekeeping", () => HousekeepingAsync(sp, ct));
        }
        while (await timer.WaitForNextTickAsync(ct));
    }

    private async Task Step(string name, Func<Task<int>> work)
    {
        try
        {
            var n = await work();
            if (n > 0) _log.LogInformation("Background job {Job}: {Count} item(s)", name, n);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { _log.LogError(ex, "Background job {Job} failed", name); }
    }

    private static async Task<int> RemindersAsync(IServiceProvider sp, CancellationToken ct)
    {
        var db = sp.GetRequiredService<IDb>();
        var s = sp.GetRequiredService<ISettingsService>();
        var notify = sp.GetRequiredService<INotificationService>();
        var fmt = sp.GetRequiredService<Fmt>();
        var sent = 0;
        var pickups = await db.QueryAsync(@"SELECT b.BookingId, b.BookingRef, b.RenterUserId, b.OwnerUserId, b.StartUtc, l.Name FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
            WHERE b.Status IN (N'Confirmed', N'Ready for Pickup') AND b.StartUtc BETWEEN SYSUTCDATETIME() AND DATEADD(HOUR, @h, SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM dbo.ReminderLog r WHERE r.BookingId = b.BookingId AND r.Reminder = N'pickup')", new { h = s.GetInt(SettingKeys.PickupReminderHours, 24) }, null, ct);
        foreach (var b in pickups)
        {
            var data = new Dictionary<string, string?> { ["booking_ref"] = b.Str("BookingRef"), ["item"] = b.Str("Name"), ["pickup"] = fmt.DateTime(b.Date("StartUtc")) };
            await db.InTransactionAsync(async tx =>
            {
                await db.ExecuteAsync("INSERT INTO dbo.ReminderLog (BookingId, Reminder) VALUES (@id, N'pickup')", new { id = b.Int("BookingId") }, tx);
                await notify.NotifyUserAsync(b.Int("RenterUserId"), "reminder.pickup", "Customer", data, $"/customer/bookings/{b.Int("BookingId")}", tx);
                if (b.IntOrNull("OwnerUserId") is { } o) await notify.NotifyUserAsync(o, "reminder.pickup_owner", "Member", data, $"/member/bookings/{b.Int("BookingId")}", tx);
            }, System.Data.IsolationLevel.ReadCommitted, ct);
            sent++;
        }
        var returns = await db.QueryAsync(@"SELECT b.BookingId, b.BookingRef, b.RenterUserId, b.EndUtc, l.Name FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
            WHERE b.Status IN (N'Active Rental', N'Return Due') AND b.EndUtc BETWEEN SYSUTCDATETIME() AND DATEADD(HOUR, @h, SYSUTCDATETIME())
            AND NOT EXISTS (SELECT 1 FROM dbo.ReminderLog r WHERE r.BookingId = b.BookingId AND r.Reminder = N'return')", new { h = s.GetInt(SettingKeys.ReturnReminderHours, 6) }, null, ct);
        foreach (var b in returns)
        {
            await db.InTransactionAsync(async tx =>
            {
                await db.ExecuteAsync("INSERT INTO dbo.ReminderLog (BookingId, Reminder) VALUES (@id, N'return')", new { id = b.Int("BookingId") }, tx);
                await notify.NotifyUserAsync(b.Int("RenterUserId"), "reminder.return", "Customer",
                    new Dictionary<string, string?> { ["booking_ref"] = b.Str("BookingRef"), ["item"] = b.Str("Name"), ["return"] = fmt.DateTime(b.Date("EndUtc")) }, $"/customer/bookings/{b.Int("BookingId")}", tx);
            }, System.Data.IsolationLevel.ReadCommitted, ct);
            sent++;
        }
        return sent;
    }

    private static async Task<int> HousekeepingAsync(IServiceProvider sp, CancellationToken ct)
    {
        var db = sp.GetRequiredService<IDb>();
        var n = await db.ExecuteAsync("DELETE FROM dbo.UserTokens WHERE ExpiresUtc < DATEADD(DAY, -7, SYSUTCDATETIME())", null, null, ct);
        n += await db.ExecuteAsync("UPDATE dbo.UserSessions SET RevokedUtc = SYSUTCDATETIME(), RevokeReason = N'expired' WHERE RevokedUtc IS NULL AND ExpiresUtc < SYSUTCDATETIME()", null, null, ct);
        n += await db.ExecuteAsync("DELETE FROM dbo.LoginAttempts WHERE CreatedUtc < DATEADD(DAY, -90, SYSUTCDATETIME())", null, null, ct);
        // Publish scheduled CMS pages and hide expired featured placements.
        n += await db.ExecuteAsync("UPDATE dbo.WebsitePages SET Status = N'Published' WHERE Status = N'Scheduled' AND PublishAtUtc <= SYSUTCDATETIME()", null, null, ct);
        return n;
    }
}

/// <summary>Start-up: loads settings, inserts any missing default settings, and prepares first-run setup.</summary>
public sealed class StartupTasks : IHostedService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<StartupTasks> _log;
    private readonly IWebHostEnvironment _env;
    public StartupTasks(IServiceProvider sp, ILogger<StartupTasks> log, IWebHostEnvironment env) { _sp = sp; _log = log; _env = env; }

    public static string SetupTokenPath(IWebHostEnvironment env) => Path.Combine(env.ContentRootPath, "App_Data", "setup-token.txt");

    public async Task StartAsync(CancellationToken ct)
    {
        var settings = _sp.GetRequiredService<ISettingsService>();
        var db = _sp.GetRequiredService<IDb>();
        try
        {
            var version = await db.ScalarAsync<int?>("SELECT MAX(Version) FROM dbo.SchemaVersions", null, null, ct);
            _log.LogInformation("Database schema version {Version}", version);
            await settings.EnsureDefaultsAsync(ct);
            await _sp.GetRequiredService<ICurrencyService>().LoadAsync(ct);
            if (!await settings.IsInitializedAsync())
            {
                var path = SetupTokenPath(_env);
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await File.WriteAllTextAsync(path, Tokens.NewToken()[..24], ct);
                }
                _log.LogWarning("Rently is not set up yet. Open /setup and enter the setup code from {Path}", path);
            }
        }
        catch (DatabaseUnavailableException ex)
        {
            _log.LogError(ex, "Cannot reach SQL Server at start-up. Check ConnectionStrings:Rently and that Database/CreateDatabase.sql has been run.");
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            _log.LogError(ex, "The database is reachable but the Rently schema is missing or out of date. Run the scripts in Database/ (see DATABASE-SETUP.md).");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
