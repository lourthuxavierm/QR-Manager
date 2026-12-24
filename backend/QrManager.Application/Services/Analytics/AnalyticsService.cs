using System.Text;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Analytics;

/// <param name="From">First day, in the organization's time zone. Default: 30 days ending today.</param>
public sealed record AnalyticsQuery(DateOnly? From = null, DateOnly? To = null, long? QrCodeId = null, long? CampaignId = null, long? BranchId = null);

public sealed record DailyScans(DateOnly Date, long Scans);
public sealed record CategoryScans(string Name, long Scans);
public sealed record TopCode(long Id, string Name, long Scans);

/// <param name="DetailsFrom">Set when the period starts before the kept scan events: devices, systems, browsers and countries count only from this day.</param>
/// <param name="Scans">Counted scans. Known bots and link previews are only in <paramref name="FilteredBots"/>.</param>
public sealed record AnalyticsSummary(DateOnly From, DateOnly To, long Scans, long PreviousScans, long FilteredBots,
    IReadOnlyList<DailyScans> Daily, IReadOnlyList<CategoryScans> Devices, IReadOnlyList<CategoryScans> OperatingSystems, IReadOnlyList<CategoryScans> Browsers,
    IReadOnlyList<CategoryScans> Countries, IReadOnlyList<TopCode> TopCodes, DateOnly? DetailsFrom);

public sealed record DashboardDto(int TotalCodes, int StaticCodes, int DynamicCodes, int ActiveDynamicCodes, int Campaigns, long ScansThisMonth, long? MonthlyScanLimit,
    long? DynamicLimit, string PlanName, bool AnalyticsIncluded, IReadOnlyList<DailyScans> Daily, IReadOnlyList<TopCode> TopCodes, IReadOnlyList<AuditLogDto> RecentActivity);

public interface IAnalyticsService
{
    Task<AnalyticsSummary> GetSummaryAsync(long organizationId, AnalyticsQuery query, CancellationToken ct = default);
    Task<FileResult> ExportAsync(long organizationId, AnalyticsQuery query, CancellationToken ct = default);
    Task<DashboardDto> GetDashboardAsync(long organizationId, CancellationToken ct = default);
}

