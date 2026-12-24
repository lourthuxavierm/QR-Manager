using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Billing;

/// <param name="Endpoint">Route template, e.g. /api/v1/qr-codes/{id}.</param>
public sealed record ApiCall(long OrganizationId, long ApiKeyId, string Method, string Endpoint, int Status, int DurationMs, string? RequestId, DateTime OccurredAt);

/// <summary>Hands a request to the background writer. Never blocks or fails the request.</summary>
public interface IApiUsageQueue
{
    bool TryEnqueue(ApiCall call);
}

public interface IApiUsageCleaner
{
    Task<int> DeleteBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default);
}

/// <summary>Success is below 400, Rejected 400 to 499, Failed 500 and above.</summary>
public enum ApiCallResult { Success, Rejected, Failed }

/// <param name="From">First day, in the organization's time zone. Default: 7 days ending today.</param>
public sealed record ApiUsageQuery(int PageNumber = 1, int PageSize = 25, long? ApiKeyId = null, ApiCallResult? Result = null, DateOnly? From = null, DateOnly? To = null)
    : PagedQuery(PageNumber, PageSize);

public sealed record ApiCallDto(long Id, DateTime OccurredAt, long ApiKeyId, string KeyName, string Method, string Endpoint, int Status, int DurationMs, string? RequestId);
public sealed record ApiUsageDay(DateOnly Date, long Requests, long Errors);
public sealed record ApiUsageKey(long ApiKeyId, string KeyName, long Requests, long Errors);
public sealed record ApiUsageEndpoint(string Method, string Endpoint, long Requests, long Rejected, long Failed, long AverageMs);
/// <param name="Errors">Rejected and failed requests: every answer of 400 and above.</param>
public sealed record ApiUsageSummary(DateOnly From, DateOnly To, long Requests, long Errors, long AverageMs,
    IReadOnlyList<ApiUsageDay> Daily, IReadOnlyList<ApiUsageKey> Keys, IReadOnlyList<ApiUsageEndpoint> Endpoints);

public interface IApiUsageService
{
    Task<PagedResult<ApiCallDto>> ListAsync(long organizationId, ApiUsageQuery query, CancellationToken ct = default);
    /// <summary>Totals per day, per key and per endpoint. The result filter does not apply.</summary>
    Task<ApiUsageSummary> GetSummaryAsync(long organizationId, ApiUsageQuery query, CancellationToken ct = default);
    /// <summary>For the background writer: saves requests of any organization.</summary>
    Task SaveAsync(IReadOnlyList<ApiCall> calls, CancellationToken ct = default);
}

