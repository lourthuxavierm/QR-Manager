using Microsoft.EntityFrameworkCore;
using Npgsql;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Data;

public sealed class UnitOfWork(QrManagerDbContext db) : IUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("The record was changed by another request. Reload it and try again.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException("The record already exists: another request created it first.");
        }
    }

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work, string? lockKey = null, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Released on commit or rollback.
        if (lockKey is not null) await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }
}
