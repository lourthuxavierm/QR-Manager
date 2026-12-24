using QrManager.Domain.Common;

namespace QrManager.Domain.Entities;

/// <summary>One request made with an API key. Holds the route template, never the address, its values or the query string.</summary>
public sealed class ApiUsageLog : Entity, ITenantOwned
{
    private ApiUsageLog() { }

    public long OrganizationId { get; private set; }
    public long ApiKeyId { get; private set; }
    public string HttpMethod { get; private set; } = string.Empty;
    public string Endpoint { get; private set; } = string.Empty;
    public int ResponseStatus { get; private set; }
    public int DurationMs { get; private set; }
    public string? RequestId { get; private set; }
    public DateTime OccurredAt { get; private set; }
    /// <summary>Calendar day in the organization's time zone.</summary>
    public DateOnly UsageDate { get; private set; }

    public static ApiUsageLog Create(long organizationId, long apiKeyId, string method, string endpoint, int status, int durationMs, string? requestId, DateTime occurredAt, DateOnly usageDate) => new()
    {
        OrganizationId = organizationId, ApiKeyId = apiKeyId, HttpMethod = method, Endpoint = endpoint[..Math.Min(endpoint.Length, 300)], ResponseStatus = status,
        DurationMs = Math.Max(durationMs, 0), RequestId = requestId?[..Math.Min(requestId.Length, 100)], OccurredAt = occurredAt, UsageDate = usageDate,
    };
}
