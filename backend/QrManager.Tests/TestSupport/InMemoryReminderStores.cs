using System.Collections.Concurrent;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Notifications;
using QrManager.Domain.Entities;

namespace QrManager.Tests.TestSupport;

/// <summary>The same rules as the SQL of ReminderLedger; PostgresTests checks the real one.</summary>
public sealed class InMemoryReminderLedger : IReminderLedger
{
    private readonly ConcurrentDictionary<(long, long, string), (string Status, int Attempts, DateTime ClaimedAt)> _rows = [];

    public Task<bool> TryClaimAsync(long organizationId, long userId, string key, DateTime utcNow, CancellationToken ct = default)
    {
        lock (_rows)
        {
            if (_rows.TryGetValue((organizationId, userId, key), out var row)
                && (row.Status != "FAILED" || row.Attempts >= ReminderRetry.MaxAttempts || row.ClaimedAt > utcNow - ReminderRetry.Wait)) return Task.FromResult(false);
            _rows[(organizationId, userId, key)] = ("SENDING", row.Attempts + 1, utcNow);
            return Task.FromResult(true);
        }
    }

    public Task CompleteAsync(long organizationId, long userId, string key, bool sent, DateTime utcNow)
    {
        lock (_rows) _rows[(organizationId, userId, key)] = _rows[(organizationId, userId, key)] with { Status = sent ? "SENT" : "FAILED" };
        return Task.CompletedTask;
    }
}

public sealed class InMemoryApiUsageCleaner(InMemoryDatabase database) : IApiUsageCleaner
{
    public Task<int> DeleteBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default)
    {
        lock (database.Gate) return Task.FromResult(database.Table<ApiUsageLog>().RemoveAll(l => l.OccurredAt < cutoffUtc));
    }
}
