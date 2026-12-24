using Microsoft.EntityFrameworkCore;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Infrastructure.Data;

public sealed class WebhookStore(QrManagerDbContext db, TimeProvider clock) : IWebhookStore
{
    public async Task<IReadOnlyList<long>> ClaimAsync(string claimedBy, int count, int perOrganization, TimeSpan lease, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var until = now.Add(lease);
        // The first due rows of each organization, read from an index, so a long backlog of one customer costs nothing. Held rows
        // are the oldest and stay in that list, so they use up the organization's share. The conditions stand again next to
        // FOR UPDATE because PostgreSQL checks only those on a row that another worker just changed. ARRAY() runs each part once.
        await db.Database.ExecuteSqlAsync($"""
            UPDATE antony_qr.webhook_deliveries SET locked_by = {claimedBy}, locked_until = {until}, attempt_number = attempt_number + 1
            WHERE record_id = ANY (ARRAY(
                SELECT d.record_id FROM antony_qr.webhook_deliveries d
                WHERE d.status = 'PENDING' AND d.next_attempt_at <= {now} AND (d.locked_until IS NULL OR d.locked_until <= {now})
                  AND d.record_id = ANY (ARRAY(
                    SELECT due.record_id FROM (SELECT DISTINCT org_id FROM antony_qr.webhook_endpoints) o
                    CROSS JOIN LATERAL (
                        SELECT w.record_id, w.next_attempt_at, w.locked_until FROM antony_qr.webhook_deliveries w
                        WHERE w.org_id = o.org_id AND w.status = 'PENDING' AND w.next_attempt_at <= {now}
                        ORDER BY w.next_attempt_at, w.record_id LIMIT {perOrganization}) due
                    WHERE due.locked_until IS NULL OR due.locked_until <= {now}
                    ORDER BY due.next_attempt_at, due.record_id LIMIT {count}))
                FOR UPDATE SKIP LOCKED))
            """, ct);
        return await db.Set<WebhookDelivery>().AsQueryable().Where(d => d.Status == WebhookDeliveryStatus.Pending && d.LockedBy == claimedBy).Select(d => d.Id).ToListSafeAsync(ct);
    }

    public Task SetFailingAsync(long endpointId, bool failing, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return failing
            ? db.Database.ExecuteSqlAsync($"UPDATE antony_qr.webhook_endpoints SET failing_since = {now} WHERE record_id = {endpointId} AND failing_since IS NULL", ct)
            : db.Database.ExecuteSqlAsync($"UPDATE antony_qr.webhook_endpoints SET failing_since = NULL WHERE record_id = {endpointId} AND failing_since IS NOT NULL", ct);
    }

    public async Task<bool> TurnOffFailingAsync(long endpointId, DateTime failingBefore, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return await db.Database.ExecuteSqlAsync(
            $"UPDATE antony_qr.webhook_endpoints SET is_enabled = FALSE, turned_off_at = {now} WHERE record_id = {endpointId} AND is_enabled AND failing_since <= {failingBefore}", ct) == 1;
    }
}

public sealed class RetentionStore(QrManagerDbContext db) : IRetentionStore
{
    public Task<int> DeleteWebhookDeliveriesBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default) =>
        db.Database.ExecuteSqlAsync($"DELETE FROM antony_qr.webhook_deliveries WHERE created_at < {cutoffUtc}", ct);

    public Task<int> DeleteSecurityEventsBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default) =>
        db.Database.ExecuteSqlAsync($"DELETE FROM antony_qr.security_events WHERE occurred_at < {cutoffUtc}", ct);
}
