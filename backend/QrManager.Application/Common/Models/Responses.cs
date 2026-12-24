namespace QrManager.Application.Common.Models;

public sealed class ApiResponse<T>
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public T? Data { get; set; }
    public List<string> Errors { get; set; } = [];
    public string? CorrelationId { get; set; }

    public static ApiResponse<T> Ok(T data, string? correlationId = null, string message = "Success") => new()
    {
        Success = true, Message = message, Data = data, CorrelationId = correlationId,
    };

    public static ApiResponse<T> Fail(string message, List<string>? errors = null, string? correlationId = null) => new()
    {
        Success = false, Message = message, Errors = errors ?? [], CorrelationId = correlationId,
    };
}

/// <summary><c>PageNumber</c> starts at 1.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int PageNumber, int PageSize);

/// <summary>Paging and search from the query string; values outside the allowed range are clamped.</summary>
public record PagedQuery(int PageNumber = 1, int PageSize = 25, string? Search = null)
{
    public int Page => Math.Clamp(PageNumber, 1, 100_000);
    public int Size => Math.Clamp(PageSize, 1, 100);
    public string? Term => string.IsNullOrWhiteSpace(Search) ? null : Search.Trim().ToLowerInvariant();
}

/// <summary>A generated file.</summary>
public sealed record FileResult(byte[] Content, string ContentType, string FileName);
