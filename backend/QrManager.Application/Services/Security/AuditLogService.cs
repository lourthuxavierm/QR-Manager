using System.Text.Json;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Security;

public sealed record AuditLogDto(long Id, string Action, string EntityType, long? EntityId, string? ActorName, string? OldValues, string? NewValues, DateTime OccurredAt);

public interface IAuditLogService
{
    /// <summary>Adds an audit row; the caller's next save writes it with the change. Never pass secrets.</summary>
    Task RecordAsync(long organizationId, string action, string entityType, long? entityId, object? oldValues = null, object? newValues = null, long? actorUserId = null, CancellationToken ct = default);
    Task<PagedResult<AuditLogDto>> ListAsync(long organizationId, PagedQuery query, string? entityType, long? entityId, CancellationToken ct = default);
}

public sealed class AuditLogService(IRepository<AuditLog> logs, IRepository<User> users, ICurrentUserService currentUser, TimeProvider clock) : IAuditLogService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task RecordAsync(long organizationId, string action, string entityType, long? entityId, object? oldValues = null, object? newValues = null, long? actorUserId = null, CancellationToken ct = default) =>
        logs.AddAsync(AuditLog.Create(organizationId, actorUserId ?? currentUser.UserId, action, entityType, entityId,
            Serialize(oldValues), Serialize(newValues), clock.GetUtcNow().UtcDateTime), ct);

    public async Task<PagedResult<AuditLogDto>> ListAsync(long organizationId, PagedQuery query, string? entityType, long? entityId, CancellationToken ct = default)
    {
        var filtered = logs.Query().Where(l => l.OrganizationId == organizationId);
        if (!string.IsNullOrWhiteSpace(entityType)) filtered = filtered.Where(l => l.EntityType == entityType);
        if (entityId is { } id) filtered = filtered.Where(l => l.EntityRecordId == id);
        if (query.Term is { } term) filtered = filtered.Where(l => l.ActionCode.Contains(term));

        var total = await filtered.CountSafeAsync(ct);
        var page = await filtered.OrderByDescending(l => l.OccurredAt).ThenByDescending(l => l.Id)
            .Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        var ids = page.Where(l => l.ActorUserId != null).Select(l => l.ActorUserId!.Value).Distinct().ToList();
        var names = (await users.Query().Where(u => ids.Contains(u.Id)).ToListSafeAsync(ct)).ToDictionary(u => u.Id, u => u.DisplayName);
        return new PagedResult<AuditLogDto>(
            [.. page.Select(l => new AuditLogDto(l.Id, l.ActionCode, l.EntityType, l.EntityRecordId,
                l.ActorUserId is { } actor ? names.GetValueOrDefault(actor) : null, l.OldValues, l.NewValues, l.OccurredAt))],
            total, query.Page, query.Size);
    }

    private static string? Serialize(object? value) => value is null ? null : JsonSerializer.Serialize(value, Json);
}
