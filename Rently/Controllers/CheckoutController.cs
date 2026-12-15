using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Data;
using Rently.Infrastructure;
using Rently.Security;
using Rently.Services;

namespace Rently.Controllers;

[Authorize(Policy = AuthConstants.CustomerPolicy)]
[Route("checkout")]
public sealed class CheckoutController : AppController
{
    private readonly IDb _db;
    private readonly IBookingService _bookings;
    private readonly IPaymentService _payments;
    private readonly ILogger<CheckoutController> _log;
    private readonly ICurrencyService _cur;
    public CheckoutController(IDb db, IBookingService bookings, IPaymentService payments, ILogger<CheckoutController> log, ICurrencyService cur) { _db = db; _bookings = bookings; _payments = payments; _log = log; _cur = cur; }

    [HttpPost("reserve"), EnableRateLimiting("write")]
    public async Task<IActionResult> Reserve([FromForm] BookingRequest req)
    {
        try
        {
            // The booking is priced with the visitor's market tax rate and charged in the market's currency.
            var id = await _bookings.CreateReservationAsync(UserId, req, _cur.CurrentMarket(HttpContext));
            return LocalRedirect($"/checkout/{id}");
        }
        catch (BusinessException ex)
        {
            FlashError(ex.Message);
            return LocalRedirect(req.ListingId > 0 ? $"/item/{req.ListingId}" : "/browse");
        }
    }

    private Task<Row?> LoadOwnAsync(int id) =>
        _db.QuerySingleAsync(@"SELECT b.*, l.Name AS ListingName, l.PublicRef, img.FileId AS Img, img.StaticPath AS ImgPath
                               FROM dbo.Bookings b JOIN dbo.Listings l ON l.ListingId = b.ListingId
                               OUTER APPLY (SELECT TOP 1 FileId, StaticPath FROM dbo.ListingImages i WHERE i.ListingId = l.ListingId ORDER BY i.SortOrder) img
                               WHERE b.BookingId = @id AND b.RenterUserId = @uid", new { id, uid = UserId });

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Summary(int id)
    {
        var b = await LoadOwnAsync(id);
        if (b is null) return NotFound();
        if (b.Str("Status") != BookingStatus.PendingPayment) return LocalRedirect($"/customer/bookings/{id}");
        ViewData["Title"] = "Review and pay";
        ViewData["Sandbox"] = _payments.Mode == "Sandbox";
        return View(b);
    }

    [HttpPost("{id:int}/pay"), EnableRateLimiting("write")]
    public async Task<IActionResult> Pay(int id)
    {
        try
        {
            var start = await _payments.StartBookingCheckoutAsync(id, UserId);
            return SafeRedirect(start.RedirectUrl);
        }
        catch (BusinessException ex)
        {
            FlashError(ex.Message);
            return LocalRedirect($"/checkout/{id}");
        }
    }

    /// <summary>Only Stripe Checkout or our own sandbox page are valid destinations.</summary>
    private IActionResult SafeRedirect(string url)
    {
        if (HtmlSanitizer.IsLocalUrl(url)) return LocalRedirect(url);
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host == "checkout.stripe.com") return Redirect(url);
        _log.LogError("Refused unexpected payment redirect to {Host}", Uri.TryCreate(url, UriKind.Absolute, out var x) ? x.Host : "invalid");
        FlashError("The payment page could not be opened. Please try again.");
        return LocalRedirect("/customer/bookings");
    }

