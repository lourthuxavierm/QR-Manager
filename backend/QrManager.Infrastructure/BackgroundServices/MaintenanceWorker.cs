using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;

namespace QrManager.Infrastructure.BackgroundServices;

/// <summary>At start and every day at 09:30 in India: scan partitions, scan retention, subscription and invoice status, then every <see cref="IDailyTask"/>. Safe to run on several instances.</summary>
public sealed class MaintenanceWorker(IServiceScopeFactory scopes, IOptions<AppOptions> options, TimeProvider clock, ILogger<MaintenanceWorker> logger) : BackgroundService
{
    /// <summary>The next daily run: 04:00 UTC, so reminder emails arrive in the morning whenever the API was started.</summary>
    public static DateTimeOffset NextRun(DateTimeOffset now)
    {
        var today = new DateTimeOffset(now.UtcDateTime.Date.AddHours(4), TimeSpan.Zero);
        return now < today ? today : today.AddDays(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                await StepAsync("scan partitions", s => s.GetRequiredService<IDatabaseMaintenance>().EnsureScanPartitionsAsync(3, stoppingToken));
                if (options.Value.ScanRetentionDays > 0)
                    await StepAsync("scan retention", s => s.GetRequiredService<IDatabaseMaintenance>().DeleteScansBeforeAsync(clock.GetUtcNow().UtcDateTime.AddDays(-options.Value.ScanRetentionDays), stoppingToken));
                await StepAsync("subscriptions", s => s.GetRequiredService<IBillingService>().AgeSubscriptionsAsync(stoppingToken));
                foreach (var name in TaskNames()) await StepAsync(name, s => s.GetServices<IDailyTask>().Single(t => t.Name == name).RunAsync(stoppingToken));
                var now = clock.GetUtcNow();
                await Task.Delay(NextRun(now) - now, clock, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    private List<string> TaskNames()
    {
        using var scope = scopes.CreateScope();
        return [.. scope.ServiceProvider.GetServices<IDailyTask>().Select(t => t.Name)];
    }

    /// <summary>One failing step does not stop the others.</summary>
    private async Task StepAsync(string name, Func<IServiceProvider, Task> step)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
            await step(scope.ServiceProvider);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Daily maintenance step failed: {Step}", name);
        }
    }
}
