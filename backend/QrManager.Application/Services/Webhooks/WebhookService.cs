using System.Text.Json.Nodes;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Webhooks;

/// <param name="TurnedOffByFailures">Set when we turned it off after days of failed deliveries.</param>
/// <param name="OldSecretUntil">After a rotation: until when the old secret still signs too.</param>
public sealed record WebhookDto(long Id, string Url, string? Description, IReadOnlyList<string> Events, bool IsEnabled, DateTime? FailingSince, DateTime? TurnedOffByFailures, DateTime? OldSecretUntil, DateTime CreatedAt);
/// <param name="IncludedInPlan">False after a plan ended: the webhooks stay listed but nothing is sent.</param>
public sealed record WebhookListDto(bool IncludedInPlan, IReadOnlyList<WebhookDto> Webhooks);
public sealed record SaveWebhookRequest(string Url, List<string> Events, string? Description = null, bool IsEnabled = true);
/// <param name="Secret">Shown once. It can't be read again.</param>
public sealed record WebhookSecretDto(WebhookDto Webhook, string Secret);
public sealed record WebhookDeliveryDto(long Id, string EventId, string EventType, WebhookDeliveryStatus Status, int Attempts, int? ResponseStatus, string? ResponseBody, string? Error,
    string Payload, DateTime CreatedAt, DateTime? LastAttemptAt, DateTime? NextAttemptAt);

public interface IWebhookService
{
    Task<WebhookListDto> ListAsync(long organizationId, CancellationToken ct = default);
    Task<WebhookSecretDto> CreateAsync(long organizationId, SaveWebhookRequest request, CancellationToken ct = default);
    Task<WebhookDto> UpdateAsync(long organizationId, long id, SaveWebhookRequest request, CancellationToken ct = default);
    Task DeleteAsync(long organizationId, long id, CancellationToken ct = default);
    Task<WebhookSecretDto> RotateSecretAsync(long organizationId, long id, CancellationToken ct = default);
    Task SendTestAsync(long organizationId, long id, CancellationToken ct = default);
    Task<PagedResult<WebhookDeliveryDto>> ListDeliveriesAsync(long organizationId, long id, PagedQuery query, WebhookDeliveryStatus? status, CancellationToken ct = default);
    Task SendAgainAsync(long organizationId, long id, long deliveryId, CancellationToken ct = default);
}

