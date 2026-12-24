using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Security;

public static class SecurityEvents
{
    public const string SignedIn = "sign_in.succeeded";
    public const string SignInFailed = "sign_in.failed";
    /// <summary>The wrong password that locked the account. Attempts while it is locked are not recorded.</summary>
    public const string AccountLocked = "sign_in.locked";
    public const string PasswordChanged = "password.changed";
    public const string PasswordReset = "password.reset";
    /// <summary>A replaced session token was used again, so every session of the person was ended.</summary>
    public const string SessionsRevoked = "session.revoked";
    public const string ApiKeyRefused = "api_key.refused";

    internal static SecuritySeverity SeverityOf(string type) => type switch
    {
        SignedIn => SecuritySeverity.Info,
        SessionsRevoked => SecuritySeverity.High,
        AccountLocked or ApiKeyRefused => SecuritySeverity.Medium,
        _ => SecuritySeverity.Low,
    };
}

/// <param name="IpAddress">Null when it was not recorded, e.g. because the event can't be tied to this organization alone.</param>
public sealed record SecurityEventDto(long Id, string Event, SecuritySeverity Severity, string? PersonName, string? ApiKeyName, string? Reason, string? IpAddress, string? UserAgent, DateTime OccurredAt);

/// <summary>Records sign-in, password and key events. The caller's next save writes them. Call it in the platform scope.</summary>
public interface ISecurityEventService
{
    /// <summary>A person opened a session in one organization. Only that organization sees it.</summary>
    Task RecordSignInAsync(long userId, long organizationId, CancellationToken ct = default);

    /// <summary>
    /// Something about the account itself, which belongs to no organization: every organization the person is a member of
    /// now gets its own row. With more than one, the rows have no address or browser, so none of them learns about the others.
    /// </summary>
    Task RecordAccountAsync(string type, long userId, CancellationToken ct = default);

    /// <summary>A wrong password or code, after <see cref="User.RecordFailedLogin"/> counted it.</summary>
    Task RecordFailureAsync(User user, CancellationToken ct = default);

    /// <summary>A known key was refused. At most one row an hour for each key, so a forgotten system can't fill the table.</summary>
    Task RecordRefusedKeyAsync(ApiKey key, string reason, CancellationToken ct = default);

    /// <summary>The organization's events, for its owner.</summary>
    Task<PagedResult<SecurityEventDto>> ListAsync(long organizationId, PagedQuery query, CancellationToken ct = default);
}

public sealed class SecurityEventService(IRepository<SecurityEvent> events, IRepository<OrganizationMembership> memberships, IRepository<User> users, IRepository<ApiKey> keys,
    IRequestContext request, IAccessService access, IEntitlementService entitlements, TimeProvider clock) : ISecurityEventService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task RecordSignInAsync(long userId, long organizationId, CancellationToken ct = default) => AddAsync(SecurityEvents.SignedIn, organizationId, userId, true, ct);

    public async Task RecordAccountAsync(string type, long userId, CancellationToken ct = default)
    {
        var ids = await memberships.Query().Where(m => m.UserId == userId && m.MembershipStatus == MembershipStatus.Active).Select(m => m.OrganizationId).ToListSafeAsync(ct);
        foreach (var id in ids) await AddAsync(type, id, userId, ids.Count == 1, ct);
        // The full record, for the platform only.
        if (ids.Count != 1) await AddAsync(type, null, userId, true, ct);
    }

    public Task RecordFailureAsync(User user, CancellationToken ct = default) =>
        RecordAccountAsync(user.IsLocked(Now) ? SecurityEvents.AccountLocked : SecurityEvents.SignInFailed, user.Id, ct);

    public async Task RecordRefusedKeyAsync(ApiKey key, string reason, CancellationToken ct = default)
    {
        var (since, org, id) = (Now.AddHours(-1), key.OrganizationId, key.Id);
        if (await events.Query().AnySafeAsync(e => e.OrganizationId == org && e.ApiKeyId == id && e.OccurredAt > since, ct)) return;
        await events.AddAsync(SecurityEvent.Create(org, null, id, SecurityEvents.ApiKeyRefused, SecurityEvents.SeverityOf(SecurityEvents.ApiKeyRefused), reason, request.IpAddress, null, Now), ct);
    }

    public async Task<PagedResult<SecurityEventDto>> ListAsync(long organizationId, PagedQuery query, CancellationToken ct = default)
    {
        if (!(await access.GetAsync(ct)).IsOwner) throw new ForbiddenException("Only the owner of the organization can see security events.");
        await entitlements.RequireAsync(organizationId, Features.AdvancedAudit, ct);
        var mine = events.Query().Where(e => e.OrganizationId == organizationId);
        var total = await mine.CountSafeAsync(ct);
        var page = await mine.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id).Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        var userIds = page.Where(e => e.UserId != null).Select(e => e.UserId!.Value).Distinct().ToList();
        var keyIds = page.Where(e => e.ApiKeyId != null).Select(e => e.ApiKeyId!.Value).Distinct().ToList();
        var people = (await users.Query().Where(u => userIds.Contains(u.Id)).ToListSafeAsync(ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        var keyNames = (await keys.Query().Where(k => k.OrganizationId == organizationId && keyIds.Contains(k.Id)).ToListSafeAsync(ct)).ToDictionary(k => k.Id, k => k.KeyName);
        return new PagedResult<SecurityEventDto>([.. page.Select(e => new SecurityEventDto(e.Id, e.EventType, e.Severity, e.UserId is { } u ? people.GetValueOrDefault(u) : null,
            e.ApiKeyId is { } k ? keyNames.GetValueOrDefault(k) : null, e.Reason, e.IpAddress, e.UserAgent, e.OccurredAt))], total, query.Page, query.Size);
    }

    private Task AddAsync(string type, long? organizationId, long userId, bool withOrigin, CancellationToken ct) => events.AddAsync(SecurityEvent.Create(organizationId, userId, null, type,
        SecurityEvents.SeverityOf(type), null, withOrigin ? request.IpAddress : null, withOrigin ? request.UserAgent : null, Now), ct);
}

/// <summary>Deletes old security events, because they hold addresses. The audit log itself is never deleted by the application.</summary>
public sealed class SecurityEventRetentionTask(IRetentionStore store, IOptions<AppOptions> options, TimeProvider clock) : IDailyTask
{
    public string Name => "security event retention";

    public Task RunAsync(CancellationToken ct = default) => options.Value.SecurityEventRetentionDays is > 0 and var days
        ? store.DeleteSecurityEventsBeforeAsync(clock.GetUtcNow().UtcDateTime.AddDays(-days), ct) : Task.CompletedTask;
}
