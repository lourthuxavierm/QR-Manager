using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Domain.Entities;
using QrManager.Infrastructure.BackgroundServices;
using QrManager.Tests.TestSupport;

namespace QrManager.Tests;

public sealed class ApiUsageTests
{
    private readonly TestApp _app = new();
    private long Org => _app.Caller.OrganizationId!.Value;

    private async Task<CreatedApiKeyDto> Start(string email = "asha@example.com")
    {
        await _app.SignUpAsync(email, "Asha Stores", "PROFESSIONAL");
        return await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Website", ["qr.view"])));
    }

    private Task Save(params ApiCall[] calls) => _app.Call<IApiUsageService>(u => u.SaveAsync(calls));
    private ApiCall Call(long key, int status, DateTime? at = null, string endpoint = "/api/v1/qr-codes", int ms = 10) => new(Org, key, "GET", endpoint, status, ms, "req-1", at ?? _app.Clock.Now.UtcDateTime);
    private Task<ApiUsageSummary> Summary(ApiUsageQuery? query = null) => _app.Call<IApiUsageService, ApiUsageSummary>(u => u.GetSummaryAsync(Org, query ?? new()));
    private Task<PagedResult<ApiCallDto>> List(ApiUsageQuery? query = null) => _app.Call<IApiUsageService, PagedResult<ApiCallDto>>(u => u.ListAsync(Org, query ?? new()));

    [Fact]
    public async Task Requests_are_counted_per_day_key_and_endpoint_with_their_errors()
    {
        var first = (await Start()).Key.Id;
        var second = (await _app.Call<IApiKeyService, CreatedApiKeyDto>(k => k.CreateAsync(Org, new("Shop", ["qr.view"])))).Key.Id;
        // 19:00 UTC is already the next day in India.
        await Save(Call(first, 200, ms: 10), Call(first, 404, ms: 20, endpoint: "/api/v1/qr-codes/{id}"), Call(second, 500, ms: 60), Call(first, 200, new DateTime(2026, 12, 22, 19, 0, 0, DateTimeKind.Utc)));

        var report = await Summary();
        Assert.Equal((4L, 2L, 25L), (report.Requests, report.Errors, report.AverageMs));
        Assert.Equal(7, report.Daily.Count);
        Assert.Equal([new ApiUsageDay(new(2026, 12, 22), 0, 0), new(new(2026, 12, 23), 1, 0), new(new(2026, 12, 24), 3, 2)], report.Daily.Skip(4));
        Assert.Equal([new ApiUsageKey(first, "Website", 3, 1), new(second, "Shop", 1, 1)], report.Keys);
        Assert.Equal([new ApiUsageEndpoint("GET", "/api/v1/qr-codes", 3, 0, 1, 27), new("GET", "/api/v1/qr-codes/{id}", 1, 1, 0, 20)], report.Endpoints);

        Assert.Equal(1, (await Summary(new(ApiKeyId: second))).Requests);
        Assert.Equal(404, Assert.Single((await List(new(Result: ApiCallResult.Rejected))).Items).Status);
        Assert.Equal(500, Assert.Single((await List(new(Result: ApiCallResult.Failed))).Items).Status);
        Assert.Equal(2, (await List(new(Result: ApiCallResult.Success))).TotalCount);
        Assert.Equal(1, (await List(new(From: new(2026, 12, 23), To: new(2026, 12, 23)))).TotalCount);
        var page = await List(new(PageNumber: 2, PageSize: 3));
        Assert.Equal((4, 1), (page.TotalCount, page.Items.Count));
        await Assert.ThrowsAsync<AppException>(() => List(new(From: new(2026, 12, 24), To: new(2026, 12, 23))));
        await Assert.ThrowsAsync<AppException>(() => Summary(new(From: new(2024, 1, 1), To: new(2026, 1, 1))));
    }

    [Fact]
    public async Task A_refused_key_is_named_for_the_log_but_never_signed_in()
    {
        var key = await Start();
        Task<ApiKeyIdentity?> Identify(string secret) => _app.Call<IApiKeyService, ApiKeyIdentity?>(k => k.IdentifyAsync(secret));
        Assert.Equal(new ApiKeyIdentity(key.Key.Id, Org, true), await Identify(key.Secret));
        await _app.Call<IApiKeyService>(k => k.RevokeAsync(Org, key.Key.Id));
        Assert.Equal(new ApiKeyIdentity(key.Key.Id, Org, false), await Identify(key.Secret));
        Assert.Null(await _app.Call<IApiKeyService, (long, long)?>(k => k.AuthenticateAsync(key.Secret)));
        Assert.Null(await Identify(key.Secret[..^1] + (key.Secret[^1] == 'A' ? 'B' : 'A'))); // knowing the prefix is not enough
    }

    [Fact]
    public void A_full_queue_drops_entries_and_never_waits()
    {
        var queue = new ApiUsageQueue(NullLogger<ApiUsageQueue>.Instance, capacity: 2);
        ApiCall call = new(1, 1, "GET", "/x", 200, 1, null, DateTime.UtcNow);
        Assert.Equal([true, true, false], new[] { queue.TryEnqueue(call), queue.TryEnqueue(call), queue.TryEnqueue(call) });
    }

    [Fact]
    public void Refused_calls_are_recorded_up_to_a_limit_per_key_and_minute()
    {
        var queue = new ApiUsageQueue(NullLogger<ApiUsageQueue>.Instance);
        var at = new DateTime(2026, 12, 24, 6, 0, 0, DateTimeKind.Utc);
        ApiCall Refused(long key, int seconds) => new(1, key, "GET", "/x", 429, 1, null, at.AddSeconds(seconds));
        Assert.Equal(ApiUsageQueue.RefusedPerMinute, Enumerable.Range(0, 500).Count(_ => queue.TryEnqueue(Refused(1, 5))));
        Assert.True(queue.TryEnqueue(Refused(2, 5)));
        Assert.True(queue.TryEnqueue(Refused(1, 61)));
        Assert.True(queue.TryEnqueue(Refused(1, 5) with { Status = 200 }));
    }

    [Fact]
    public async Task Entries_older_than_the_retention_are_deleted()
    {
        var key = (await Start()).Key.Id;
        var now = _app.Clock.Now.UtcDateTime;
        await Save(Call(key, 200, now.AddDays(-91)), Call(key, 200, now.AddDays(-89)));
        await _app.AsPlatform<IServiceProvider>(s => s.GetServices<IDailyTask>().OfType<ApiUsageRetentionTask>().Single().RunAsync());
        Assert.Equal(now.AddDays(-89), Assert.Single(_app.Database.Table<ApiUsageLog>()).OccurredAt);
    }
}
