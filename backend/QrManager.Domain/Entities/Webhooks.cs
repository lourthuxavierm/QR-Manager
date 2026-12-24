using System.Text.Json;
using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

/// <summary>A customer's address that receives events. The signing secret is encrypted, not hashed: every request is signed with it.</summary>
public sealed class WebhookEndpoint : CreatedEntity, ITenantOwned
{
    public const int MaxPerOrganization = 10;
    /// <summary>After a rotation both secrets sign, so the receiver can change over without losing events.</summary>
    public static readonly TimeSpan OldSecretLifetime = TimeSpan.FromHours(24);

    private WebhookEndpoint() { }

    public long OrganizationId { get; private set; }
    public string EndpointUrl { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    /// <summary>JSON array of event names.</summary>
    public string SubscribedEvents { get; private set; } = "[]";
    public bool IsEnabled { get; private set; } = true;
    public string SecretProtected { get; private set; } = string.Empty;
    public string? PreviousSecretProtected { get; private set; }
    public DateTime? PreviousSecretExpiresAt { get; private set; }
    /// <summary>First failure since the last success. Changed only in the database, because several deliveries run at once.</summary>
    public DateTime? FailingSince { get; private set; }
    /// <summary>When the system turned it off after days of failures.</summary>
    public DateTime? TurnedOffAt { get; private set; }

    public static WebhookEndpoint Create(long organizationId, string url, string? description, IReadOnlyList<string> events, string secretProtected)
    {
        var endpoint = new WebhookEndpoint { OrganizationId = Guard.Id(organizationId, "Organization"), SecretProtected = Guard.Required(secretProtected, 1000, "Secret") };
        endpoint.Update(url, description, events, true);
        return endpoint;
    }

    public void Update(string url, string? description, IReadOnlyList<string> events, bool enabled)
    {
        EndpointUrl = Guard.Required(url, 2048, "Link");
        if (!EndpointUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("A webhook needs an https link.");
        Description = Guard.Optional(description, 160, "Description");
        if (events.Count == 0) throw new ArgumentException("Choose at least one event.");
        SubscribedEvents = JsonSerializer.Serialize(events);
        if (enabled && !IsEnabled) (FailingSince, TurnedOffAt) = (null, null);
        IsEnabled = enabled;
    }

    public IReadOnlyList<string> Events() => JsonSerializer.Deserialize<List<string>>(SubscribedEvents) ?? [];

    public void RotateSecret(string secretProtected, DateTime utcNow)
    {
        (PreviousSecretProtected, PreviousSecretExpiresAt) = (SecretProtected, utcNow.Add(OldSecretLifetime));
        SecretProtected = Guard.Required(secretProtected, 1000, "Secret");
    }

    /// <summary>The current secret and, for a day after a rotation, the one before it.</summary>
    public IReadOnlyList<string> SigningSecrets(DateTime utcNow) =>
        PreviousSecretProtected is { } old && PreviousSecretExpiresAt > utcNow ? [SecretProtected, old] : [SecretProtected];

    /// <summary>Same effect as the database update of the delivery store.</summary>
    public void SetFailingSince(DateTime? since) => FailingSince = since;

    public void TurnOff(DateTime utcNow) => (IsEnabled, TurnedOffAt) = (false, utcNow);
}

/// <summary>One event for one endpoint. Written in the same save as the change it describes, sent later by the delivery worker.</summary>
public sealed class WebhookDelivery : Entity, ITenantOwned
{
    /// <summary>Waits between attempts: 8 attempts over about 24 hours.</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
        [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(5), TimeSpan.FromHours(8), TimeSpan.FromHours(8)];

    private WebhookDelivery() { }

    public long OrganizationId { get; private set; }
    public long WebhookEndpointId { get; private set; }
    /// <summary>The same on every attempt, so the receiver can ignore repeats.</summary>
    public string EventId { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public WebhookDeliveryStatus Status { get; private set; }
    /// <summary>Attempts started, counted when a worker claims the row, so a crash can't repeat one for ever.</summary>
    public int AttemptNumber { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public string? LockedBy { get; private set; }
    public DateTime? LastAttemptAt { get; private set; }
    public int? ResponseStatus { get; private set; }
    public string? ResponseBody { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTime? DeliveredAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static WebhookDelivery Create(WebhookEndpoint endpoint, string eventId, string eventType, string payload, DateTime utcNow) => new()
    {
        OrganizationId = endpoint.OrganizationId, WebhookEndpointId = Guard.Id(endpoint.Id, "Webhook"), EventId = Guard.Required(eventId, 120, "Event ID"),
        EventType = Guard.Required(eventType, 80, "Event"), Payload = payload, NextAttemptAt = utcNow, CreatedAt = utcNow,
    };

    /// <summary>Same effect as the claim of the delivery store.</summary>
    public void Claim(string claimedBy, DateTime until) => (LockedBy, LockedUntil, AttemptNumber) = (claimedBy, until, AttemptNumber + 1);

    public void Succeed(int responseStatus, string? responseBody, DateTime utcNow)
    {
        Finish(WebhookDeliveryStatus.Succeeded, responseStatus, responseBody, null, utcNow);
        DeliveredAt = utcNow;
    }

    /// <summary>Plans the next attempt, or gives up after the last one. Returns true when it gave up.</summary>
    /// <param name="jitter">0 to 1: spreads retries of many deliveries that failed together.</param>
    public bool Fail(int? responseStatus, string? responseBody, string error, DateTime utcNow, double jitter)
    {
        var last = AttemptNumber > RetryDelays.Count;
        Finish(last ? WebhookDeliveryStatus.Failed : WebhookDeliveryStatus.Pending, responseStatus, responseBody, error, utcNow);
        if (!last) NextAttemptAt = utcNow + RetryDelays[Math.Max(AttemptNumber, 1) - 1] * (1 + 0.1 * jitter);
        return last;
    }

    /// <summary>Not sent: the endpoint is off or the plan has no webhooks.</summary>
    public void Cancel(string reason)
    {
        AttemptNumber = Math.Max(AttemptNumber - 1, 0); // the claim counted an attempt that did not happen
        Finish(WebhookDeliveryStatus.Cancelled, null, null, reason, LastAttemptAt);
    }

    public void SendAgain(DateTime utcNow)
    {
        if (Status == WebhookDeliveryStatus.Pending) throw new InvalidOperationException("This event is already waiting to be sent.");
        (Status, AttemptNumber, NextAttemptAt, DeliveredAt) = (WebhookDeliveryStatus.Pending, 0, utcNow, null);
    }

    private void Finish(WebhookDeliveryStatus status, int? responseStatus, string? responseBody, string? error, DateTime? attemptedAt)
    {
        (Status, ResponseStatus, ResponseBody, ErrorMessage, LastAttemptAt) = (status, responseStatus, responseBody, error, attemptedAt);
        (NextAttemptAt, LockedBy, LockedUntil) = (null, null, null);
    }
}
