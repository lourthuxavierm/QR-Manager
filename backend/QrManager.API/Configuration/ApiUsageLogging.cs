using System.Diagnostics;
using System.Text.RegularExpressions;
using QrManager.Application.Services.Billing;

namespace QrManager.API.Configuration;

/// <summary>
/// Logs requests that carry a genuine API key: accepted ones, and refused ones when the key is expired, revoked, outside
/// the plan or over the rate limit. Never the path, the query string, the body or the key.
/// </summary>
public static partial class ApiUsageLogging
{
    private const string UnknownRoute = "(unknown)";
    private static readonly object Item = new();
    private static readonly string[] Methods = ["GET", "POST", "PUT", "DELETE", "PATCH", "HEAD", "OPTIONS"];

    private sealed record Caller(ApiKeyIdentity Key, string Endpoint);

    /// <summary>Called when the key is checked. The route is read here because the error handler clears it later.</summary>
    public static void Attach(HttpContext context, ApiKeyIdentity key)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
            context.Items[Item] = new Caller(key, Template((context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText));
    }

    /// <summary>Goes before the error handler, so it sees the final status.</summary>
    public static void UseApiUsageLog(this WebApplication app)
    {
        var queue = app.Services.GetRequiredService<IApiUsageQueue>();
        var clock = app.Services.GetRequiredService<TimeProvider>();
        app.Use(async (context, next) =>
        {
            var (startedAt, start) = (clock.GetUtcNow().UtcDateTime, Stopwatch.GetTimestamp());
            try
            {
                await next(context);
            }
            finally
            {
                if (context.Items[Item] is Caller caller)
                {
                    // 499: the client went away before there was an answer.
                    var status = context.RequestAborted.IsCancellationRequested && !context.Response.HasStarted ? 499 : context.Response.StatusCode;
                    var method = Methods.Contains(context.Request.Method) ? context.Request.Method : "OTHER";
                    queue.TryEnqueue(new ApiCall(caller.Key.OrganizationId, caller.Key.KeyId, method, caller.Endpoint, status,
                        (int)Math.Min(Stopwatch.GetElapsedTime(start).TotalMilliseconds, int.MaxValue), context.TraceIdentifier, startedAt));
                }
            }
        });
    }

    /// <summary>"api/v1/qr-codes/{id:long}" to "/api/v1/qr-codes/{id}".</summary>
    public static string Template(string? pattern) => string.IsNullOrEmpty(pattern) ? UnknownRoute : "/" + Constraint().Replace(pattern, "}").TrimStart('/');

    [GeneratedRegex(@":[^{}]*\}")]
    private static partial Regex Constraint();
}
