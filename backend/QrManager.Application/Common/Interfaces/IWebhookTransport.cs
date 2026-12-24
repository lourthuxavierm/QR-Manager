namespace QrManager.Application.Common.Interfaces;

/// <summary>Delivery steps that several workers and requests do at once, so the database decides them in one statement each.</summary>
public interface IWebhookStore
{
    /// <summary>Takes due deliveries that no other worker holds and counts an attempt. One organization never holds more than <paramref name="perOrganization"/>.</summary>
    Task<IReadOnlyList<long>> ClaimAsync(string claimedBy, int count, int perOrganization, TimeSpan lease, CancellationToken ct = default);

    /// <summary>Remembers the first failure since the last success, or forgets it.</summary>
    Task SetFailingAsync(long endpointId, bool failing, CancellationToken ct = default);

    /// <summary>Turns an endpoint off when it has failed since before <paramref name="failingBefore"/>. True for exactly one caller.</summary>
    Task<bool> TurnOffFailingAsync(long endpointId, DateTime failingBefore, CancellationToken ct = default);
}

/// <summary>Bulk deletes of the daily retention jobs.</summary>
public interface IRetentionStore
{
    Task<int> DeleteWebhookDeliveriesBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default);
    Task<int> DeleteSecurityEventsBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default);
}

/// <param name="Status">Null when no HTTP answer arrived; <paramref name="Error"/> then says why.</param>
/// <param name="Body">Start of the answer, at most 1 KB.</param>
public sealed record WebhookResponse(int? Status, string? Body, string? Error);

/// <summary>Sends one request to a customer's server. Refuses private addresses when it connects, follows no redirects, and never throws for a failed request.</summary>
public interface IWebhookSender
{
    Task<WebhookResponse> SendAsync(string url, string body, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default);
}
