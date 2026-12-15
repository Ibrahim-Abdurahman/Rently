using System.Data;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Rently.Data;
using Rently.Infrastructure;

namespace Rently.Services;

public sealed record CheckoutStart(string RedirectUrl, string PaymentRef, bool Sandbox);

public interface IPaymentService
{
    string Mode { get; }
    Task<CheckoutStart> StartBookingCheckoutAsync(int bookingId, int userId);
    Task<CheckoutStart> StartExtensionCheckoutAsync(int extensionId, int userId);
    /// <summary>Called from the success page: asks Stripe directly (server to server) whether the session is paid.</summary>
    Task<string> ConfirmCheckoutSessionAsync(string sessionId, int userId);
    Task<(int Status, string Message)> HandleStripeWebhookAsync(string payload, string? signatureHeader);
    Task SandboxCompleteAsync(string paymentRef, int userId, bool success);
    Task<int> ProcessPendingRefundsAsync(CancellationToken ct);
    Task<string> TestConnectionAsync();
}

public static class StripeSignature
{
    /// <summary>Verifies a Stripe-Signature header ("t=...,v1=...") with HMAC-SHA256 and a timestamp tolerance.</summary>
    public static bool Verify(string payload, string? header, string secret, DateTimeOffset now, int toleranceSeconds = 300)
    {
        if (string.IsNullOrEmpty(header) || string.IsNullOrEmpty(secret)) return false;
        long t = 0; var sigs = new List<string>();
        foreach (var part in header.Split(','))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0].Trim() == "t") long.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out t);
            if (kv[0].Trim() == "v1") sigs.Add(kv[1].Trim());
        }
        if (t == 0 || sigs.Count == 0) return false;
        if (Math.Abs(now.ToUnixTimeSeconds() - t) > toleranceSeconds) return false;
        var expected = Compute(payload, t, secret);
        return sigs.Any(s => s.Length == expected.Length && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(s), Encoding.ASCII.GetBytes(expected)));
    }

    public static string Compute(string payload, long timestamp, string secret)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + "." + payload))).ToLowerInvariant();
    }
}

/// <summary>
/// Stripe Checkout over raw HTTPS (no SDK). A payment is only marked successful from a verified webhook or a
/// server-to-server session lookup, never from the browser redirect. In Sandbox mode no gateway is contacted and
/// payments are recorded with Provider = 'Sandbox', Mode = 'Test' and clearly labelled everywhere.
/// </summary>
public sealed class PaymentService : IPaymentService
{
    private readonly IDb _db;
    private readonly ISettingsService _s;
    private readonly IHttpClientFactory _http;
    private readonly IServiceProvider _sp;
    private readonly IAuditService _audit;
    private readonly ILogger<PaymentService> _log;
    private readonly IConfiguration _cfg;
    private readonly ICurrencyService _cur;

    public PaymentService(IDb db, ISettingsService s, IHttpClientFactory http, IServiceProvider sp, IAuditService audit, ILogger<PaymentService> log, IConfiguration cfg, ICurrencyService cur)
    { _db = db; _s = s; _http = http; _sp = sp; _audit = audit; _log = log; _cfg = cfg; _cur = cur; }

    public string Mode => _s.Get(SettingKeys.PaymentMode);
    private bool IsSandbox => Mode == "Sandbox";
    private string BaseUrl => (_cfg["Rently:PublicBaseUrl"] ?? "").TrimEnd('/');
    private IBookingService Bookings => _sp.GetRequiredService<IBookingService>();
    private IFinanceService Finance => _sp.GetRequiredService<IFinanceService>();

