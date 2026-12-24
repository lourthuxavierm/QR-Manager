using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;

namespace QrManager.Infrastructure.BackgroundServices;

/// <summary>In-memory queue between redirects and the database. When full, scans are dropped and counted: redirects come first.</summary>
public sealed class ScanQueue(ILogger<ScanQueue> logger) : IScanQueue
{
    private readonly Channel<QueuedScan> _channel = Channel.CreateBounded<QueuedScan>(new BoundedChannelOptions(20_000) { SingleReader = true });
    private long _dropped;

    public ChannelReader<QueuedScan> Reader => _channel.Reader;

    public bool TryEnqueue(ScanEvent scan, DateOnly localDate)
    {
        if (_channel.Writer.TryWrite(new QueuedScan(scan, localDate))) return true;
        var dropped = Interlocked.Increment(ref _dropped);
        if (dropped == 1 || dropped % 1000 == 0) logger.LogError("Scan queue is full; {Dropped} scans dropped so far.", dropped);
        return false;
    }
}

/// <summary>Writes queued scans in batches. Scans still in memory are lost if the process is killed.</summary>
public sealed class ScanWriter(ScanQueue queue, IServiceScopeFactory scopes, ILogger<ScanWriter> logger) : BackgroundService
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

    private List<QueuedScan> ReadBatch()
    {
        var batch = new List<QueuedScan>();
        while (batch.Count < BatchSize && queue.Reader.TryRead(out var scan)) batch.Add(scan);
        return batch;
    }

    private async Task WriteBatchAsync(List<QueuedScan> batch, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
                await scope.ServiceProvider.GetRequiredService<IScanStore>().SaveAsync(batch, ct);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (attempt == Attempts)
                {
                    logger.LogError(ex, "{Count} scans could not be saved and were dropped.", batch.Count);
                    return;
                }
                logger.LogWarning(ex, "Saving {Count} scans failed (attempt {Attempt}); trying again.", batch.Count, attempt);
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), ct);
            }
        }
    }
}
