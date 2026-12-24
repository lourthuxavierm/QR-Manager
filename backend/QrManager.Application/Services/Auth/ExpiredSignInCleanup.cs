using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Auth;

/// <summary>Removes half-finished sign-ins a day after they expired. They hold the email and name the provider sent.</summary>
public sealed class ExpiredSignInCleanup(IRepository<SignInChallenge> challenges, IRepository<ExternalSignIn> visits, IUnitOfWork unitOfWork, TimeProvider clock) : IDailyTask
{
    private const int BatchSize = 500;

    public string Name => "expired sign-ins";

    public async Task RunAsync(CancellationToken ct = default)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-1);
        await RemoveAsync(challenges, () => challenges.Query().Where(c => c.ExpiresAt < cutoff).OrderBy(c => c.Id), ct);
        await RemoveAsync(visits, () => visits.Query().Where(v => v.ExpiresAt < cutoff).OrderBy(v => v.Id), ct);
    }

    private async Task RemoveAsync<T>(IRepository<T> repository, Func<IQueryable<T>> expired, CancellationToken ct) where T : class
    {
        List<T> batch;
        do
        {
            batch = await expired().Take(BatchSize).ToListSafeAsync(ct);
            foreach (var row in batch) repository.Remove(row);
            await unitOfWork.SaveChangesAsync(ct);
        }
        while (batch.Count == BatchSize);
    }
}
