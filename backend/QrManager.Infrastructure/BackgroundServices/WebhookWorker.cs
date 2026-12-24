using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Webhooks;

namespace QrManager.Infrastructure.BackgroundServices;

/// <summary>
/// Sends webhook deliveries, up to 32 at once and 4 for one organization, so a slow customer holds up only itself. Several
/// instances can run: each claims its own rows. If one dies, its claims run out and another instance sends them again.
/// </summary>
public sealed class WebhookWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<WebhookWorker> logger) : BackgroundService
{
    private const int MaxParallel = 32;
    private const int MaxPerOrganization = 4;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var running = new List<Task>();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                running.RemoveAll(t => t.IsCompleted);
                var claimed = running.Count < MaxParallel ? await StartAsync(MaxParallel - running.Count, running, stoppingToken) : 0;
                // No waiting for a whole batch: the next claim starts as soon as one delivery ends.
                if (claimed == 0) await Task.WhenAny([.. running, Task.Delay(Pause, clock, stoppingToken)]);
                stoppingToken.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down: unfinished deliveries are sent again when their claim runs out.
        }
        await Task.WhenAll(running);
    }

    private async Task<int> StartAsync(int count, List<Task> running, CancellationToken ct)
    {
        try
        {
            var claim = Guid.NewGuid().ToString("N");
            await using var scope = scopes.CreateAsyncScope();
            using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
            var ids = await scope.ServiceProvider.GetRequiredService<IWebhookStore>().ClaimAsync(claim, count, MaxPerOrganization, Lease, ct);
            running.AddRange(ids.Select(id => DeliverAsync(id, claim, ct)));
            return ids.Count;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Webhook deliveries could not be claimed; trying again.");
            return 0;
        }
    }

    private async Task DeliverAsync(long id, string claim, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
            await scope.ServiceProvider.GetRequiredService<IWebhookDeliveryService>().DeliverAsync(id, claim, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Webhook delivery {DeliveryId} failed; it is sent again when its claim runs out.", id);
        }
    }
}
