using Microsoft.EntityFrameworkCore;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Notifications;

namespace QrManager.Infrastructure.Data;

/// <summary>The unique key (org_id, user_id, reminder_key) decides which instance sends. Each statement commits on its own.</summary>
public sealed class ReminderLedger(QrManagerDbContext db) : IReminderLedger
{
    public async Task<bool> TryClaimAsync(long organizationId, long userId, string key, DateTime utcNow, CancellationToken ct = default)
    {
        var (attempts, failedBefore) = (ReminderRetry.MaxAttempts, utcNow - ReminderRetry.Wait);
        return await db.Database.ExecuteSqlAsync($"""
            INSERT INTO antony_qr.reminder_deliveries AS d (org_id, user_id, reminder_key, status, attempts, claimed_at)
            VALUES ({organizationId}, {userId}, {key}, 'SENDING', 1, {utcNow})
            ON CONFLICT (org_id, user_id, reminder_key) DO UPDATE SET status = 'SENDING', attempts = d.attempts + 1, claimed_at = EXCLUDED.claimed_at
            WHERE d.status = 'FAILED' AND d.attempts < {attempts} AND d.claimed_at <= {failedBefore}
            """, ct) == 1;
    }

    public Task CompleteAsync(long organizationId, long userId, string key, bool sent, DateTime utcNow) => db.Database.ExecuteSqlAsync($"""
        UPDATE antony_qr.reminder_deliveries SET status = CASE WHEN {sent} THEN 'SENT' ELSE 'FAILED' END, sent_at = CASE WHEN {sent} THEN {utcNow} END
        WHERE org_id = {organizationId} AND user_id = {userId} AND reminder_key = {key} AND status = 'SENDING'
        """);
}

public sealed class ApiUsageCleaner(QrManagerDbContext db) : IApiUsageCleaner
{
    public Task<int> DeleteBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default) =>
        db.Database.ExecuteSqlAsync($"DELETE FROM antony_qr.api_usage_logs WHERE occurred_at < {cutoffUtc}", ct);
}
