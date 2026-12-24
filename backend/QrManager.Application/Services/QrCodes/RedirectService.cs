using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Analytics;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.QrCodes;

public enum RedirectOutcome { Redirect, NotFound, Paused, Archived, Blocked }

public sealed record RedirectResult(RedirectOutcome Outcome, string? Url = null);

/// <param name="CountryCode">From the CDN's country header, when there is one. The IP address itself is never passed on.</param>
/// <param name="DomainOrganizationId">Owner of the custom host the visitor used: only its codes are served there. Null on our own hosts, 0 on an unknown host.</param>
public sealed record ScanRequest(string? UserAgent, string? Referrer, string? CountryCode, bool IsPrefetch, long? DomainOrganizationId = null);

public interface IRedirectService
{
    Task<RedirectResult> ResolveAsync(string shortCode, ScanRequest request, CancellationToken ct = default);
}

/// <summary>
/// Public lookup of a short link. Redirects do not depend on the subscription: a printed code keeps working when a plan
/// lapses (ADR-0004). Scans are queued, so analytics can never slow down or break a redirect.
/// </summary>
public sealed class RedirectService(IRepository<QrCode> codes, IRepository<QrDestination> destinations, IRepository<Organization> organizations,
    IDestinationPolicy policy, ITenantScope tenantScope, IScanQueue queue, TimeProvider clock) : IRedirectService
{
    public async Task<RedirectResult> ResolveAsync(string shortCode, ScanRequest request, CancellationToken ct = default)
    {
        if (shortCode.Length is 0 or > 50 || !shortCode.All(char.IsAsciiLetterOrDigit)) return new(RedirectOutcome.NotFound);
        using var _ = tenantScope.EnterPlatform();
        var code = await codes.Query().FirstOrDefaultSafeAsync(c => c.ShortCode == shortCode, ct);
        if (code is null || (request.DomainOrganizationId is { } owner && code.OrganizationId != owner)) return new(RedirectOutcome.NotFound);
        var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == code.OrganizationId, ct);
        if (code.LifecycleStatus == QrLifecycleStatus.Blocked || organization?.RecordStatus == RecordStatus.Blocked) return new(RedirectOutcome.Blocked);
        if (code.LifecycleStatus == QrLifecycleStatus.Archived) return new(RedirectOutcome.Archived);
        if (code.LifecycleStatus == QrLifecycleStatus.Paused) return new(RedirectOutcome.Paused);

        var destination = await destinations.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == code.OrganizationId && d.QrCodeId == code.Id && d.IsCurrent, ct);
        if (destination is null) return new(RedirectOutcome.NotFound);
        // Checked again on every scan: a domain may be blocked after the code was printed.
        if (await policy.IsBlockedAsync(destination.DestinationUrl, ct)) return new(RedirectOutcome.Blocked);

        var now = clock.GetUtcNow().UtcDateTime;
        var client = ClientInfo.Parse(request.UserAgent);
        queue.TryEnqueue(ScanEvent.Create(code.OrganizationId, code.Id, now, client.Device, client.Browser, client.OperatingSystem,
            Country(request.CountryCode), ReferrerDomain(request.Referrer), client.IsBot || request.IsPrefetch),
            Organization.LocalDate(organization?.Timezone ?? "UTC", now));
        return new(RedirectOutcome.Redirect, destination.DestinationUrl);
    }

    private static string? Country(string? value) => value is { Length: 2 } && value.All(char.IsAsciiLetter) && !value.Equals("XX", StringComparison.OrdinalIgnoreCase) ? value.ToUpperInvariant() : null;

    private static string? ReferrerDomain(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length is > 0 and <= 255 ? uri.Host.ToLowerInvariant() : null;
}
