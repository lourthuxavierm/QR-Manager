using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Tests.TestSupport;

/// <summary>The rules of the SQL in <c>WebhookStore</c>, on in-memory tables.</summary>
public sealed class InMemoryWebhookStore(InMemoryDatabase database, TimeProvider clock) : IWebhookStore
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task<IReadOnlyList<long>> ClaimAsync(string claimedBy, int count, int perOrganization, TimeSpan lease, CancellationToken ct = default)
    {
        lock (database.Gate)
        {
            var due = database.Table<WebhookDelivery>().Where(d => d.Status == WebhookDeliveryStatus.Pending && d.NextAttemptAt <= Now).ToList();
            bool Held(WebhookDelivery d) => d.LockedUntil > Now;
            var claimed = due.GroupBy(d => d.OrganizationId).SelectMany(g => g.OrderByDescending(Held).ThenBy(d => d.NextAttemptAt).ThenBy(d => d.Id).Take(perOrganization))
                .Where(d => !Held(d)).OrderBy(d => d.NextAttemptAt).ThenBy(d => d.Id).Take(count).ToList();
            foreach (var delivery in claimed) delivery.Claim(claimedBy, Now.Add(lease));
            return Task.FromResult<IReadOnlyList<long>>([.. claimed.Select(d => d.Id)]);
        }
    }

    public Task SetFailingAsync(long endpointId, bool failing, CancellationToken ct = default)
    {
        var endpoint = Find(endpointId);
        endpoint.SetFailingSince(failing ? endpoint.FailingSince ?? Now : null);
        return Task.CompletedTask;
    }

    public Task<bool> TurnOffFailingAsync(long endpointId, DateTime failingBefore, CancellationToken ct = default)
    {
        var endpoint = Find(endpointId);
        if (!endpoint.IsEnabled || !(endpoint.FailingSince <= failingBefore)) return Task.FromResult(false);
        endpoint.TurnOff(Now);
        return Task.FromResult(true);
    }

    private WebhookEndpoint Find(long id)
    {
        lock (database.Gate) return database.Table<WebhookEndpoint>().Single(e => e.Id == id);
    }
}

public sealed class InMemoryRetentionStore(InMemoryDatabase database) : IRetentionStore
{
    public Task<int> DeleteWebhookDeliveriesBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default) => Delete<WebhookDelivery>(d => d.CreatedAt < cutoffUtc);
    public Task<int> DeleteSecurityEventsBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default) => Delete<SecurityEvent>(e => e.OccurredAt < cutoffUtc);

    private Task<int> Delete<T>(Predicate<T> match) where T : class
    {
        lock (database.Gate) return Task.FromResult(database.Table<T>().RemoveAll(match));
    }
}
