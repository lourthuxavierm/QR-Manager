using Microsoft.AspNetCore.Mvc;
using QrManager.API.Authorization;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Webhooks;
using QrManager.Domain.Enums;

namespace QrManager.API.Controllers;

/// <summary>Addresses that receive this organization's events, and what was sent to them.</summary>
[Route("api/v1/webhooks")]
[RequirePermission(WebhookService.Permission)]
public sealed class WebhookController(IWebhookService webhooks) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await webhooks.ListAsync(OrgId, ct));

    [HttpGet("events")]
    public IActionResult Events() => OkResponse(WebhookEvents.All);

    /// <summary>The answer holds the signing secret. It is shown only here and after a rotation.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(SaveWebhookRequest body, CancellationToken ct) => OkResponse(await webhooks.CreateAsync(OrgId, body, ct));

    [HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveWebhookRequest body, CancellationToken ct) => OkResponse(await webhooks.UpdateAsync(OrgId, id, body, ct));

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        await webhooks.DeleteAsync(OrgId, id, ct);
        return Done("Webhook deleted.");
    }

    [HttpPost("{id:long}/rotate-secret")]
    public async Task<IActionResult> RotateSecret(long id, CancellationToken ct) => OkResponse(await webhooks.RotateSecretAsync(OrgId, id, ct));

    [HttpPost("{id:long}/test")]
    public async Task<IActionResult> Test(long id, CancellationToken ct)
    {
        await webhooks.SendTestAsync(OrgId, id, ct);
        return Done("Test event queued.");
    }

    [HttpGet("{id:long}/deliveries")]
    public async Task<IActionResult> Deliveries(long id, [FromQuery] PagedQuery query, [FromQuery] WebhookDeliveryStatus? status, CancellationToken ct) =>
        OkResponse(await webhooks.ListDeliveriesAsync(OrgId, id, query, status, ct));

    [HttpPost("{id:long}/deliveries/{deliveryId:long}/send-again")]
    public async Task<IActionResult> SendAgain(long id, long deliveryId, CancellationToken ct)
    {
        await webhooks.SendAgainAsync(OrgId, id, deliveryId, ct);
        return Done("Queued again.");
    }
}
