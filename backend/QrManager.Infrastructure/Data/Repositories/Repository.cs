using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Data.Repositories;

public sealed class Repository<TEntity>(QrManagerDbContext db) : IRepository<TEntity> where TEntity : class
{
    public async Task AddAsync(TEntity entity, CancellationToken ct = default) => await db.Set<TEntity>().AddAsync(entity, ct);

    public void Remove(TEntity entity) => db.Set<TEntity>().Remove(entity);

    public IQueryable<TEntity> Query() => db.Set<TEntity>();
}