public sealed class WebhookService(IRepository<WebhookEndpoint> endpoints, IRepository<WebhookDelivery> deliveries, IWebhookOutbox outbox, ISecretProtector protector,
    IDestinationPolicy policy, IEntitlementService entitlements, IAccessService access, IUnitOfWork unitOfWork, IAuditLogService audit, TimeProvider clock) : IWebhookService
{
    public const string Permission = "webhooks.manage";
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Binds an encrypted secret to its organization.</summary>
    public static string SecretPurpose(long organizationId) => $"webhook-signing-{organizationId}";

    public async Task<WebhookListDto> ListAsync(long organizationId, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        var all = await endpoints.Query().Where(e => e.OrganizationId == organizationId).OrderBy(e => e.Id).ToListSafeAsync(ct);
        return new WebhookListDto((await entitlements.GetAsync(organizationId, ct)).Allows(Features.Webhooks), [.. all.Select(Map)]);
    }

    public async Task<WebhookSecretDto> CreateAsync(long organizationId, SaveWebhookRequest request, CancellationToken ct = default)
    {
        await RequireAccessAsync(ct);
        await entitlements.RequireAsync(organizationId, Features.Webhooks, ct);
        var (url, events) = (await CheckUrlAsync(request.Url, ct), CheckEvents(request.Events));
        var secret = NewSecret();
        var endpoint = await unitOfWork.InTransactionAsync(async () =>
        {
            if (await endpoints.Query().Where(e => e.OrganizationId == organizationId).CountSafeAsync(ct) >= WebhookEndpoint.MaxPerOrganization)
                throw new AppException($"You can have up to {WebhookEndpoint.MaxPerOrganization} webhooks. Delete one first.");
            var created = WebhookEndpoint.Create(organizationId, url, request.Description, events, protector.Protect(secret, SecretPurpose(organizationId)));
            await endpoints.AddAsync(created, ct);
            await unitOfWork.SaveChangesAsync(ct);
            await audit.RecordAsync(organizationId, "webhook.created", "webhook", created.Id, newValues: Audited(created), ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return created;
        }, $"webhooks:{organizationId}", ct);
        return new WebhookSecretDto(Map(endpoint), secret);
    }

    public async Task<WebhookDto> UpdateAsync(long organizationId, long id, SaveWebhookRequest request, CancellationToken ct = default)
    {
        var endpoint = await FindAsync(organizationId, id, ct);
        // After the plan ended a webhook can still be turned off, but not used.
        if (request.IsEnabled) await entitlements.RequireAsync(organizationId, Features.Webhooks, ct);
        var before = Audited(endpoint);
        endpoint.Update(await CheckUrlAsync(request.Url, ct), request.Description, CheckEvents(request.Events), request.IsEnabled);
        await audit.RecordAsync(organizationId, "webhook.updated", "webhook", id, before, Audited(endpoint), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(endpoint);
    }

    public async Task DeleteAsync(long organizationId, long id, CancellationToken ct = default)
    {
        var endpoint = await FindAsync(organizationId, id, ct);
        endpoints.Remove(endpoint); // its deliveries go with it
        await audit.RecordAsync(organizationId, "webhook.deleted", "webhook", id, Audited(endpoint), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<WebhookSecretDto> RotateSecretAsync(long organizationId, long id, CancellationToken ct = default)
    {
        var endpoint = await FindAsync(organizationId, id, ct);
        await entitlements.RequireAsync(organizationId, Features.Webhooks, ct);
        var secret = NewSecret();
        endpoint.RotateSecret(protector.Protect(secret, SecretPurpose(organizationId)), Now);
        await audit.RecordAsync(organizationId, "webhook.secret_rotated", "webhook", id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new WebhookSecretDto(Map(endpoint), secret);
    }

    public async Task SendTestAsync(long organizationId, long id, CancellationToken ct = default)
    {
        var endpoint = await RequireUsableAsync(organizationId, id, ct);
        if (await deliveries.Query().AnySafeAsync(d => d.OrganizationId == organizationId && d.WebhookEndpointId == id && d.EventType == WebhookEvents.Test && d.Status == WebhookDeliveryStatus.Pending, ct))
            throw new ConflictException("A test event is already waiting to be sent. Look at the deliveries.");
        await outbox.AddAsync([endpoint], WebhookOutbox.NewEventId(), WebhookEvents.Test, new JsonObject { ["message"] = "This is a test event." }, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<WebhookDeliveryDto>> ListDeliveriesAsync(long organizationId, long id, PagedQuery query, WebhookDeliveryStatus? status, CancellationToken ct = default)
    {
        await FindAsync(organizationId, id, ct);
        var filtered = deliveries.Query().Where(d => d.OrganizationId == organizationId && d.WebhookEndpointId == id);
        if (status is { } wanted) filtered = filtered.Where(d => d.Status == wanted);
        var total = await filtered.CountSafeAsync(ct);
        var page = await filtered.OrderByDescending(d => d.Id).Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        return new PagedResult<WebhookDeliveryDto>([.. page.Select(d => new WebhookDeliveryDto(d.Id, d.EventId, d.EventType, d.Status, d.AttemptNumber, d.ResponseStatus, d.ResponseBody,
            d.ErrorMessage, d.Payload, d.CreatedAt, d.LastAttemptAt, d.NextAttemptAt))], total, query.Page, query.Size);
    }

    public async Task SendAgainAsync(long organizationId, long id, long deliveryId, CancellationToken ct = default)
    {
        await RequireUsableAsync(organizationId, id, ct);
        var delivery = await deliveries.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == organizationId && d.WebhookEndpointId == id && d.Id == deliveryId, ct)
            ?? throw new NotFoundException("Delivery not found.");
        delivery.SendAgain(Now);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>A webhook carries events of every branch, so a role limited to a branch can't manage it.</summary>
    private async Task RequireAccessAsync(CancellationToken ct)
    {
        if (!(await access.GetAsync(ct)).Covers(Permission, null)) throw new ForbiddenException("Webhooks carry events of the whole organization. Your role covers only some branches.");
    }

    private async Task<WebhookEndpoint> FindAsync(long organizationId, long id, CancellationToken ct)
    {
        await RequireAccessAsync(ct);
        return await endpoints.Query().FirstOrDefaultSafeAsync(e => e.OrganizationId == organizationId && e.Id == id, ct) ?? throw new NotFoundException("Webhook not found.");
    }

    private async Task<WebhookEndpoint> RequireUsableAsync(long organizationId, long id, CancellationToken ct)
    {
        var endpoint = await FindAsync(organizationId, id, ct);
        await entitlements.RequireAsync(organizationId, Features.Webhooks, ct);
        return endpoint.IsEnabled ? endpoint : throw new AppException("This webhook is off. Turn it on first.");
    }

    /// <summary>Early, readable checks. The sender repeats the address check when it connects, because a name can change its address later.</summary>
    private async Task<string> CheckUrlAsync(string? value, CancellationToken ct)
    {
        var uri = new Uri(DestinationUrl.Normalize(value));
        if (uri.Scheme != Uri.UriSchemeHttps) throw new AppException("A webhook needs an https link.");
        if (uri.Port != 443) throw new AppException("Webhooks are sent to port 443 only. Remove the port from the link.");
        if (uri.HostNameType != UriHostNameType.Dns) throw new AppException("Use a domain name, not an IP address.");
        if (uri.Fragment.Length > 0) throw new AppException("Remove the part after # from the link.");
        if (await policy.IsBlockedAsync(uri.AbsoluteUri, ct)) throw new AppException("This website is blocked for safety reasons.");
        return uri.AbsoluteUri;
    }

    private static List<string> CheckEvents(List<string>? events)
    {
        var wanted = (events ?? []).Distinct().ToList();
        if (wanted.Count == 0) throw new AppException("Choose at least one event.");
        if (wanted.FirstOrDefault(e => WebhookEvents.All.All(known => known.Type != e)) is { } unknown) throw new AppException($"Unknown event \"{unknown}\".");
        return [.. WebhookEvents.All.Select(e => e.Type).Where(wanted.Contains)];
    }

    private static string NewSecret() => "whsec_" + SecureTokens.NewToken();

    /// <summary>The query part of the link may hold a token, so the audit log gets the link without it.</summary>
    private static object Audited(WebhookEndpoint e) => new { url = e.EndpointUrl.Split('?')[0], e.Description, events = e.Events(), enabled = e.IsEnabled };

    private WebhookDto Map(WebhookEndpoint e) => new(e.Id, e.EndpointUrl, e.Description, e.Events(), e.IsEnabled, e.FailingSince, e.TurnedOffAt, e.PreviousSecretExpiresAt > Now ? e.PreviousSecretExpiresAt : null, e.CreatedAt);
}