    /// <summary>Return page after Stripe. The redirect itself proves nothing: status is checked server to server.</summary>
    [HttpGet("return")]
    public async Task<IActionResult> Return(string? session_id)
    {
        ViewData["Title"] = "Payment status";
        if (string.IsNullOrEmpty(session_id) || session_id.Length > 200) return LocalRedirect("/customer/bookings");
        var p = await _db.QuerySingleAsync(@"SELECT p.BookingId, p.Purpose, b.BookingRef FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId
                                             WHERE p.ProviderSessionId = @session_id AND b.RenterUserId = @uid", new { session_id, uid = UserId });
        if (p is null) return NotFound();
        string status;
        try { status = await _payments.ConfirmCheckoutSessionAsync(session_id, UserId); }
        catch (BusinessException) { status = "Pending"; }
        var booking = await _db.QuerySingleAsync("SELECT BookingId, BookingRef, Status FROM dbo.Bookings WHERE BookingId = @id", new { id = p.Int("BookingId") });
        if (status == "Successful" && p.Str("Purpose") == "Booking" && booking?.Str("Status") != BookingStatus.PendingPayment)
            return LocalRedirect($"/checkout/{p.Int("BookingId")}/thank-you");
        ViewData["Status"] = status;
        return View("Result", booking);
    }

    /// <summary>Dedicated confirmation ("thank-you") page shown straight after a successful booking payment:
    /// reference, a price summary and clear next steps. Any later visit falls through to the booking page.</summary>
    [HttpGet("{id:int}/thank-you")]
    public async Task<IActionResult> ThankYou(int id)
    {
        var b = await LoadOwnAsync(id);
        if (b is null) return NotFound();
        var status = b.Str("Status");
        if (status != BookingStatus.Confirmed && status != BookingStatus.PendingOwnerApproval && status != BookingStatus.ReadyForPickup)
            return LocalRedirect($"/customer/bookings/{id}");
        ViewData["Title"] = "Booking confirmed";
        return View(b);
    }

    private Task<Row?> LoadSandboxAsync(string paymentRef) =>
        _db.QuerySingleAsync(@"SELECT p.PaymentRef, p.Amount, p.RentPortion, p.DepositPortion, p.Currency, p.ChargeCurrency, p.ChargeAmount, p.Status, p.Provider, p.Purpose, b.BookingId, b.BookingRef, l.Name AS ListingName
                               FROM dbo.Payments p JOIN dbo.Bookings b ON b.BookingId = p.BookingId JOIN dbo.Listings l ON l.ListingId = b.ListingId
                               WHERE p.PaymentRef = @paymentRef AND b.RenterUserId = @uid AND p.Provider = N'Sandbox'", new { paymentRef, uid = UserId });

    [HttpGet("sandbox/{paymentRef}")]
    public async Task<IActionResult> Sandbox(string paymentRef)
    {
        if (_payments.Mode != "Sandbox" || paymentRef.Length > 40) return NotFound();
        var p = await LoadSandboxAsync(paymentRef);
        if (p is null) return NotFound();
        if (p.Str("Status") != "Pending") return LocalRedirect($"/customer/bookings/{p.Int("BookingId")}");
        ViewData["Title"] = "Sandbox payment";
        return View(p);
    }

    [HttpPost("sandbox/{paymentRef}"), EnableRateLimiting("write")]
    public async Task<IActionResult> SandboxComplete(string paymentRef, string outcome)
    {
        if (_payments.Mode != "Sandbox" || paymentRef.Length > 40) return NotFound();
        var p = await LoadSandboxAsync(paymentRef);
        if (p is null) return NotFound();
        try
        {
            await _payments.SandboxCompleteAsync(paymentRef, UserId, outcome == "success");
            if (outcome == "success") Flash("Sandbox payment recorded. No real money was taken.");
            else FlashError("Sandbox payment declined. You can try again from the checkout page.");
        }
        catch (BusinessException ex) { FlashError(ex.Message); }
        var status = await _db.ScalarAsync<string>("SELECT Status FROM dbo.Bookings WHERE BookingId = @id", new { id = p.Int("BookingId") });
        if (outcome == "success" && p.Str("Purpose") == "Booking" && status != BookingStatus.PendingPayment)
            return LocalRedirect($"/checkout/{p.Int("BookingId")}/thank-you");
        return LocalRedirect(status == BookingStatus.PendingPayment && p.Str("Purpose") == "Booking" ? $"/checkout/{p.Int("BookingId")}" : $"/customer/bookings/{p.Int("BookingId")}");
    }
}
