using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Branding;

public interface IDomainDirectory
{
    /// <summary>The organization that owns a verified custom domain, or null. Never call it for our own hosts.</summary>
    Task<long?> FindOwnerAsync(string host, CancellationToken ct = default);
    /// <summary>Reads the list again on the next lookup. Other instances notice a change within a minute.</summary>
    void Refresh();
}

/// <summary>
/// The verified domains of all organizations, kept in memory for a minute. The whole list is loaded at once, so requests with
/// invented host names can't cause queries. It ignores plans, retirement and failed checks: printed codes must keep working.
/// Domains on the platform's blocked list are left out.
/// </summary>
public sealed class DomainDirectory(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DomainDirectory> logger) : IDomainDirectory
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(10);

    private sealed record Snapshot(Dictionary<string, long> Owners, DateTimeOffset ReloadAt);

    private readonly SemaphoreSlim _loading = new(1, 1);
    private volatile Snapshot? _snapshot;
    private volatile bool _changed;

    public async Task<long?> FindOwnerAsync(string host, CancellationToken ct = default) =>
        (await CurrentAsync(ct)).Owners.TryGetValue(ShortLinkHosts.Clean(host), out var owner) ? owner : null;

    public void Refresh() => _changed = true;

    private bool IsFresh(Snapshot? snapshot) => snapshot is not null && !_changed && clock.GetUtcNow() < snapshot.ReloadAt;

    private async Task<Snapshot> CurrentAsync(CancellationToken ct)
    {
        if (_snapshot is { } known && IsFresh(known)) return known;
        await _loading.WaitAsync(ct);
        try
        {
            if (_snapshot is { } loaded && IsFresh(loaded)) return loaded;
            _changed = false; // before the query: a change during it causes another load
            try
            {
                return _snapshot = new Snapshot(await LoadAsync(ct), clock.GetUtcNow() + Keep);
            }
            catch (Exception ex) when (ex is not OperationCanceledException && _snapshot is not null)
            {
                logger.LogError(ex, "The custom domain list could not be read; the last known list stays in use.");
                return _snapshot = _snapshot with { ReloadAt = clock.GetUtcNow() + RetryAfterFailure };
            }
            catch
            {
                _changed = true;
                throw;
            }
        }
        finally
        {
            _loading.Release();
        }
    }

    private async Task<Dictionary<string, long>> LoadAsync(CancellationToken ct)
    {
        // Its own scope: the caller may be inside a transaction of one tenant.
        await using var scope = scopes.CreateAsyncScope();
        using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
        var owners = (await scope.ServiceProvider.GetRequiredService<IRepository<CustomDomain>>().Query().Where(d => d.VerificationStatus == DomainStatus.Verified)
            .Select(d => new { d.DomainName, d.OrganizationId }).ToListSafeAsync(ct)).ToDictionary(d => d.DomainName, d => d.OrganizationId);
        if (owners.Count == 0) return owners;
        var names = owners.Keys.SelectMany(WithParents).Distinct().ToList();
        var blocked = (await scope.ServiceProvider.GetRequiredService<IRepository<BlockedDomain>>().Query().Where(b => b.IsActive && names.Contains(b.DomainName))
            .Select(b => b.DomainName).ToListSafeAsync(ct)).ToHashSet();
        return blocked.Count == 0 ? owners : owners.Where(o => !WithParents(o.Key).Any(blocked.Contains)).ToDictionary();
    }

    private static IEnumerable<string> WithParents(string name)
    {
        var labels = name.Split('.');
        return Enumerable.Range(0, labels.Length - 1).Select(i => string.Join('.', labels[i..]));
    }
}