/// <summary>Totals and trends come from the daily aggregates; categories come from the scan events.</summary>
public sealed class AnalyticsService(IRepository<ScanDailyAggregate> daily, IRepository<ScanEvent> events, IRepository<QrCode> codes, IRepository<Campaign> campaigns,
    IRepository<CampaignQrCode> campaignCodes, IRepository<Organization> organizations, IEntitlementService entitlements, IAccessService access,
    IAuditLogService audit, IOptions<AppOptions> options, TimeProvider clock) : IAnalyticsService
{
    public async Task<AnalyticsSummary> GetSummaryAsync(long organizationId, AnalyticsQuery query, CancellationToken ct = default)
    {
        await entitlements.RequireAsync(organizationId, Features.Analytics, ct);
        var timezone = await TimezoneAsync(organizationId, ct);
        var to = query.To ?? Today(timezone);
        var from = query.From ?? to.AddDays(-29);
        if (from > to) throw new AppException("The start date must be before the end date.");
        var days = to.DayNumber - from.DayNumber + 1;
        if (days > 366) throw new AppException("Choose a period of one year or less.");

        var scope = await ScopeAsync(organizationId, "analytics.view", query, ct);
        var inScope = daily.Query().Where(d => d.OrganizationId == organizationId && scope.Contains(d.QrCodeId));
        var byDay = (await inScope.Where(d => d.ScanDate >= from && d.ScanDate <= to)
            .GroupBy(d => d.ScanDate).Select(g => new { g.Key, Scans = g.Sum(d => d.EligibleScans), Bots = g.Sum(d => d.BotScans) }).ToListSafeAsync(ct)).ToDictionary(d => d.Key);
        var (previousFrom, previousTo) = (from.AddDays(-days), from.AddDays(-1));
        var previous = await inScope.Where(d => d.ScanDate >= previousFrom && d.ScanDate <= previousTo)
            .GroupBy(_ => 1).Select(g => g.Sum(d => d.EligibleScans)).ToListSafeAsync(ct);

        var (start, end) = (StartOfDayUtc(timezone, from), StartOfDayUtc(timezone, to.AddDays(1)));
        var inPeriod = events.Query().Where(e => e.OrganizationId == organizationId && e.IsEligible && e.ScannedAt >= start && e.ScannedAt < end && scope.Contains(e.QrCodeId));
        async Task<List<CategoryScans>> Categories(IQueryable<string?> values) =>
            [.. (await values.GroupBy(v => v).Select(g => new { g.Key, Scans = g.Count() }).ToListSafeAsync(ct)).OrderByDescending(g => g.Scans).Take(10).Select(g => new CategoryScans(g.Key ?? "Unknown", g.Scans))];

        return new AnalyticsSummary(from, to, byDay.Values.Sum(d => d.Scans), previous.FirstOrDefault(), byDay.Values.Sum(d => d.Bots),
            [.. Enumerable.Range(0, days).Select(i => from.AddDays(i)).Select(d => new DailyScans(d, byDay.TryGetValue(d, out var v) ? v.Scans : 0))],
            await Categories(inPeriod.Select(e => e.DeviceType)), await Categories(inPeriod.Select(e => e.OperatingSystem)),
            await Categories(inPeriod.Select(e => e.BrowserName)), await Categories(inPeriod.Select(e => e.CountryCode)),
            await TopAsync(organizationId, inScope.Where(d => d.ScanDate >= from && d.ScanDate <= to), 10, ct), DetailsFrom(from, Today(timezone)));
    }

    private DateOnly? DetailsFrom(DateOnly from, DateOnly today)
    {
        if (options.Value.ScanRetentionDays <= 0) return null;
        var kept = today.AddDays(1 - options.Value.ScanRetentionDays);
        return from < kept ? kept : null;
    }

    public async Task<FileResult> ExportAsync(long organizationId, AnalyticsQuery query, CancellationToken ct = default)
    {
        var summary = await GetSummaryAsync(organizationId, query, ct);
        var scope = await ScopeAsync(organizationId, "analytics.view", query, ct);
        var (from, to) = (summary.From, summary.To);
        var rows = await daily.Query().Where(d => d.OrganizationId == organizationId && scope.Contains(d.QrCodeId) && d.ScanDate >= from && d.ScanDate <= to)
            .OrderBy(d => d.ScanDate).ThenBy(d => d.QrCodeId).ToListSafeAsync(ct);
        var names = await NamesAsync(organizationId, [.. rows.Select(r => r.QrCodeId).Distinct()], ct);
        var csv = new StringBuilder("\uFEFFDate,QR code ID,QR code,Scans,Filtered bot requests\r\n");
        foreach (var r in rows) csv.Append(Csv.Line(r.ScanDate.ToString("yyyy-MM-dd"), r.QrCodeId, names.GetValueOrDefault(r.QrCodeId, ""), r.EligibleScans, r.BotScans)).Append("\r\n");
        return new FileResult(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", $"scans-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv");
    }

    public async Task<DashboardDto> GetDashboardAsync(long organizationId, CancellationToken ct = default)
    {
        var plan = await entitlements.GetAsync(organizationId, ct);
        var timezone = await TimezoneAsync(organizationId, ct);
        var today = Today(timezone);
        var visible = VisibleCodes(organizationId, (await access.GetAsync(ct)).BranchLimit("qr.view"));
        var counts = await visible.Where(c => c.LifecycleStatus != QrLifecycleStatus.Archived)
            .GroupBy(c => new { c.QrMode, c.LifecycleStatus }).Select(g => new { g.Key.QrMode, g.Key.LifecycleStatus, Count = g.Count() }).ToListSafeAsync(ct);
        var ids = visible.Select(c => c.Id);
        var inScope = daily.Query().Where(d => d.OrganizationId == organizationId && ids.Contains(d.QrCodeId));
        var from = today.AddDays(-29);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var recent = (await inScope.Where(d => d.ScanDate >= from && d.ScanDate <= today).GroupBy(d => d.ScanDate)
            .Select(g => new { g.Key, Scans = g.Sum(d => d.EligibleScans) }).ToListSafeAsync(ct)).ToDictionary(d => d.Key, d => d.Scans);
        // The plan's limit is for the whole organization, whatever branch the viewer sees.
        var month = await daily.Query().Where(d => d.OrganizationId == organizationId && d.ScanDate >= monthStart && d.ScanDate <= today)
            .GroupBy(_ => 1).Select(g => g.Sum(d => d.EligibleScans)).ToListSafeAsync(ct);
        var rights = await access.GetAsync(ct);
        var withAnalytics = plan.Allows(Features.Analytics) && rights.Has("analytics.view");
        return new DashboardDto(
            counts.Sum(c => c.Count), counts.Where(c => c.QrMode == QrMode.Static).Sum(c => c.Count), counts.Where(c => c.QrMode == QrMode.Dynamic).Sum(c => c.Count),
            counts.Where(c => c.QrMode == QrMode.Dynamic && c.LifecycleStatus == QrLifecycleStatus.Active).Sum(c => c.Count),
            await campaigns.Query().Where(c => c.OrganizationId == organizationId && c.RecordStatus == RecordStatus.Active).CountSafeAsync(ct),
            month.FirstOrDefault(), plan.Entitlements.GetValueOrDefault(Features.MonthlyScans)?.Limit,
            plan.Allows(Features.DynamicQr) ? plan.Entitlements[Features.DynamicQr].Limit : 0, plan.Plan.PlanName, withAnalytics,
            withAnalytics ? [.. Enumerable.Range(0, 30).Select(i => from.AddDays(i)).Select(d => new DailyScans(d, recent.GetValueOrDefault(d)))] : [],
            withAnalytics ? await TopAsync(organizationId, inScope.Where(d => d.ScanDate >= from && d.ScanDate <= today), 5, ct) : [],
            rights.Covers("audit.view", null) ? (await audit.ListAsync(organizationId, new PagedQuery(1, 8), new AuditFilter(), ct)).Items : []);
    }

    private IQueryable<QrCode> VisibleCodes(long organizationId, IReadOnlyList<long>? branchLimit)
    {
        var query = codes.Query().Where(c => c.OrganizationId == organizationId);
        return branchLimit is null ? query : query.Where(c => c.BranchId != null && branchLimit.Contains(c.BranchId.Value));
    }

    private async Task<IQueryable<long>> ScopeAsync(long organizationId, string permission, AnalyticsQuery query, CancellationToken ct)
    {
        var visible = VisibleCodes(organizationId, (await access.GetAsync(ct)).BranchLimit(permission));
        if (query.QrCodeId is { } id)
        {
            if (!await visible.AnySafeAsync(c => c.Id == id, ct)) throw new NotFoundException("QR code not found.");
            visible = visible.Where(c => c.Id == id);
        }
        if (query.BranchId is { } branch) visible = visible.Where(c => c.BranchId == branch);
        if (query.CampaignId is { } campaign)
        {
            var members = campaignCodes.Query().Where(m => m.OrganizationId == organizationId && m.CampaignId == campaign).Select(m => m.QrCodeId);
            visible = visible.Where(c => members.Contains(c.Id));
        }
        return visible.Select(c => c.Id);
    }

    private async Task<List<TopCode>> TopAsync(long organizationId, IQueryable<ScanDailyAggregate> rows, int count, CancellationToken ct)
    {
        var top = await rows.GroupBy(d => d.QrCodeId).Select(g => new { g.Key, Scans = g.Sum(d => d.EligibleScans) })
            .OrderByDescending(g => g.Scans).ThenBy(g => g.Key).Take(count).ToListSafeAsync(ct);
        var names = await NamesAsync(organizationId, [.. top.Select(t => t.Key)], ct);
        return [.. top.Where(t => t.Scans > 0).Select(t => new TopCode(t.Key, names.GetValueOrDefault(t.Key, ""), t.Scans))];
    }

    private async Task<Dictionary<long, string>> NamesAsync(long organizationId, List<long> ids, CancellationToken ct) =>
        (await codes.Query().Where(c => c.OrganizationId == organizationId && ids.Contains(c.Id)).Select(c => new { c.Id, c.QrName }).ToListSafeAsync(ct)).ToDictionary(c => c.Id, c => c.QrName);

    private async Task<string> TimezoneAsync(long organizationId, CancellationToken ct) =>
        await organizations.Query().Where(o => o.Id == organizationId).Select(o => o.Timezone).FirstOrDefaultSafeAsync(ct) ?? "UTC";

    private DateOnly Today(string timezone) => Organization.LocalDate(timezone, clock.GetUtcNow().UtcDateTime);

    private static DateTime StartOfDayUtc(string timezone, DateOnly day)
    {
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var found) ? found : TimeZoneInfo.Utc;
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // Some zones skip midnight on the day clocks go forward.
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}
