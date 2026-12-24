using Microsoft.EntityFrameworkCore;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Data;

public sealed class ScanStore(QrManagerDbContext db) : IScanStore
{
    public async Task SaveAsync(IReadOnlyList<QueuedScan> scans, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.AddRange(scans.Select(s => (object)s.Scan));
        await db.SaveChangesAsync(ct);
        // Ordered, so two API instances always lock the rows in the same order.
        foreach (var day in scans.GroupBy(s => (s.Scan.OrganizationId, s.Scan.QrCodeId, s.LocalDate)).OrderBy(g => g.Key))
        {
            var (org, code, date) = day.Key;
            long eligible = day.Count(s => s.Scan.IsEligible), bots = day.Count(s => s.Scan.IsBot), total = eligible + bots;
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO antony_qr.qr_scan_daily_aggregates AS a (org_id, qr_code_id, scan_date, total_scans, eligible_scans, bot_scans)
                VALUES ({org}, {code}, {date}, {total}, {eligible}, {bots})
                ON CONFLICT (org_id, qr_code_id, scan_date) DO UPDATE SET total_scans = a.total_scans + EXCLUDED.total_scans,
                    eligible_scans = a.eligible_scans + EXCLUDED.eligible_scans, bot_scans = a.bot_scans + EXCLUDED.bot_scans, updated_at = now()
                """, ct);
        }
        await transaction.CommitAsync(ct);
    }
}

public sealed class DatabaseMaintenance(QrManagerDbContext db) : IDatabaseMaintenance
{
    public Task<bool> CanConnectAsync(CancellationToken ct = default) => db.Database.CanConnectAsync(ct);

    public Task EnsureScanPartitionsAsync(int monthsAhead, CancellationToken ct = default) =>
        db.Database.ExecuteSqlAsync($"SELECT antony_qr.ensure_scan_partitions({monthsAhead})", ct);

    public Task<int> DeleteScansBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default) =>
        db.Database.ExecuteSqlAsync($"DELETE FROM antony_qr.qr_scan_events WHERE scanned_at < {cutoffUtc}", ct);
}
