using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using QrManager.Application.Services.Billing;

namespace QrManager.Infrastructure.BackgroundServices;

/// <summary>In-memory queue between API requests and the database. When full, entries are dropped and counted: requests come first.</summary>
public sealed class ApiUsageQueue(ILogger<ApiUsageQueue> logger, int capacity = 10_000) : IApiUsageQueue
{
    /// <summary>Refused calls (401 and 429) have no rate limit of their own, so a runaway client could fill the table. More than this per key and minute are not recorded.</summary>
    public const int RefusedPerMinute = 120;

    private readonly Channel<ApiCall> _channel = Channel.CreateBounded<ApiCall>(new BoundedChannelOptions(capacity) { SingleReader = true });
    private readonly Lock _gate = new();
    private readonly Dictionary<long, int> _refused = [];
    private long _minute;
    private long _dropped;

    public ChannelReader<ApiCall> Reader => _channel.Reader;

    public bool TryEnqueue(ApiCall call)
    {
        if (call.Status is 401 or 429 && !WithinRefusedLimit(call)) return false;
        if (_channel.Writer.TryWrite(call)) return true;
        var dropped = Interlocked.Increment(ref _dropped);
        if (dropped == 1 || dropped % 1000 == 0) logger.LogError("API usage queue is full; {Dropped} entries dropped so far.", dropped);
        return false;
    }

    private bool WithinRefusedLimit(ApiCall call)
    {
        var minute = call.OccurredAt.Ticks / TimeSpan.TicksPerMinute;
        lock (_gate)
        {
            if (minute > _minute)
            {
                _minute = minute;
                _refused.Clear();
            }
            var count = _refused.GetValueOrDefault(call.ApiKeyId) + 1;
            _refused[call.ApiKeyId] = count;
            return count <= RefusedPerMinute;
        }
    }
}

/// <summary>Writes queued entries in batches. Entries still in memory are lost if the process is killed.</summary>
public sealed class ApiUsageWriter(ApiUsageQueue queue, IServiceScopeFactory scopes, ILogger<ApiUsageWriter> logger) : BackgroundService
{
    private const int BatchSize = 200;
    private const int Attempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (await queue.Reader.WaitToReadAsync(stoppingToken)) await WriteBatchAsync(ReadBatch(), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: StopAsync writes what is left.
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        while (ReadBatch() is { Count: > 0 } rest) await WriteBatchAsync(rest, cancellationToken);
    }

    private List<ApiCall> ReadBatch()
    {
        var batch = new List<ApiCall>();
        while (batch.Count < BatchSize && queue.Reader.TryRead(out var call)) batch.Add(call);
        return batch;
    }

    private async Task WriteBatchAsync(List<ApiCall> batch, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IApiUsageService>().SaveAsync(batch, ct);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (attempt == Attempts)
                {
                    logger.LogError(ex, "{Count} API usage entries could not be saved and were dropped.", batch.Count);
                    return;
                }
                logger.LogWarning(ex, "Saving {Count} API usage entries failed (attempt {Attempt}); trying again.", batch.Count, attempt);
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
            }
        }
    }
}