public sealed class ApiUsageService(IRepository<ApiUsageLog> logs, IRepository<ApiKey> keys, IRepository<Organization> organizations, IUnitOfWork unitOfWork,
    ITenantScope tenantScope, TimeProvider clock) : IApiUsageService
{
    public async Task<PagedResult<ApiCallDto>> ListAsync(long organizationId, ApiUsageQuery query, CancellationToken ct = default)
    {
        var (rows, _, _) = await FilterAsync(organizationId, query, ct);
        rows = query.Result switch
        {
            ApiCallResult.Success => rows.Where(l => l.ResponseStatus < 400),
            ApiCallResult.Rejected => rows.Where(l => l.ResponseStatus >= 400 && l.ResponseStatus < 500),
            ApiCallResult.Failed => rows.Where(l => l.ResponseStatus >= 500),
            _ => rows,
        };
        var total = await rows.CountSafeAsync(ct);
        var page = await rows.OrderByDescending(l => l.OccurredAt).ThenByDescending(l => l.Id).Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        var names = await NamesAsync(organizationId, ct);
        return new([.. page.Select(l => new ApiCallDto(l.Id, l.OccurredAt, l.ApiKeyId, names.GetValueOrDefault(l.ApiKeyId, ""), l.HttpMethod, l.Endpoint, l.ResponseStatus, l.DurationMs, l.RequestId))],
            total, query.Page, query.Size);
    }

    public async Task<ApiUsageSummary> GetSummaryAsync(long organizationId, ApiUsageQuery query, CancellationToken ct = default)
    {
        var (rows, from, to) = await FilterAsync(organizationId, query, ct);
        var groups = await rows.GroupBy(l => new { l.UsageDate, l.ApiKeyId, l.HttpMethod, l.Endpoint }).Select(g => new
        {
            g.Key.UsageDate, g.Key.ApiKeyId, g.Key.HttpMethod, g.Key.Endpoint, Requests = g.Count(),
            Rejected = g.Sum(l => l.ResponseStatus >= 400 && l.ResponseStatus < 500 ? 1 : 0), Failed = g.Sum(l => l.ResponseStatus >= 500 ? 1 : 0), Duration = g.Sum(l => (long)l.DurationMs),
        }).ToListSafeAsync(ct);
        var names = await NamesAsync(organizationId, ct);
        var days = groups.GroupBy(g => g.UsageDate).ToDictionary(g => g.Key, g => (Requests: g.Sum(x => (long)x.Requests), Errors: g.Sum(x => (long)x.Rejected + x.Failed)));
        var requests = groups.Sum(g => (long)g.Requests);
        return new ApiUsageSummary(from, to, requests, groups.Sum(g => (long)g.Rejected + g.Failed), Average(groups.Sum(g => g.Duration), requests),
            [.. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => from.AddDays(i)).Select(d => days.TryGetValue(d, out var v) ? new ApiUsageDay(d, v.Requests, v.Errors) : new(d, 0, 0))],
            [.. groups.GroupBy(g => g.ApiKeyId).Select(g => new ApiUsageKey(g.Key, names.GetValueOrDefault(g.Key, ""), g.Sum(x => (long)x.Requests), g.Sum(x => (long)x.Rejected + x.Failed)))
                .OrderByDescending(k => k.Requests).ThenBy(k => k.ApiKeyId)],
            [.. groups.GroupBy(g => (g.HttpMethod, g.Endpoint)).Select(g => (g.Key, Requests: g.Sum(x => (long)x.Requests), Rejected: g.Sum(x => (long)x.Rejected), Failed: g.Sum(x => (long)x.Failed), Duration: g.Sum(x => x.Duration)))
                .OrderByDescending(e => e.Requests).ThenBy(e => e.Key.Endpoint, StringComparer.Ordinal).Select(e => new ApiUsageEndpoint(e.Key.HttpMethod, e.Key.Endpoint, e.Requests, e.Rejected, e.Failed, Average(e.Duration, e.Requests)))]);
    }

    public async Task SaveAsync(IReadOnlyList<ApiCall> calls, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var ids = calls.Select(c => c.OrganizationId).Distinct().ToList();
        var zones = (await organizations.Query().Where(o => ids.Contains(o.Id)).Select(o => new { o.Id, o.Timezone }).ToListSafeAsync(ct)).ToDictionary(o => o.Id, o => o.Timezone);
        foreach (var c in calls)
            await logs.AddAsync(ApiUsageLog.Create(c.OrganizationId, c.ApiKeyId, c.Method, c.Endpoint, c.Status, c.DurationMs, c.RequestId, c.OccurredAt,
                Organization.LocalDate(zones.GetValueOrDefault(c.OrganizationId, "UTC"), c.OccurredAt)), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<(IQueryable<ApiUsageLog> Rows, DateOnly From, DateOnly To)> FilterAsync(long organizationId, ApiUsageQuery query, CancellationToken ct)
    {
        var timezone = await organizations.Query().Where(o => o.Id == organizationId).Select(o => o.Timezone).FirstOrDefaultSafeAsync(ct) ?? "UTC";
        var to = query.To ?? Organization.LocalDate(timezone, clock.GetUtcNow().UtcDateTime);
        var from = query.From ?? DateOnly.FromDayNumber(Math.Max(to.DayNumber - 6, 0));
        if (from > to) throw new AppException("The start date must be before the end date.");
        if (to.DayNumber - from.DayNumber > 365) throw new AppException("Choose a period of one year or less.");
        var rows = logs.Query().Where(l => l.OrganizationId == organizationId && l.UsageDate >= from && l.UsageDate <= to);
        if (query.ApiKeyId is { } id)
        {
            if (!await keys.Query().AnySafeAsync(k => k.OrganizationId == organizationId && k.Id == id, ct)) throw new NotFoundException("API key not found.");
            rows = rows.Where(l => l.ApiKeyId == id);
        }
        return (rows, from, to);
    }

    private async Task<Dictionary<long, string>> NamesAsync(long organizationId, CancellationToken ct) =>
        (await keys.Query().Where(k => k.OrganizationId == organizationId).Select(k => new { k.Id, k.KeyName }).ToListSafeAsync(ct)).ToDictionary(k => k.Id, k => k.KeyName);

    private static long Average(long duration, long requests) => requests == 0 ? 0 : (long)Math.Round((double)duration / requests);
}

/// <summary>Deletes requests older than <c>App:ApiUsageRetentionDays</c>.</summary>
public sealed class ApiUsageRetentionTask(IApiUsageCleaner cleaner, IOptions<AppOptions> options, TimeProvider clock) : IDailyTask
{
    public string Name => "API usage retention";

    public async Task RunAsync(CancellationToken ct = default)
    {
        if (options.Value.ApiUsageRetentionDays > 0) await cleaner.DeleteBeforeAsync(clock.GetUtcNow().UtcDateTime.AddDays(-options.Value.ApiUsageRetentionDays), ct);
    }
}
