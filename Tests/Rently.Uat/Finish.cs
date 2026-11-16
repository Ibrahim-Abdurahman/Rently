namespace Uat;

/// <summary>Phase 5: every demo account gets the password Demo@2026 and no forced password change, then a data summary.</summary>
public static class Finish
{
    public static async Task Run()
    {
        Report.Area = "Demo data";
        var hash = BCrypt.Net.BCrypt.HashPassword(Data.Password, 12);
        var u = await Db.Exec("UPDATE dbo.Users SET PasswordHash = @hash, FailedLoginCount = 0, LockoutEndUtc = NULL, SecurityStamp = NEWID() WHERE EmailNormalized LIKE N'%@rently.test'", new { hash });
        var s = await Db.Exec("UPDATE dbo.StaffAccounts SET PasswordHash = @hash, MustChangePassword = 0, PasswordChangedUtc = SYSUTCDATETIME(), FailedLoginCount = 0, LockoutEndUtc = NULL, SecurityStamp = NEWID() WHERE EmailNormalized LIKE N'%@rently.test'", new { hash });
        Report.Info("Passwords reset to Demo@2026", $"{u} users, {s} staff");
        foreach (var (email, staff) in new[] { ("admin@rently.test", true), ("finance@rently.test", true), ("sara@rently.test", false), ("fatima@rently.test", false) })
            await new Web("final-" + email).Login(email, Data.Password, staff);
        var summary = await Db.Rows(@"SELECT 'Users' k, COUNT(*) n FROM dbo.Users UNION ALL SELECT 'Members', COUNT(*) FROM dbo.MemberProfiles UNION ALL SELECT 'Staff', COUNT(*) FROM dbo.StaffAccounts
            UNION ALL SELECT 'Listings (published)', COUNT(*) FROM dbo.Listings WHERE Status = N'Published' UNION ALL SELECT 'Listings (all)', COUNT(*) FROM dbo.Listings
            UNION ALL SELECT 'Bookings', COUNT(*) FROM dbo.Bookings UNION ALL SELECT 'Payments', COUNT(*) FROM dbo.Payments UNION ALL SELECT 'Refunds', COUNT(*) FROM dbo.Refunds
            UNION ALL SELECT 'Disputes', COUNT(*) FROM dbo.Disputes UNION ALL SELECT 'Reviews', COUNT(*) FROM dbo.Reviews UNION ALL SELECT 'Payouts', COUNT(*) FROM dbo.MemberPayouts
            UNION ALL SELECT 'Messages', COUNT(*) FROM dbo.Messages UNION ALL SELECT 'Notifications', COUNT(*) FROM dbo.Notifications UNION ALL SELECT 'Audit log entries', COUNT(*) FROM dbo.AuditLogs");
        Report.Info("Data summary", string.Join(", ", summary.Select(r => $"{r["k"]}: {r["n"]}")));
        foreach (var r in await Db.Rows("SELECT Status, COUNT(*) n FROM dbo.Bookings GROUP BY Status ORDER BY Status"))
            Report.Info("Bookings in status " + r["Status"], r["n"]!.ToString()!);
    }
}
