using System.Linq.Expressions;

namespace QrManager.Application.Common.Extensions;

/// <summary>
/// Async query operators for any repository <c>Query()</c> result: asynchronous when the query comes from EF Core (its
/// queries are <see cref="IAsyncEnumerable{T}"/>), plain LINQ for the in-memory repositories in tests. This keeps the
/// Application layer free of an EF Core reference. One query at a time per request: never combine them with Task.WhenAll.
/// </summary>
public static class QueryableAsyncExtensions
{
    public static async Task<List<T>> ToListSafeAsync<T>(this IQueryable<T> query, CancellationToken ct = default)
    {
        if (query is not IAsyncEnumerable<T> source) return Enumerable.ToList(query);
        var items = new List<T>();
        await foreach (var item in source.WithCancellation(ct)) items.Add(item);
        return items;
    }

    public static async Task<T?> FirstOrDefaultSafeAsync<T>(this IQueryable<T> query, CancellationToken ct = default) =>
        (await Queryable.Take(query, 1).ToListSafeAsync(ct)) is [var first, ..] ? first : default;

    public static Task<T?> FirstOrDefaultSafeAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken ct = default) =>
        Queryable.Where(query, predicate).FirstOrDefaultSafeAsync(ct);

    public static async Task<bool> AnySafeAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken ct = default) =>
        (await Queryable.Take(Queryable.Select(Queryable.Where(query, predicate), _ => 1), 1).ToListSafeAsync(ct)).Count > 0;

    /// <summary>Counted in the database: a constant group with one count row, or no row when nothing matches.</summary>
    public static async Task<int> CountSafeAsync<T>(this IQueryable<T> query, CancellationToken ct = default) =>
        (await Queryable.Select(Queryable.GroupBy(query, _ => 1), g => g.Count()).ToListSafeAsync(ct)) is [var count, ..] ? count : 0;

    public static DateTime? AsUtc(this DateTime? value) => value is { } v
        ? v.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : v.ToUniversalTime()
        : null;
}
