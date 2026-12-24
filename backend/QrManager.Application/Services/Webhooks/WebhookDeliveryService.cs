using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Webhooks;

public interface IWebhookDeliveryService
{
    /// <summary>Sends one delivery that <paramref name="claimedBy"/> holds and writes down what happened. Runs in the platform scope.</summary>
    Task DeliverAsync(long deliveryId, string claimedBy, CancellationToken ct = default);
}

public sealed class WebhookDeliveryService(IRepository<WebhookDelivery> deliveries, IRepository<WebhookEndpoint> endpoints, IRepository<OrganizationMembership> memberships, IRepository<User> users,
    IWebhookStore store, IWebhookSender sender, ISecretProtector protector, IEntitlementService entitlements, IUnitOfWork unitOfWork, IAuditLogService audit, IEmailSender email,
    IOptions<AppOptions> options, TimeProvider clock, ILogger<WebhookDeliveryService> logger) : IWebhookDeliveryService
{
    /// <summary>An endpoint that gave no success for this long is turned off when a delivery runs out of attempts.</summary>
    public static readonly TimeSpan TurnOffAfter = TimeSpan.FromDays(3);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task DeliverAsync(long deliveryId, string claimedBy, CancellationToken ct = default)
    {
        var delivery = await deliveries.Query().FirstOrDefaultSafeAsync(d => d.Id == deliveryId && d.LockedBy == claimedBy && d.Status == WebhookDeliveryStatus.Pending, ct);
        if (delivery is null) return;
        var endpoint = await endpoints.Query().FirstOrDefaultSafeAsync(e => e.Id == delivery.WebhookEndpointId, ct);
        if (endpoint is null) return;

        var allowed = (await entitlements.GetAsync(endpoint.OrganizationId, ct)).Allows(Features.Webhooks);
        if (!endpoint.IsEnabled || !allowed)
        {
            delivery.Cancel(allowed ? "Not sent: the webhook is off." : "Not sent: the plan doesn't include webhooks.");
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        var response = await SendAsync(endpoint, delivery, ct);
        if (response.Status is >= 200 and < 300)
        {
            delivery.Succeed(response.Status.Value, response.Body, Now);
            await unitOfWork.SaveChangesAsync(ct);
            if (endpoint.FailingSince is not null) await store.SetFailingAsync(endpoint.Id, false, ct);
            return;
        }

        var error = response.Error ?? (response.Status is >= 300 and < 400 ? $"The server answered {response.Status}. Redirects are not followed." : $"The server answered {response.Status}.");
        var gaveUp = delivery.Fail(response.Status, response.Body, error, Now, Random.Shared.NextDouble());
        await unitOfWork.SaveChangesAsync(ct);
        await store.SetFailingAsync(endpoint.Id, true, ct);
        if (gaveUp && await store.TurnOffFailingAsync(endpoint.Id, Now - TurnOffAfter, ct)) await TellOwnerAsync(endpoint, ct);
    }

    private async Task<WebhookResponse> SendAsync(WebhookEndpoint endpoint, WebhookDelivery delivery, CancellationToken ct)
    {
        try
        {
            var secrets = endpoint.SigningSecrets(Now).Select(s => protector.Unprotect(s, WebhookService.SecretPurpose(endpoint.OrganizationId))).ToList();
            return await sender.SendAsync(endpoint.EndpointUrl, delivery.Payload, new Dictionary<string, string>
            {
                [WebhookSignature.Header] = WebhookSignature.Create(secrets, delivery.Payload, clock.GetUtcNow()),
                ["QrManager-Event-Id"] = delivery.EventId, ["QrManager-Event-Type"] = delivery.EventType,
            }, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Our own fault, e.g. a changed encryption key. It counts as an attempt, or the row would come back for ever.
            logger.LogError(ex, "Webhook delivery {DeliveryId} could not be prepared or sent.", delivery.Id);
            return new WebhookResponse(null, null, "We could not send this event. Contact support if it goes on.");
        }
    }

    private async Task TellOwnerAsync(WebhookEndpoint endpoint, CancellationToken ct)
    {
        await audit.RecordAsync(endpoint.OrganizationId, "webhook.turned_off", "webhook", endpoint.Id, newValues: new { reason = "Deliveries failed for several days" }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        var ownerId = await memberships.Query().Where(m => m.OrganizationId == endpoint.OrganizationId && m.IsOwner).Select(m => m.UserId).FirstOrDefaultSafeAsync(ct);
        if (await users.Query().FirstOrDefaultSafeAsync(u => u.Id == ownerId, ct) is not { } owner) return;
        try
        {
            await email.SendAsync(owner.Email, "A webhook was turned off",
                $"Hello {owner.DisplayName},\n\nWe could not deliver events to {new Uri(endpoint.EndpointUrl).Host} for several days, so we turned this webhook off. "
                + $"Your QR codes are not affected.\n\nCheck the server, then turn the webhook on again: {options.Value.WebBaseUrl.TrimEnd('/')}/webhooks", ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "The owner of organization {OrganizationId} could not be told that webhook {WebhookId} was turned off.", endpoint.OrganizationId, endpoint.Id);
        }
    }
}
