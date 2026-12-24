using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Analytics;

namespace QrManager.API.Configuration;

/// <summary>The caller's address (after the trusted proxies), a browser summary and the correlation ID. Public scans never use it.</summary>
public sealed class RequestContext(IHttpContextAccessor accessor) : IRequestContext
{
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress is { } ip ? (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString() : null;

    public string? UserAgent
    {
        get
        {
            if (accessor.HttpContext is not { } http) return null;
            var client = ClientInfo.Parse(http.Request.Headers.UserAgent);
            return client.IsBot ? "Script or unknown browser" : $"{client.Browser} on {client.OperatingSystem}";
        }
    }

    public string? RequestId => accessor.HttpContext?.TraceIdentifier;
}
