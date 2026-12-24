using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.CodeRules;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.QrCodes;

public enum RedirectOutcome { Redirect, NotFound, Paused, Archived, Blocked, NotStarted, Ended, PasswordRequired, WrongPassword, TooManyAttempts, Unavailable }

/// <param name="Url">Only with <see cref="RedirectOutcome.Redirect"/>: no other outcome may reveal a link.</param>
/// <param name="Hint">The owner's password hint, when the password page is shown.</param>
public sealed record RedirectResult(RedirectOutcome Outcome, string? Url = null, string? Hint = null);

/// <param name="CountryCode">From the CDN's country header, when there is one. The IP address itself is never passed on.</param>
/// <param name="DomainOrganizationId">Owner of the custom host the visitor used: only its codes are served there. Null on our own hosts, 0 on an unknown host.</param>
public sealed record ScanRequest(string? UserAgent, string? Referrer, string? CountryCode, bool IsPrefetch, string? AcceptLanguage = null, long? DomainOrganizationId = null);

public interface IRedirectService
{
    Task<RedirectResult> ResolveAsync(string shortCode, ScanRequest request, CancellationToken ct = default);
    /// <summary>A submitted password page. <paramref name="addressKey"/> is used only to limit wrong passwords.</summary>
    Task<RedirectResult> UnlockAsync(string shortCode, string? password, string addressKey, ScanRequest request, CancellationToken ct = default);
}

/// <summary>
/// Public lookup of a short link. Redirects do not depend on the subscription: a printed code and its rules keep working when
/// a plan lapses (ADR-0004, ADR-0010). Scans are queued, so analytics can never slow down or break a redirect. A scan counts
/// once, when the visitor is sent to the code's destination; a password page or a closed schedule does not count.
/// </summary>
public sealed class RedirectService(IRepository<QrCode> codes, IRepository<Organization> organizations, ICodeRuleResolver rules, CodePasswordGuard guard,
    IPasswordHasher hasher, ITenantScope tenantScope, IScanQueue queue, TimeProvider clock) : IRedirectService
{
    private sealed record PasswordAttempt(string Password, string AddressKey)
    {
        public override string ToString() => nameof(PasswordAttempt);
    }

    public Task<RedirectResult> ResolveAsync(string shortCode, ScanRequest request, CancellationToken ct = default) => FollowAsync(shortCode, request, null, ct);

    public Task<RedirectResult> UnlockAsync(string shortCode, string? password, string addressKey, ScanRequest request, CancellationToken ct = default) =>
        FollowAsync(shortCode, request, string.IsNullOrEmpty(password) ? null : new PasswordAttempt(password, addressKey), ct);

    private async Task<RedirectResult> FollowAsync(string shortCode, ScanRequest request, PasswordAttempt? attempt, CancellationToken ct)
    {
        if (shortCode.Length is 0 or > 50 || !shortCode.All(char.IsAsciiLetterOrDigit)) return new(RedirectOutcome.NotFound);
        using var _ = tenantScope.EnterPlatform();
        var code = await codes.Query().FirstOrDefaultSafeAsync(c => c.ShortCode == shortCode, ct);
        // Before anything else, so a customer's host never says whether another organization's code exists.
        if (code is null || (request.DomainOrganizationId is { } owner && code.OrganizationId != owner)) return new(RedirectOutcome.NotFound);
        var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == code.OrganizationId, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var access = await rules.CheckAccessAsync(code, organization, now, ct);
        if (access.Stop is { } stop) return new(stop.Outcome, stop.Url);
        if (access.Password is { } protection && Refuse(protection, attempt) is { } refused) return refused;

        var (client, country, timezone) = (ClientInfo.Parse(request.UserAgent), Country(request.CountryCode), organization?.Timezone ?? "UTC");
        var decision = await rules.ChooseDestinationAsync(code,
            new Visitor(client.Device, client.OperatingSystem, country, CodeRuleEvaluator.Language(request.AcceptLanguage), Organization.LocalTime(timezone, now)), ct);
        if (decision.Outcome != RedirectOutcome.Redirect) return new(decision.Outcome);

        queue.TryEnqueue(ScanEvent.Create(code.OrganizationId, code.Id, now, client.Device, client.Browser, client.OperatingSystem,
            country, ReferrerDomain(request.Referrer), client.IsBot || request.IsPrefetch), Organization.LocalDate(timezone, now));
        return new(RedirectOutcome.Redirect, decision.Url);
    }

    /// <summary>Null when the password is right.</summary>
    private RedirectResult? Refuse(QrPasswordSetting protection, PasswordAttempt? attempt)
    {
        if (attempt is null) return new(RedirectOutcome.PasswordRequired, Hint: protection.Hint);
        if (!guard.TryBegin(attempt.AddressKey, protection.QrCodeId)) return new(RedirectOutcome.TooManyAttempts);
        if (attempt.Password.Length > CodeRuleService.MaxPassword || !hasher.VerifyPassword(protection.PasswordHash, attempt.Password))
            return new(RedirectOutcome.WrongPassword, Hint: protection.Hint);
        guard.Succeeded(attempt.AddressKey, protection.QrCodeId);
        return null;
    }

    private static string? Country(string? value) => value is { Length: 2 } && value.All(char.IsAsciiLetter) && !value.Equals("XX", StringComparison.OrdinalIgnoreCase) ? value.ToUpperInvariant() : null;

    private static string? ReferrerDomain(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length is > 0 and <= 255 ? uri.Host.ToLowerInvariant() : null;
}
