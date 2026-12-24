using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Branding;

namespace QrManager.API.Startup;

/// <summary>Set on requests that did not arrive on one of our own hosts. <paramref name="OrganizationId"/> is 0 when nobody owns the host.</summary>
public sealed record CustomHost(long OrganizationId);

/// <summary>
/// Custom short-link domains. On a customer's domain the API answers only <c>/r/…</c> and health checks. Short links on a host nobody
/// owns are not found. Our own hosts pass without any lookup.
/// </summary>
public static class CustomHosts
{
    public const string KeyHeader = "X-Internal-Key";

    /// <summary>Place after UseForwardedHeaders: X-Forwarded-Host then counts only when a known proxy sent it.</summary>
    public static void UseCustomHosts(this WebApplication app) => app.Use(async (context, next) =>
    {
        var services = context.RequestServices;
        var (host, path) = (context.Request.Host.Host, context.Request.Path);
        // Health probes use whatever address the platform gives them, and must answer even when the database is down.
        if (path == "/healthz" || path == "/readyz" || services.GetRequiredService<ShortLinkHosts>().IsOwn(host))
        {
            await next(context);
            return;
        }
        var owner = await services.GetRequiredService<IDomainDirectory>().FindOwnerAsync(host, context.RequestAborted);
        var isShortLink = path.StartsWithSegments("/r");
        if (owner is not null && !isShortLink)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        if (owner is null && isShortLink) UnknownHostLog.Warn(app.Logger, host);
        if (owner is not null || isShortLink) context.Features.Set(new CustomHost(owner ?? 0));
        await next(context);
    });

    /// <summary>For a proxy that asks before it requests a certificate (docs/08-devops/custom-domains.md). In memory: no DNS or per-domain query.</summary>
    public static void MapDomainCheck(this WebApplication app) =>
        app.MapGet("/internal/domains/allowed", async (HttpContext context, string? domain, IDomainDirectory directory, IOptions<CustomDomainOptions> options, CancellationToken ct) =>
            MayAsk(context, options.Value.InternalKey) && !string.IsNullOrWhiteSpace(domain) && await directory.FindOwnerAsync(domain, ct) is not null
                ? Results.Text("ok") : Results.NotFound()).RequireRateLimiting(RateLimits.Internal).ExcludeFromDescription();

    /// <summary>The key, in a header or in the query for a proxy that can't send headers. Without a configured key, only this machine.</summary>
    private static bool MayAsk(HttpContext context, string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return context.Connection.RemoteIpAddress is { } address && System.Net.IPAddress.IsLoopback(address);
        var sent = context.Request.Headers[KeyHeader].ToString() is { Length: > 0 } header ? header : context.Request.Query["key"].ToString();
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(sent)), SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    /// <summary>A proxy that rewrites the Host header would make every printed code fail, so this must be easy to find in the log.</summary>
    private static class UnknownHostLog
    {
        private static long _next;

        public static void Warn(ILogger logger, string host)
        {
            var (now, next) = (Environment.TickCount64, Interlocked.Read(ref _next));
            if (now < next || Interlocked.CompareExchange(ref _next, now + 60_000, next) != next) return;
            logger.LogWarning("Short links were requested on the unknown host {Host} and answered 404. If this is an address of ours, add it to CustomDomains:OwnHosts.", host);
        }
    }
}
