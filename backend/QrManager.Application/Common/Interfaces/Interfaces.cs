using QrManager.Domain.Entities;

namespace QrManager.Application.Common.Interfaces;

public interface IRepository<TEntity> where TEntity : class
{
    Task AddAsync(TEntity entity, CancellationToken ct = default);
    void Remove(TEntity entity);
    /// <summary>Filtered to the current organization for tenant records.</summary>
    IQueryable<TEntity> Query();
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Runs several saves as one transaction. With <paramref name="lockKey"/>, calls with the same key run one at a time.
    /// Enter the tenant scope before calling it.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work, string? lockKey = null, CancellationToken ct = default);
}

public interface ICurrentUserService
{
    long? OrganizationId { get; }
    long? UserId { get; }
    /// <summary>Set when the request was signed in with an API key instead of a user.</summary>
    long? ApiKeyId { get; }
}

public interface IPasswordHasher
{
    string HashPassword(string password);
    bool VerifyPassword(string hashedPassword, string providedPassword);
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user, long organizationId);
}

public interface IEmailSender
{
    /// <summary>Throws when no mail server is configured outside Development, so a lost link is never silent.</summary>
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>Encodes text to a QR matrix: true is a dark module, with no quiet zone.</summary>
public interface IQrMatrixEncoder
{
    /// <param name="highCorrection">Level H (30%) when a logo covers part of the symbol, otherwise M (15%).</param>
    bool[,] Encode(string text, bool highCorrection);
}

/// <summary>Hands a scan to the background writer. Never blocks or fails a redirect.</summary>
public interface IScanQueue
{
    bool TryEnqueue(ScanEvent scan, DateOnly localDate);
}

/// <summary>A scan and the calendar day it counts for in the organization's time zone.</summary>
public sealed record QueuedScan(ScanEvent Scan, DateOnly LocalDate);

public interface IScanStore
{
    /// <summary>Saves the events and adds them to the daily totals, all or nothing.</summary>
    Task SaveAsync(IReadOnlyList<QueuedScan> scans, CancellationToken ct = default);
}

/// <summary>Encrypts secrets that must be read back, such as authenticator keys and webhook signing secrets. Never use it for passwords.</summary>
public interface ISecretProtector
{
    /// <param name="purpose">Binds the result to its use: text protected for one purpose can't be opened for another.</param>
    string Protect(string plainText, string purpose);
    string Unprotect(string protectedText, string purpose);
}

/// <summary>A job of the daily maintenance worker. Runs in the platform scope and must be safe to repeat and to run on several instances.</summary>
public interface IDailyTask
{
    string Name { get; }
    Task RunAsync(CancellationToken ct = default);
}

public interface IDatabaseMaintenance
{
    Task<bool> CanConnectAsync(CancellationToken ct = default);
    /// <summary>Creates scan partitions for this month and the next ones.</summary>
    Task EnsureScanPartitionsAsync(int monthsAhead, CancellationToken ct = default);
    Task<int> DeleteScansBeforeAsync(DateTime cutoffUtc, CancellationToken ct = default);
}
