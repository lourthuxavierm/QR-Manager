using System.Text;
using System.Text.Json;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Webhooks;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Security;

/// <param name="ActorName">A person's or an API key's name. Null for jobs and for the platform team.</param>
/// <param name="IpAddress">With <paramref name="UserAgent"/> and <paramref name="RequestId"/>, only on plans with the extended audit log.</param>
public sealed record AuditLogDto(long Id, string Action, string EntityType, long? EntityId, string? ActorName, string? OldValues, string? NewValues, DateTime OccurredAt,
    AuditActorType? ActorType = null, string? IpAddress = null, string? UserAgent = null, string? RequestId = null);

/// <param name="Group">Start of the action code: "qr", "billing".</param>
/// <param name="From">With <paramref name="To"/> (not included) and <paramref name="PersonId"/>, only on plans with the extended audit log.</param>
public sealed record AuditFilter(string? EntityType = null, long? EntityId = null, string? Group = null, DateTime? From = null, DateTime? To = null, long? PersonId = null)
{
    public bool NeedsAdvanced => From is not null || To is not null || PersonId is not null;
}

public sealed record AuditPersonDto(long Id, string Name);
/// <param name="Security">The caller may open the security events.</param>
public sealed record AuditOptionsDto(bool Advanced, bool Security, int ExportLimit, IReadOnlyList<AuditPersonDto> People);

public interface IAuditLogService
{
    /// <summary>
    /// Adds an audit row, and the webhook events that belong to it; the caller's next save writes them with the change.
    /// Never pass secrets. Save a new record first, so <paramref name="entityId"/> is known.
    /// </summary>
    Task RecordAsync(long organizationId, string action, string entityType, long? entityId, object? oldValues = null, object? newValues = null, long? actorUserId = null, CancellationToken ct = default);
    Task<PagedResult<AuditLogDto>> ListAsync(long organizationId, PagedQuery query, AuditFilter filter, CancellationToken ct = default);
    /// <summary>What the caller can use on the audit page.</summary>
    Task<AuditOptionsDto> GetOptionsAsync(long organizationId, CancellationToken ct = default);
    /// <summary>The newest matching rows as CSV. The export is audited too.</summary>
    Task<FileResult> ExportAsync(long organizationId, string? search, AuditFilter filter, CancellationToken ct = default);
}

