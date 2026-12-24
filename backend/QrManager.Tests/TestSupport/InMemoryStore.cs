using System.Collections;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Common;
using QrManager.Domain.Entities;

namespace QrManager.Tests.TestSupport;

/// <summary>Tables in memory, shared by the repositories of one test.</summary>
public sealed class InMemoryDatabase
{
    private readonly Dictionary<Type, IList> _tables = [];
    private long _nextId = 100;

    public object Gate { get; } = new();

    public List<T> Table<T>() where T : class
    {
        lock (Gate)
        {
            if (!_tables.TryGetValue(typeof(T), out var table)) _tables[typeof(T)] = table = new List<T>();
            return (List<T>)table;
        }
    }

    public long NextId() => Interlocked.Increment(ref _nextId);
}

/// <summary>
/// Applies the same tenant filter as the DbContext: nothing without a tenant, one tenant's rows with one, everything in
/// the platform scope. So a service that would leak rows in production also leaks them here, and the test fails.
/// </summary>
public sealed class InMemoryRepository<T>(InMemoryDatabase database, ITenantScope scope, ICurrentUserService currentUser, TimeProvider clock) : IRepository<T> where T : class
{
    public Task AddAsync(T entity, CancellationToken ct = default)
    {
        if (!scope.IsPlatform && entity is ITenantOwned owned && owned.OrganizationId != Tenant)
            throw new InvalidOperationException($"Row-level security would refuse this {typeof(T).Name}: tenant {Tenant}, row {owned.OrganizationId}.");
        if (entity is Entity { Id: 0 }) typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(entity, database.NextId());
        if (entity is CreatedEntity created)
        {
            created.CreatedAt = clock.GetUtcNow().UtcDateTime;
            created.CreatedBy ??= currentUser.UserId;
            if (entity is AuditableEntity auditable) auditable.UpdatedAt = created.CreatedAt;
        }
        lock (database.Gate) database.Table<T>().Add(entity);
        return Task.CompletedTask;
    }

    public void Remove(T entity)
    {
        lock (database.Gate) database.Table<T>().Remove(entity);
    }

    public IQueryable<T> Query()
    {
        lock (database.Gate) return database.Table<T>().Where(Visible).ToList().AsQueryable();
    }

    private long? Tenant => scope.OverrideOrganizationId ?? currentUser.OrganizationId;

    private bool Visible(T entity) => scope.IsPlatform || entity switch
    {
        ITenantOwned owned => Tenant is { } tenant && owned.OrganizationId == tenant,
        ITenantOptional optional => optional.OrganizationId is null || optional.OrganizationId == Tenant,
        _ => true,
    };
}

/// <summary>Entities are changed in place, so there is nothing to save. Rollback is not simulated.</summary>
public sealed class InMemoryUnitOfWork : IUnitOfWork
{
    private static readonly SemaphoreSlim Lock = new(1, 1);

    public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, string? lockKey = null, CancellationToken ct = default)
    {
        await Lock.WaitAsync(ct);
        try { return await work(); }
        finally { Lock.Release(); }
    }
}

public sealed class InMemoryScanStore(IRepository<ScanEvent> events, IRepository<ScanDailyAggregate> daily, TimeProvider clock) : IScanStore
{
    public async Task SaveAsync(IReadOnlyList<QueuedScan> scans, CancellationToken ct = default)
    {
        foreach (var (scan, date) in scans)
        {
            await events.AddAsync(scan, ct);
            var day = daily.Query().FirstOrDefault(d => d.QrCodeId == scan.QrCodeId && d.ScanDate == date);
            if (day is null) await daily.AddAsync(day = ScanDailyAggregate.Create(scan.OrganizationId, scan.QrCodeId, date), ct);
            day.Add(scan.IsEligible ? 1 : 0, scan.IsBot ? 1 : 0, clock.GetUtcNow().UtcDateTime);
        }
    }
}
