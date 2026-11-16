using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Rently.Services;

namespace Rently.Controllers;

[ApiExplorerSettings(IgnoreApi = true)]
public sealed class WebhooksController : Controller
{
    private const int MaxBytes = 1024 * 1024;
    private readonly IPaymentService _payments;
    public WebhooksController(IPaymentService payments) { _payments = payments; }

    [AllowAnonymous, IgnoreAntiforgeryToken, EnableRateLimiting("webhook")]
    [HttpPost("/payments/webhook/stripe")]
    public async Task<IActionResult> Stripe()
    {
        if (Request.ContentLength is > MaxBytes) return StatusCode(413);
        using var ms = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await Request.Body.ReadAsync(buffer)) > 0)
        {
            ms.Write(buffer, 0, read);
            if (ms.Length > MaxBytes) return StatusCode(413);
        }
        var payload = System.Text.Encoding.UTF8.GetString(ms.ToArray());
        var (status, message) = await _payments.HandleStripeWebhookAsync(payload, Request.Headers["Stripe-Signature"].ToString());
        return StatusCode(status, message);
    }
}