    private static string NewRef() => "PAY-" + DateTime.UtcNow.ToString("yyMMdd", CultureInfo.InvariantCulture) + "-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    public async Task<CheckoutStart> StartBookingCheckoutAsync(int bookingId, int userId)
    {
        var b = await _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId WHERE b.BookingId = @bookingId AND b.RenterUserId = @userId",
                    new { bookingId, userId }) ?? throw new BusinessException("Booking not found.");
        if (b.Str("Status") != BookingStatus.PendingPayment) throw new BusinessException("This booking doesn't need payment.");
        if (b.DateOrNull("ReservationExpiresUtc") is { } exp && exp < DateTime.UtcNow) throw new BusinessException("Your checkout hold has expired. Start the booking again.");
        var lines = new List<(string Name, decimal Amount)> { ($"{b.Str("ListingName")} – {b.Str("BookingRef")} ({b.Int("Days")} day(s), incl. VAT and fees)", b.Dec("TotalAmount")) };
        if (b.Dec("DepositAmount") > 0) lines.Add(("Refundable security deposit (held, returned after the rental)", b.Dec("DepositAmount")));
        return await StartAsync(bookingId, null, "Booking", b.Dec("TotalAmount"), b.Dec("DepositAmount"), b.Str("Currency"), b, lines, $"/checkout/{bookingId}");
    }

    public async Task<CheckoutStart> StartExtensionCheckoutAsync(int extensionId, int userId)
    {
        var e = await _db.QuerySingleAsync(@"SELECT e.*, b.Currency, b.BookingRef, b.ChargeCurrency, b.ChargeFxRate FROM dbo.BookingExtensions e JOIN dbo.Bookings b ON b.BookingId = e.BookingId
                                             WHERE e.ExtensionId = @extensionId AND b.RenterUserId = @userId", new { extensionId, userId }) ?? throw new BusinessException("Extension not found.");
        if (e.Str("Status") != "Approved") throw new BusinessException("This extension isn't waiting for payment.");
        var amount = e.Dec("ExtraAmount") + e.Dec("VatAmount");
        return await StartAsync(e.Int("BookingId"), extensionId, "Extension", amount, 0, e.Str("Currency"), e,
            new List<(string, decimal)> { ($"Extension of {e.Str("BookingRef")} by {e.Int("ExtraDays")} day(s), incl. VAT", amount) }, $"/customer/bookings/{e.Int("BookingId")}");
    }

    /// <summary>The currency the customer actually pays in. Bookings made from another market carry ChargeCurrency and the
    /// rate frozen at booking time; everything is converted from the base-currency ledger amounts at that rate.</summary>
    private (Currency Cur, decimal Rate) ChargeTerms(Row booking)
    {
        var cur = _cur.ChargeCurrencyOf(booking);
        var rate = booking.Has("ChargeFxRate") ? booking.Dec("ChargeFxRate") : cur.RateToBase;
        return (cur, cur.IsBase ? 1m : rate);
    }

    private async Task<CheckoutStart> StartAsync(int bookingId, int? extensionId, string purpose, decimal rent, decimal deposit, string currency, Row booking, List<(string Name, decimal Amount)> lines, string cancelPath)
    {
        // Amounts the card is charged: the ledger amounts converted into the booking's charge currency. The charged total is the
        // sum of the converted line items so it matches the provider's amount_total exactly.
        var (chargeCur, chargeRate) = ChargeTerms(booking);
        var chargeLines = lines.Select(l => (l.Name, Amount: _cur.FromBaseAt(l.Amount, chargeCur.Code, chargeRate))).ToList();
        var chargeAmount = chargeLines.Sum(l => l.Amount);
        var chargeCode = chargeCur.Code;
        // Reuse a pending payment for the same booking/purpose so double clicks don't create duplicates.
        var pending = await _db.QuerySingleAsync(@"SELECT TOP 1 PaymentRef, ProviderSessionId, Provider, CreatedUtc FROM dbo.Payments WHERE BookingId = @bookingId AND Purpose = @purpose
                                                   AND (@extensionId IS NULL OR ExtensionId = @extensionId) AND Status = N'Pending' ORDER BY PaymentId DESC", new { bookingId, purpose, extensionId });
        var paymentRef = NewRef();
        var mode = IsSandbox ? "Test" : Mode == "Live" ? "Live" : "Test";
        if (IsSandbox)
        {
            if (pending is not null && pending.Str("Provider") == "Sandbox") return new CheckoutStart($"/checkout/sandbox/{pending.Str("PaymentRef")}", pending.Str("PaymentRef"), true);
            await _db.ExecuteAsync(@"INSERT INTO dbo.Payments (PaymentRef, BookingId, ExtensionId, Purpose, Provider, Mode, Amount, RentPortion, DepositPortion, Currency, ChargeCurrency, ChargeAmount, Status)
                                     VALUES (@paymentRef, @bookingId, @extensionId, @purpose, N'Sandbox', N'Test', @amount, @rent, @deposit, @currency, @chargeCode, @chargeAmount, N'Pending')",
                new { paymentRef, bookingId, extensionId, purpose, amount = rent + deposit, rent, deposit, currency, chargeCode, chargeAmount });
            return new CheckoutStart($"/checkout/sandbox/{paymentRef}", paymentRef, true);
        }
        var key = _s.GetSecret(SettingKeys.StripeSecretKey) ?? throw new BusinessException("Online payment is not available right now. Please try again later.");
        if (pending is not null && pending.Str("Provider") == "Stripe" && pending.Date("CreatedUtc") > DateTime.UtcNow.AddMinutes(-25) && pending.Str("ProviderSessionId").Length > 0)
        {
            var existing = await GetSessionAsync(pending.Str("ProviderSessionId"), key);
            if (existing.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String && existing.GetProperty("status").GetString() == "open")
                return new CheckoutStart(u.GetString()!, pending.Str("PaymentRef"), false);
        }
        var form = new List<KeyValuePair<string, string>>
        {
            new("mode", "payment"),
            new("success_url", $"{BaseUrl}/checkout/return?session_id={{CHECKOUT_SESSION_ID}}"),
            new("cancel_url", BaseUrl + cancelPath),
            new("client_reference_id", paymentRef),
            new("metadata[payment_ref]", paymentRef),
            new("metadata[booking_id]", bookingId.ToString(CultureInfo.InvariantCulture)),
            new("payment_intent_data[metadata][payment_ref]", paymentRef),
            new("expires_at", DateTimeOffset.UtcNow.AddMinutes(31).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        };
        for (var i = 0; i < chargeLines.Count; i++)
        {
            form.Add(new($"line_items[{i}][quantity]", "1"));
            form.Add(new($"line_items[{i}][price_data][currency]", chargeCode.ToLowerInvariant()));
            form.Add(new($"line_items[{i}][price_data][unit_amount]", Pricing.ToMinorUnits(chargeLines[i].Amount, chargeCur.DecimalPlaces).ToString(CultureInfo.InvariantCulture)));
            form.Add(new($"line_items[{i}][price_data][product_data][name]", chargeLines[i].Name.Length > 250 ? chargeLines[i].Name[..250] : chargeLines[i].Name));
        }
        var session = await PostAsync("v1/checkout/sessions", form, key, paymentRef);
        var sessionId = session.GetProperty("id").GetString()!;
        await _db.ExecuteAsync(@"INSERT INTO dbo.Payments (PaymentRef, BookingId, ExtensionId, Purpose, Provider, Mode, ProviderSessionId, Amount, RentPortion, DepositPortion, Currency, ChargeCurrency, ChargeAmount, Status)
                                 VALUES (@paymentRef, @bookingId, @extensionId, @purpose, N'Stripe', @mode, @sessionId, @amount, @rent, @deposit, @currency, @chargeCode, @chargeAmount, N'Pending')",
            new { paymentRef, bookingId, extensionId, purpose, mode, sessionId, amount = rent + deposit, rent, deposit, currency, chargeCode, chargeAmount });
        return new CheckoutStart(session.GetProperty("url").GetString()!, paymentRef, false);
    }

    private async Task<JsonElement> PostAsync(string path, List<KeyValuePair<string, string>> form, string key, string idempotencyKey)
    {
        var client = _http.CreateClient("stripe");
        using var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(form) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        req.Headers.Add("Idempotency-Key", idempotencyKey);
        using var res = await client.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode)
        {
            _log.LogError("Stripe {Path} failed with {Status}: {Body}", path, (int)res.StatusCode, body.Length > 500 ? body[..500] : body);
            throw new BusinessException("The payment provider could not be reached. Please try again.");
        }
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<JsonElement> GetSessionAsync(string sessionId, string key)
    {
        if (sessionId.Length > 200 || !sessionId.StartsWith("cs_", StringComparison.Ordinal)) throw new BusinessException("Invalid payment session.");
        var client = _http.CreateClient("stripe");
        using var req = new HttpRequestMessage(HttpMethod.Get, "v1/checkout/sessions/" + Uri.EscapeDataString(sessionId) + "?expand[]=payment_intent.latest_charge");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var res = await client.SendAsync(req);
        var body = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) { _log.LogWarning("Stripe session lookup failed: {Status}", (int)res.StatusCode); throw new BusinessException("We couldn't confirm the payment yet."); }
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    public async Task<string> ConfirmCheckoutSessionAsync(string sessionId, int userId)
    {
        var p = await _db.QuerySingleAsync(@"SELECT p.PaymentId, p.Status, p.BookingId FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId
                                             WHERE p.ProviderSessionId = @sessionId AND b.RenterUserId = @userId", new { sessionId, userId });
        if (p is null) return "unknown";
        if (p.Str("Status") != "Pending") return p.Str("Status");
        var key = _s.GetSecret(SettingKeys.StripeSecretKey);
        if (key is null) return "Pending";
        var session = await GetSessionAsync(sessionId, key);
        await ApplySessionAsync(session, "return-page lookup");
        return await _db.ScalarAsync<string>("SELECT Status FROM dbo.Payments WHERE PaymentId = @id", new { id = p.Int("PaymentId") }) ?? "Pending";
    }

    public async Task<(int Status, string Message)> HandleStripeWebhookAsync(string payload, string? signatureHeader)
    {
        if (IsSandbox) return (400, "Webhooks are disabled in sandbox mode.");
        var secret = _s.GetSecret(SettingKeys.StripeWebhookSecret);
        if (secret is null) return (503, "Webhook secret not configured.");
        if (!StripeSignature.Verify(payload, signatureHeader, secret, DateTimeOffset.UtcNow))
        {
            await _audit.SecurityEventAsync("WebhookSignatureInvalid", "stripe");
            return (400, "Invalid signature.");
        }
        JsonElement ev;
        try { ev = JsonDocument.Parse(payload).RootElement.Clone(); }
        catch (JsonException) { return (400, "Invalid JSON."); }
        var id = ev.GetProperty("id").GetString() ?? "";
        var type = ev.GetProperty("type").GetString() ?? "";
        var livemode = ev.TryGetProperty("livemode", out var lm) && lm.GetBoolean();
        if (livemode != (Mode == "Live")) return (200, "Ignored: event mode does not match payment mode.");
        try
        {
            await _db.ExecuteAsync("INSERT INTO dbo.WebhookEvents (EventId, Provider, Type) VALUES (@id, N'Stripe', @type)", new { id, type });
        }
        catch (Exception ex) when (SqlErrors.IsDuplicate(ex))
        {
            var processed = await _db.ScalarAsync<int>("SELECT COUNT(1) FROM dbo.WebhookEvents WHERE EventId = @id AND ProcessedUtc IS NOT NULL", new { id });
            if (processed > 0) return (200, "Duplicate event ignored.");
        }
        var obj = ev.GetProperty("data").GetProperty("object");
        string outcome;
        switch (type)
        {
            case "checkout.session.completed":
            case "checkout.session.async_payment_succeeded":
                outcome = await ApplySessionAsync(obj, "webhook " + id); break;
            case "checkout.session.expired":
            case "checkout.session.async_payment_failed":
                var sid = obj.GetProperty("id").GetString();
                var n = await _db.ExecuteAsync("UPDATE dbo.Payments SET Status = @st, FailureReason = @reason WHERE ProviderSessionId = @sid AND Status = N'Pending'",
                    new { sid, st = type.EndsWith("expired", StringComparison.Ordinal) ? "Cancelled" : "Failed", reason = type });
                outcome = n > 0 ? "Payment marked " + type : "No pending payment";
                if (type.EndsWith("failed", StringComparison.Ordinal) && n > 0)
                    await _sp.GetRequiredService<INotificationService>().NotifyAdminsAsync("payment.failed", new Dictionary<string, string?> { ["session"] = sid }, "/admin/payments?status=failed");
                break;
            case "charge.refunded":
            case "refund.updated":
                outcome = await ApplyRefundEventAsync(obj); break;
            default:
                outcome = "Unhandled event type"; break;
        }
        await _db.ExecuteAsync("UPDATE dbo.WebhookEvents SET ProcessedUtc = SYSUTCDATETIME(), Outcome = @o WHERE EventId = @id", new { id, o = outcome.Length > 200 ? outcome[..200] : outcome });
        return (200, outcome);
    }

    /// <summary>Applies a Stripe Checkout Session object. Idempotent: a payment already marked successful is left alone.</summary>
    private async Task<string> ApplySessionAsync(JsonElement session, string source)
    {
        var sessionId = session.GetProperty("id").GetString();
        var payStatus = session.TryGetProperty("payment_status", out var ps) ? ps.GetString() : null;
        if (payStatus != "paid") return "Session not paid (" + payStatus + ")";
        var p = await _db.QuerySingleAsync("SELECT * FROM dbo.Payments WHERE ProviderSessionId = @sessionId", new { sessionId });
        if (p is null) return "Unknown session";
        var amountTotal = session.TryGetProperty("amount_total", out var at) ? at.GetInt64() : -1;
        var currency = session.TryGetProperty("currency", out var cu) ? cu.GetString() : null;
        // The session was created in the charge currency (what the card paid); older payments only have the ledger amount.
        var charged = p.Has("ChargeCurrency") && p.Has("ChargeAmount") ? _cur.Find(p.Str("ChargeCurrency")) : null;
        var expectedCur = charged?.Code ?? p.Str("Currency");
        var expectedMinor = charged is null ? Pricing.ToMinorUnits(p.Dec("Amount")) : Pricing.ToMinorUnits(p.Dec("ChargeAmount"), charged.DecimalPlaces);
        if (amountTotal != expectedMinor || !string.Equals(currency, expectedCur, StringComparison.OrdinalIgnoreCase))
        {
            _log.LogError("Amount mismatch for {Ref}: expected {Expected} {Cur}, got {Got} {GotCur}", p.Str("PaymentRef"), expectedMinor, expectedCur, amountTotal, currency);
            await _audit.SecurityEventAsync("PaymentAmountMismatch", p.Str("PaymentRef"), $"Expected {expectedMinor} {expectedCur} got {amountTotal} {currency}");
            return "Amount mismatch – not applied";
        }
        string? intentId = null, last4 = null, method = null;
        if (session.TryGetProperty("payment_intent", out var pi))
        {
            if (pi.ValueKind == JsonValueKind.String) intentId = pi.GetString();
            else if (pi.ValueKind == JsonValueKind.Object)
            {
                intentId = pi.GetProperty("id").GetString();
                if (pi.TryGetProperty("latest_charge", out var ch) && ch.ValueKind == JsonValueKind.Object && ch.TryGetProperty("payment_method_details", out var pmd))
                {
                    method = pmd.TryGetProperty("type", out var t) ? t.GetString() : null;
                    if (pmd.TryGetProperty("card", out var card)) { last4 = card.TryGetProperty("last4", out var l4) ? l4.GetString() : null; method = card.TryGetProperty("brand", out var br) ? br.GetString() : method; }
                }
            }
        }
        await MarkPaidAsync(p.Int("PaymentId"), intentId, method, last4, source);
        return "Payment applied";
    }

    private async Task MarkPaidAsync(int paymentId, string? providerPaymentId, string? method, string? last4, string source)
    {
        await _db.InTransactionAsync(async tx =>
        {
            var n = await _db.ExecuteAsync(@"UPDATE dbo.Payments SET Status = N'Successful', PaidUtc = SYSUTCDATETIME(), ProviderPaymentId = COALESCE(@pid, ProviderPaymentId), Method = @method, CardLast4 = @last4
                                             WHERE PaymentId = @paymentId AND Status IN (N'Pending', N'Cancelled', N'Failed')", new { paymentId, pid = providerPaymentId, method, last4 }, tx);
            if (n == 0) return; // already applied
            var p = await _db.QuerySingleAsync("SELECT * FROM dbo.Payments WHERE PaymentId = @paymentId", new { paymentId }, tx) ?? throw new InvalidOperationException();
            await _db.ExecuteAsync("INSERT INTO dbo.PaymentTransactions (PaymentId, Type, ProviderRef, Amount, RawStatus) VALUES (@paymentId, N'Capture', @pid, @amount, @src)",
                new { paymentId, pid = providerPaymentId, amount = p.Dec("Amount"), src = source.Length > 60 ? source[..60] : source }, tx);
            if (p.Str("Purpose") == "Extension" && p.IntOrNull("ExtensionId") is { } ext) await Bookings.OnExtensionPaidAsync(ext, paymentId, tx);
            else await Bookings.OnBookingPaidAsync(p.Int("BookingId"), paymentId, tx);
            await _db.ExecuteAsync(@"INSERT INTO dbo.AuditLogs (ActorType, ActorName, Action, Module, RecordRef, NewValue) VALUES (N'System', N'Payment gateway', N'Payment successful', N'Payments', @ref, @v)",
                new { @ref = p.Str("PaymentRef"), v = $"{p.Str("Currency")} {p.Dec("Amount"):0.00} via {p.Str("Provider")} ({p.Str("Mode")}) – {source}" }, tx);
        }, IsolationLevel.ReadCommitted);
    }

    public async Task SandboxCompleteAsync(string paymentRef, int userId, bool success)
    {
        if (!IsSandbox) throw new BusinessException("Sandbox payments are disabled.");
        var p = await _db.QuerySingleAsync(@"SELECT p.PaymentId, p.Status, p.Provider FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId WHERE p.PaymentRef = @paymentRef AND b.RenterUserId = @userId",
                    new { paymentRef, userId }) ?? throw new BusinessException("Payment not found.");
        if (p.Str("Provider") != "Sandbox") throw new BusinessException("Not a sandbox payment.");
        if (p.Str("Status") != "Pending") return;
        if (!success)
        {
            await _db.ExecuteAsync("UPDATE dbo.Payments SET Status = N'Failed', FailureReason = N'Sandbox: simulated decline' WHERE PaymentId = @id AND Status = N'Pending'", new { id = p.Int("PaymentId") });
            return;
        }
        await MarkPaidAsync(p.Int("PaymentId"), "sandbox_" + paymentRef, "sandbox", "0000", "sandbox simulation");
    }

    private async Task<string> ApplyRefundEventAsync(JsonElement obj)
    {
        // refund.updated carries a refund object; charge.refunded carries a charge with refunds.
        var refunds = new List<JsonElement>();
        if (obj.GetProperty("object").GetString() == "refund") refunds.Add(obj);
        else if (obj.TryGetProperty("refunds", out var list) && list.TryGetProperty("data", out var data)) refunds.AddRange(data.EnumerateArray());
        var applied = 0;
        foreach (var r in refunds)
        {
            var rid = r.GetProperty("id").GetString();
            var status = r.GetProperty("status").GetString();
            var mapped = status switch { "succeeded" => "Completed", "failed" or "canceled" => "Failed", _ => null };
            if (mapped is null) continue;
            applied += await SetRefundOutcome(rid, mapped, null);
        }
        return $"Refund events applied: {applied}";
    }

    private async Task<int> SetRefundOutcome(string? providerRefundId, string status, int? refundId)
    {
        return await _db.InTransactionAsync(async tx =>
        {
            var r = refundId is { } id
                ? await _db.QuerySingleAsync("SELECT * FROM dbo.Refunds WITH (UPDLOCK) WHERE RefundId = @id", new { id }, tx)
                : await _db.QuerySingleAsync("SELECT * FROM dbo.Refunds WITH (UPDLOCK) WHERE ProviderRefundId = @providerRefundId", new { providerRefundId }, tx);
            if (r is null || r.Str("Status") is "Completed" or "Failed" or "Rejected") return 0;
            await _db.ExecuteAsync("UPDATE dbo.Refunds SET Status = @status, CompletedUtc = CASE WHEN @status = N'Completed' THEN SYSUTCDATETIME() ELSE NULL END WHERE RefundId = @id",
                new { status, id = r.Int("RefundId") }, tx);
            if (status == "Completed" && r.IntOrNull("PaymentId") is { } pid)
            {
                await _db.ExecuteAsync(@"UPDATE dbo.Payments SET RefundedAmount = RefundedAmount + @a,
                                         Status = CASE WHEN RefundedAmount + @a >= Amount THEN N'Refunded' ELSE N'Partially refunded' END WHERE PaymentId = @pid", new { a = r.Dec("Amount"), pid }, tx);
                await _db.ExecuteAsync("INSERT INTO dbo.PaymentTransactions (PaymentId, Type, ProviderRef, Amount, RawStatus) VALUES (@pid, N'Refund', @ref, @a, N'succeeded')",
                    new { pid, @ref = r.StrOrNull("ProviderRefundId"), a = -r.Dec("Amount") }, tx);
                var b = await _db.QuerySingleAsync("SELECT RenterUserId, BookingRef FROM dbo.Bookings WHERE BookingId = @id", new { id = r.Int("BookingId") }, tx);
                if (b is not null)
                    await _sp.GetRequiredService<INotificationService>().NotifyUserAsync(b.Int("RenterUserId"), "refund.completed", "Customer",
                        new Dictionary<string, string?> { ["booking_ref"] = b.Str("BookingRef"), ["amount"] = new Fmt(_s, _cur).Money(r.Dec("Amount")), ["kind"] = r.Str("Kind") == "Deposit" ? "deposit" : "refund" },
                        $"/customer/bookings/{r.Int("BookingId")}", tx);
            }
            return 1;
        }, IsolationLevel.ReadCommitted);
    }

    public async Task<int> ProcessPendingRefundsAsync(CancellationToken ct)
    {
        var rows = await _db.QueryAsync(@"SELECT TOP 20 r.RefundId, r.Amount, r.IdempotencyKey, r.ProviderRefundId, p.Provider, p.ProviderPaymentId, p.Mode,
                                                 p.Amount AS PaidAmount, p.ChargeCurrency, p.ChargeAmount FROM dbo.Refunds r
                                          JOIN dbo.Payments p ON p.PaymentId = r.PaymentId WHERE r.Status = N'Pending' ORDER BY r.RefundId", null, null, ct);
        var done = 0;
        foreach (var r in rows)
        {
            var id = r.Int("RefundId");
            if (r.Str("Provider") == "Sandbox")
            {
                await _db.ExecuteAsync("UPDATE dbo.Refunds SET ProviderRefundId = @p WHERE RefundId = @id", new { id, p = "sandbox_rf_" + id }, null, ct);
                done += await SetRefundOutcome(null, "Completed", id);
                continue;
            }
            if (r.Has("ProviderRefundId")) continue; // waiting for Stripe webhook
            if ((r.Str("Mode") == "Live") != (Mode == "Live")) continue; // never mix live and test keys
            var key = _s.GetSecret(SettingKeys.StripeSecretKey);
            if (key is null) continue;
            try
            {
                // Refund in the currency the card was charged in: the same share of the charged amount as the ledger refund is of the ledger payment.
                var refundMinor = Pricing.ToMinorUnits(r.Dec("Amount"));
                if (r.Has("ChargeCurrency") && r.Has("ChargeAmount") && r.Dec("PaidAmount") > 0 && _cur.Find(r.Str("ChargeCurrency")) is { } rc && !rc.IsBase)
                {
                    var share = Math.Min(r.Dec("ChargeAmount"), decimal.Round(r.Dec("ChargeAmount") * r.Dec("Amount") / r.Dec("PaidAmount"), rc.DecimalPlaces, MidpointRounding.AwayFromZero));
                    refundMinor = Pricing.ToMinorUnits(share, rc.DecimalPlaces);
                }
                var form = new List<KeyValuePair<string, string>>
                {
                    new("payment_intent", r.Str("ProviderPaymentId")),
                    new("amount", refundMinor.ToString(CultureInfo.InvariantCulture)),
                    new("metadata[refund_id]", id.ToString(CultureInfo.InvariantCulture)),
                };
                var res = await PostAsync("v1/refunds", form, key, "refund-" + r.Str("IdempotencyKey"));
                var rid = res.GetProperty("id").GetString();
                var st = res.GetProperty("status").GetString();
                await _db.ExecuteAsync("UPDATE dbo.Refunds SET ProviderRefundId = @rid WHERE RefundId = @id", new { rid, id }, null, ct);
                if (st == "succeeded") done += await SetRefundOutcome(rid, "Completed", id);
                else if (st is "failed" or "canceled") await SetRefundOutcome(rid, "Failed", id);
            }
            catch (BusinessException ex)
            {
                _log.LogWarning("Refund {Id} not sent: {Message}", id, ex.Message);
            }
        }
        return done;
    }

    public async Task<string> TestConnectionAsync()
    {
        if (IsSandbox) return "Sandbox mode: no gateway connection is used.";
        var key = _s.GetSecret(SettingKeys.StripeSecretKey);
        if (key is null) return "No secret key saved.";
        var client = _http.CreateClient("stripe");
        using var req = new HttpRequestMessage(HttpMethod.Get, "v1/balance");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var res = await client.SendAsync(req);
            return res.IsSuccessStatusCode ? "Connected to Stripe successfully." : $"Stripe rejected the key (HTTP {(int)res.StatusCode}).";
        }
        catch (HttpRequestException) { return "Could not reach Stripe from this server."; }
    }
}
