using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QrManager.API.Authorization;
using QrManager.API.Startup;
using QrManager.Application.Services.Billing;

namespace QrManager.API.Controllers;

public sealed record CloseReviewBody(string Note);

[Route("api/v1/billing/invoices/{id:long}/online-payment")]
[RequirePermission("billing.manage")]
public sealed class OnlinePaymentController(IOnlinePaymentService payments) : BaseApiController
{
    /// <summary>Takes no amount: the invoice decides it.</summary>
    [HttpPost]
    public async Task<IActionResult> Start(long id, CancellationToken ct) => OkResponse(await payments.StartAsync(OrgId, id, ct));

    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm(long id, ConfirmOnlinePaymentRequest body, CancellationToken ct) => OkResponse(await payments.ConfirmAsync(OrgId, id, body, ct));
}

/// <summary>Called by the payment gateway. The signature over the raw body is the only sign-in, so the body is never model-bound.</summary>
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/v1/public/payment-webhooks")]
public sealed class PaymentWebhookController(IOnlinePaymentService payments) : BaseApiController
{
    private const int MaxBody = 256 * 1024;

    [AllowAnonymous, HttpPost("{gateway}"), EnableRateLimiting(RateLimits.PaymentWebhook), RequestSizeLimit(MaxBody)]
    public async Task<IActionResult> Receive(string gateway, CancellationToken ct)
    {
        using var body = new MemoryStream();
        await Request.Body.CopyToAsync(body, ct);
        await payments.HandleWebhookAsync(gateway, body.ToArray(), name => Request.Headers[name].FirstOrDefault(), ct);
        return Done("Received.");
    }
}

[Route("api/v1/platform/payments")]
[Authorize(Policy = PlatformAdminPolicy.Name)]
public sealed class ReceivedPaymentController(IOnlinePaymentService payments) : BaseApiController
{
    [HttpGet("received")]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await payments.ListReceivedAsync(ct));

    [HttpPost("{id:long}/close-review")]
    public async Task<IActionResult> CloseReview(long id, CloseReviewBody body, CancellationToken ct)
    {
        await payments.CloseReviewAsync(id, body.Note, ct);
        return Done("Review closed.");
    }
}
