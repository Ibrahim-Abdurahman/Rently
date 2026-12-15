using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Rently.Controllers;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Areas.Member;

[Route("member")]
public sealed class MoneyController : MemberBaseController
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IFinanceService _finance;
    private readonly IPdfService _pdf;
    private readonly ISecretProtector _protector;
    private readonly IAuditService _audit;
    private readonly INotificationService _notify;
    private readonly Fmt _fmt;

    public MoneyController(IDb db, ISettingsService s, IFinanceService finance, IPdfService pdf, ISecretProtector protector, IAuditService audit, INotificationService notify, Fmt fmt)
    { _db = db; _s = s; _finance = finance; _pdf = pdf; _protector = protector; _audit = audit; _notify = notify; _fmt = fmt; }

    private ListDef EarningsDef() => new()
    {
        Name = "Earnings",
        Select = @"SELECT e.EarningId, b.BookingId, b.BookingRef, l.Name AS ListingName, b.StartUtc, e.RentalAmount, e.CommissionRate, e.CommissionAmount, e.Adjustments, e.NetAmount, e.Status, e.AvailableFromUtc, e.CreatedUtc,
                   po.PayoutRef FROM dbo.MemberEarnings e JOIN dbo.Bookings b ON b.BookingId = e.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId LEFT JOIN dbo.MemberPayouts po ON po.PayoutId = e.PayoutId",
        Where = "e.MemberUserId = @uid",
        BaseArgs = new() { ["uid"] = UserId },
        Columns = new[]
        {
            new Col("BookingRef", "Booking", LinkFormat: "/member/bookings/{BookingId}"),
            new Col("ListingName", "Item"),
            new Col("StartUtc", "Rental date", ColKind.Date),
            new Col("RentalAmount", "Rental value", ColKind.Money),
            new Col("CommissionRate", "Rate", ColKind.Percent),
            new Col("CommissionAmount", "Commission", ColKind.Money),
            new Col("Adjustments", "Adjustments", ColKind.Money),
            new Col("NetAmount", "Net", ColKind.Money),
            new Col("Status", "Status", ColKind.Status),
            new Col("AvailableFromUtc", "Available from", ColKind.Date),
            new Col("PayoutRef", "Payout"),
        },
        SearchSql = new[] { "b.BookingRef", "l.Name" },
        StatusSql = "Status",
        Tabs = new[]
        {
            new StatusTab("all", "All", Array.Empty<string>()),
            new StatusTab("pending", "Pending", new[] { "Pending", "On hold" }),
            new StatusTab("available", "Available", new[] { "Available" }),
            new StatusTab("requested", "In payout", new[] { "Requested", "Approved" }),
            new StatusTab("paid", "Paid", new[] { "Paid" }),
            new StatusTab("cancelled", "Cancelled", new[] { "Cancelled" }),
        },
        DefaultSort = "x.CreatedUtc DESC",
        DateSql = "e.CreatedUtc",
    };

    [HttpGet("earnings")]
    public async Task<IActionResult> Earnings()
    {
        ViewData["Balances"] = await _finance.BalancesAsync(UserId);
        ViewData["Months"] = await _db.QueryAsync("SELECT DISTINCT CONVERT(char(7), DATEADD(HOUR, 4, CreatedUtc), 23) AS Month FROM dbo.MemberEarnings WHERE MemberUserId = @uid ORDER BY Month DESC", new { uid = UserId });
        return await ListPage(EarningsDef(), "Earnings", null, "Earnings");
    }

    [HttpGet("earnings/statement")]
    public async Task<IActionResult> Statement(string? month)
    {
        if (!DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)) m = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var from = _fmt.ToUtc(new DateTime(m.Year, m.Month, 1));
        var to = _fmt.ToUtc(new DateTime(m.Year, m.Month, 1).AddMonths(1));
        var pdf = await _pdf.MemberStatementAsync(UserId, from, to);
        return File(pdf, "application/pdf", $"rently-statement-{m:yyyy-MM}.pdf");
    }

    [HttpGet("payouts")]
    public async Task<IActionResult> Payouts()
    {
        var uid = UserId;
        ViewData["Balances"] = await _finance.BalancesAsync(uid);
        ViewData["Account"] = await _db.QuerySingleAsync("SELECT TOP 1 BankName, AccountHolder, IbanLast4, ActiveFromUtc FROM dbo.MemberPayoutAccounts WHERE UserId = @uid AND IsDeleted = 0 AND IsDefault = 1 ORDER BY AccountId DESC", new { uid });
        ViewData["Open"] = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.MemberPayouts WHERE MemberUserId = @uid AND Status IN (N'Requested', N'Approved', N'Processing')", new { uid });
        var rows = await _db.QueryAsync(@"SELECT p.PayoutId, p.PayoutRef, p.Amount, p.Status, p.Note, p.BankReference, p.DecisionReason, p.RequestedUtc, p.CompletedUtc, a.BankName, a.IbanLast4,
            (SELECT COUNT(1) FROM dbo.MemberEarnings e WHERE e.PayoutId = p.PayoutId) AS Earnings
            FROM dbo.MemberPayouts p JOIN dbo.MemberPayoutAccounts a ON a.AccountId = p.AccountId WHERE p.MemberUserId = @uid ORDER BY p.PayoutId DESC", new { uid });
        ViewData["Title"] = "Payouts";
        return View(rows);
    }

    [HttpPost("payouts/request")]
    public Task<IActionResult> RequestPayout(string? idempotencyKey, string? note) =>
        Try(() => _finance.RequestPayoutAsync(UserId, idempotencyKey ?? "", note), "Payout requested. Rently finance will process it and send you the bank reference.", "/member/payouts");

    [HttpGet("bank")]
    public async Task<IActionResult> Bank()
    {
        ViewData["Accounts"] = await _db.QueryAsync("SELECT AccountId, BankName, AccountHolder, IbanLast4, IsDefault, ActiveFromUtc, CreatedUtc FROM dbo.MemberPayoutAccounts WHERE UserId = @uid AND IsDeleted = 0 ORDER BY AccountId DESC", new { uid = UserId });
        ViewData["Title"] = "Bank account";
        return View(new BankForm());
    }

    [HttpPost("bank")]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public async Task<IActionResult> Bank(BankForm form)
    {
        var uid = UserId;
        form.BankName = MemberSupport.Cut(form.BankName, 60); form.AccountHolder = MemberSupport.Cut(form.AccountHolder, 120);
        if (form.BankName is null) ModelState.AddModelError(nameof(form.BankName), "Enter your bank's name.");
        if (form.AccountHolder is null || form.AccountHolder.Length < 3) ModelState.AddModelError(nameof(form.AccountHolder), "Enter the account holder name as shown by your bank.");
        var profile = Country;
        if (Validation.BankAccountError(form.Iban, profile.UsesIban) is { } ibanError) ModelState.AddModelError(nameof(form.Iban), ibanError);
        form.BankCode = MemberSupport.Cut(form.BankCode, 20);
        if (!profile.UsesIban && (form.BankCode is null || form.BankCode.Length < 4)) ModelState.AddModelError(nameof(form.BankCode), $"Enter your bank's {profile.BankCodeLabel?.ToLowerInvariant() ?? "bank code"}.");
        var hash = await _db.ScalarAsync<string>("SELECT PasswordHash FROM dbo.Users WHERE UserId = @uid", new { uid });
        if (string.IsNullOrEmpty(form.CurrentPassword) || hash is null || !Passwords.Verify(form.CurrentPassword, hash))
        {
            ModelState.AddModelError(nameof(form.CurrentPassword), "Your password is incorrect.");
            await _audit.SecurityEventAsync("BankChangePasswordFailed", User.Email());
        }
        if (!ModelState.IsValid)
        {
            ViewData["Accounts"] = await _db.QueryAsync("SELECT AccountId, BankName, AccountHolder, IbanLast4, IsDefault, ActiveFromUtc, CreatedUtc FROM dbo.MemberPayoutAccounts WHERE UserId = @uid AND IsDeleted = 0 ORDER BY AccountId DESC", new { uid });
            ViewData["Title"] = "Bank account";
            form.CurrentPassword = null;
            return View(form);
        }
        var iban = Validation.NormalizeIban(form.Iban!);
        await _db.InTransactionAsync(async tx =>
        {
            await _db.ExecuteAsync("UPDATE dbo.MemberPayoutAccounts SET IsDefault = 0 WHERE UserId = @uid", new { uid }, tx);
            await _db.ExecuteAsync(@"INSERT INTO dbo.MemberPayoutAccounts (UserId, BankName, AccountHolder, IbanEncrypted, IbanLast4, IsDefault, BankCode) VALUES (@uid, @bank, @holder, @enc, @last4, 1, @bankCode)",
                new { uid, bank = form.BankName, holder = form.AccountHolder, enc = _protector.Protect(iban), last4 = iban[^4..], bankCode = form.BankCode }, tx);
            await _audit.LogAsync("Changed payout bank account", "Payouts", "U-" + uid, null, $"{form.BankName} ••••{iban[^4..]}", tx: tx);
            await _db.ExecuteAsync(@"INSERT INTO dbo.Notifications (UserId, Audience, EventKey, Title, Body, Link) VALUES (@uid, N'Member', N'account.bank_changed', N'Your payout bank account was changed',
                @body, N'/member/bank')", new { uid, body = $"New account ending {iban[^4..]}. If this wasn't you, contact support immediately. Payouts are paused for {_s.GetInt(SettingKeys.PayoutHoldDaysAfterIbanChange, 7)} days for your security." }, tx);
        });
        await _notify.QueueEmailAsync(User.Email(), "account.bank_changed", "Member", new Dictionary<string, string?> { ["name"] = MemberSupport.FirstName(User.DisplayName()), ["last4"] = iban[^4..] });
        Flash($"Bank account saved. For your security, payouts are paused for {_s.GetInt(SettingKeys.PayoutHoldDaysAfterIbanChange, 7)} days.");
        return Redirect("/member/bank");
    }
}
