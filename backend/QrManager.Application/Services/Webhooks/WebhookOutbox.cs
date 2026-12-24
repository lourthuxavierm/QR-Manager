using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Billing;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Webhooks;

public interface IWebhookOutbox
{
    /// <summary>
    /// Adds deliveries for an audited change. The caller's next save writes them together with the change, so an event is
    /// never sent for a change that was rolled back. Without a subscribed endpoint it costs one small query per request.
    /// </summary>
    Task AddAuditedAsync(long organizationId, string action, long? entityId, object? oldValues, object? newValues, CancellationToken ct = default);

    /// <summary>Adds one event for the given endpoints.</summary>
    Task AddAsync(IReadOnlyList<WebhookEndpoint> endpoints, string eventId, string type, JsonObject data, CancellationToken ct = default);
}

public sealed class WebhookOutbox(IRepository<WebhookEndpoint> endpoints, IRepository<WebhookDelivery> deliveries, IEntitlementService entitlements,
    TimeProvider clock, ILogger<WebhookOutbox> logger) : IWebhookOutbox
{
    private readonly Dictionary<long, List<WebhookEndpoint>> _enabled = [];

    public async Task AddAuditedAsync(long organizationId, string action, long? entityId, object? oldValues, object? newValues, CancellationToken ct = default)
    {
        if (!WebhookEvents.IsPublic(action)) return;
        if (!_enabled.TryGetValue(organizationId, out var enabled))
            _enabled[organizationId] = enabled = await endpoints.Query().Where(e => e.OrganizationId == organizationId && e.IsEnabled).ToListSafeAsync(ct);
        if (enabled.Count == 0) return;
        if (entityId is not > 0)
        {
            logger.LogError("The webhook event for {Action} was skipped: save the record before auditing it, so its ID is known.", action);
            return;
        }

        if (WebhookEvents.FromAudit(action, entityId.Value, oldValues, newValues) is not { } found) return;
        var targets = enabled.Where(e => e.Events().Contains(found.Type)).ToList();
        if (targets.Count == 0 || !(await entitlements.GetAsync(organizationId, ct)).Allows(Features.Webhooks)) return;
        await AddAsync(targets, NewEventId(), found.Type, found.Data, ct);
    }

    public async Task AddAsync(IReadOnlyList<WebhookEndpoint> targets, string eventId, string type, JsonObject data, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var endpoint in targets)
            await deliveries.AddAsync(WebhookDelivery.Create(endpoint, eventId, type, WebhookEvents.Payload(eventId, type, endpoint.OrganizationId, now, data), now), ct);
    }

    public static string NewEventId() => $"evt_{Guid.CreateVersion7():N}";
}