public sealed class AuditLogService(IRepository<AuditLog> logs, IRepository<User> users, IRepository<ApiKey> keys, IRepository<OrganizationMembership> memberships, ICurrentUserService currentUser,
    IRequestContext request, IWebhookOutbox webhooks, IAccessService access, IEntitlementService entitlements, IUnitOfWork unitOfWork, TimeProvider clock) : IAuditLogService
{
    public const int ExportLimit = 10_000;
    private const string Permission = "audit.view";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task RecordAsync(long organizationId, string action, string entityType, long? entityId, object? oldValues = null, object? newValues = null, long? actorUserId = null, CancellationToken ct = default)
    {
        await logs.AddAsync(AuditLog.Create(organizationId, SourceFor(organizationId, actorUserId), action, entityType, entityId,
            Serialize(oldValues), Serialize(newValues), clock.GetUtcNow().UtcDateTime), ct);
        await webhooks.AddAuditedAsync(organizationId, action, entityId, oldValues, newValues, ct);
    }

    public async Task<PagedResult<AuditLogDto>> ListAsync(long organizationId, PagedQuery query, AuditFilter filter, CancellationToken ct = default)
    {
        var filtered = await FilterAsync(organizationId, query.Term, filter, ct);
        var total = await filtered.CountSafeAsync(ct);
        var page = await filtered.OrderByDescending(l => l.OccurredAt).ThenByDescending(l => l.Id)
            .Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        return new PagedResult<AuditLogDto>(await MapAsync(organizationId, page, await IsAdvancedAsync(organizationId, ct), ct), total, query.Page, query.Size);
    }

    public async Task<AuditOptionsDto> GetOptionsAsync(long organizationId, CancellationToken ct = default)
    {
        var advanced = await IsAdvancedAsync(organizationId, ct);
        if (!advanced) return new AuditOptionsDto(false, false, ExportLimit, []);
        // People who left are listed too: their entries remain.
        var ids = await memberships.Query().Where(m => m.OrganizationId == organizationId).Select(m => m.UserId).ToListSafeAsync(ct);
        var people = await users.Query().Where(u => ids.Contains(u.Id)).OrderBy(u => u.DisplayName).ToListSafeAsync(ct);
        return new AuditOptionsDto(true, (await access.GetAsync(ct)).IsOwner, ExportLimit, [.. people.Select(u => new AuditPersonDto(u.Id, u.DisplayName))]);
    }

    public async Task<FileResult> ExportAsync(long organizationId, string? search, AuditFilter filter, CancellationToken ct = default)
    {
        await RequireAdvancedAsync(organizationId, ct);
        var filtered = await FilterAsync(organizationId, new PagedQuery(Search: search).Term, filter, ct);
        var rows = await filtered.OrderByDescending(l => l.OccurredAt).ThenByDescending(l => l.Id).Take(ExportLimit).ToListSafeAsync(ct);
        var csv = new StringBuilder("\uFEFF"); // so Excel reads names in any script
        csv.Append(Csv.Line("Time (UTC)", "Action", "Record type", "Record ID", "Caller", "By", "IP address", "Browser", "Request ID", "Before", "After")).Append("\r\n");
        foreach (var l in await MapAsync(organizationId, rows, true, ct))
            csv.Append(Csv.Line(l.OccurredAt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), l.Action, l.EntityType, l.EntityId, l.ActorType?.ToString(), l.ActorName, l.IpAddress, l.UserAgent, l.RequestId, l.OldValues, l.NewValues)).Append("\r\n");

        await RecordAsync(organizationId, "audit.exported", "audit_log", null, newValues: new { rows = rows.Count, search, filter.Group, filter.EntityType, filter.EntityId, filter.PersonId, filter.From, filter.To }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return new FileResult(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", $"audit-log-{clock.GetUtcNow():yyyy-MM-dd}.csv");
    }

    /// <summary>
    /// The address and browser belong to a person who acts in this organization. The platform team works on other
    /// organizations: its rows carry no address, and API keys are servers, not people.
    /// </summary>
    private AuditSource SourceFor(long organizationId, long? actorUserId)
    {
        if (actorUserId is { } actor) return new(AuditActorType.User, actor, null, request.IpAddress, request.UserAgent, request.RequestId);
        if (currentUser.UserId is { } user)
            return currentUser.OrganizationId == organizationId ? new(AuditActorType.User, user, null, request.IpAddress, request.UserAgent, request.RequestId) : new(AuditActorType.Staff, user, RequestId: request.RequestId);
        return currentUser.ApiKeyId is { } key && currentUser.OrganizationId == organizationId ? new(AuditActorType.ApiKey, null, key, RequestId: request.RequestId) : new(AuditActorType.System, null, RequestId: request.RequestId);
    }

    private async Task<IQueryable<AuditLog>> FilterAsync(long organizationId, string? term, AuditFilter filter, CancellationToken ct)
    {
        if (filter.NeedsAdvanced) await RequireAdvancedAsync(organizationId, ct);
        var filtered = logs.Query().Where(l => l.OrganizationId == organizationId);
        if (filter.EntityType is { Length: > 0 } type) filtered = filtered.Where(l => l.EntityType == type);
        if (filter.EntityId is { } id) filtered = filtered.Where(l => l.EntityRecordId == id);
        if (filter.Group is { Length: > 0 } group)
        {
            var prefix = group + ".";
            filtered = filtered.Where(l => l.ActionCode.StartsWith(prefix));
        }
        if (filter.From.AsUtc() is { } from) filtered = filtered.Where(l => l.OccurredAt >= from);
        if (filter.To.AsUtc() is { } to) filtered = filtered.Where(l => l.OccurredAt < to);
        // Rows of the platform team are not a member's, even if that person is also one.
        if (filter.PersonId is { } person) filtered = filtered.Where(l => l.ActorUserId == person && (l.ActorType == null || l.ActorType == AuditActorType.User));
        return term is null ? filtered : filtered.Where(l => l.ActionCode.Contains(term));
    }

    /// <summary>The plan has the extended log, and the caller's role covers every branch: addresses and exports show the whole organization.</summary>
    private async Task<bool> IsAdvancedAsync(long organizationId, CancellationToken ct) =>
        (await access.GetAsync(ct)).Covers(Permission, null) && (await entitlements.GetAsync(organizationId, ct)).Allows(Features.AdvancedAudit);

    private async Task RequireAdvancedAsync(long organizationId, CancellationToken ct)
    {
        (await access.GetAsync(ct)).Require(Permission, null);
        await entitlements.RequireAsync(organizationId, Features.AdvancedAudit, ct);
    }

    private async Task<List<AuditLogDto>> MapAsync(long organizationId, List<AuditLog> rows, bool advanced, CancellationToken ct)
    {
        var userIds = rows.Where(l => l.ActorUserId != null).Select(l => l.ActorUserId!.Value).Distinct().ToList();
        var keyIds = rows.Where(l => l.ActorApiKeyId != null).Select(l => l.ActorApiKeyId!.Value).Distinct().ToList();
        var people = (await users.Query().Where(u => userIds.Contains(u.Id)).ToListSafeAsync(ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        var keyNames = keyIds.Count == 0 ? [] : (await keys.Query().Where(k => k.OrganizationId == organizationId && keyIds.Contains(k.Id)).ToListSafeAsync(ct)).ToDictionary(k => k.Id, k => k.KeyName);
        return [.. rows.Select(l => new AuditLogDto(l.Id, l.ActionCode, l.EntityType, l.EntityRecordId, NameOf(l), l.OldValues, l.NewValues, l.OccurredAt,
            l.ActorType, advanced ? l.IpAddress : null, advanced ? l.UserAgent : null, advanced ? l.RequestId : null))];

        string? NameOf(AuditLog l) => l.ActorType == AuditActorType.Staff ? null : l.ActorUserId is { } user ? people.GetValueOrDefault(user) : l.ActorApiKeyId is { } key ? keyNames.GetValueOrDefault(key) : null;
    }

    private static string? Serialize(object? value) => value is null ? null : JsonSerializer.Serialize(value, Json);
}
