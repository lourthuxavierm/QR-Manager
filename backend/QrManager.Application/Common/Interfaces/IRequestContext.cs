namespace QrManager.Application.Common.Interfaces;

/// <summary>Where the current request came from. Empty in jobs.</summary>
public interface IRequestContext
{
    string? IpAddress { get; }
    /// <summary>A summary such as "Chrome on Windows"; the full header is never kept.</summary>
    string? UserAgent { get; }
    /// <summary>The correlation ID that error responses show.</summary>
    string? RequestId { get; }
}

/// <summary>Used where there is no request: jobs and tests.</summary>
public sealed class NoRequestContext : IRequestContext
{
    public string? IpAddress => null;
    public string? UserAgent => null;
    public string? RequestId => null;
}
