using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using QrManager.API.Authorization;
using QrManager.API.Configuration;
using QrManager.Application;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Infrastructure;

namespace QrManager.API.Startup;

public static class RateLimits
{
    public const string SignIn = "sign-in";
    public const string Session = "session";
    public const string PublicForm = "public-form";
    public const string Redirect = "redirect";
    public const string PaymentWebhook = "payment-webhook";
    public const string DnsCheck = "dns-check";
    public const string Internal = "internal";
    public const string CodePassword = "code-password";
}

public static class ApiStartup
{
    public static void AddQrManagerApi(this WebApplicationBuilder builder)
    {
        var (services, configuration) = (builder.Services, builder.Configuration);
        // Bulk CSV (1 MB as text) and a logo fit; anything larger is refused before it is read.
        builder.WebHost.ConfigureKestrel(k => { k.AddServerHeader = false; k.Limits.MaxRequestBodySize = 3 * 1024 * 1024; });
        services.AddOptions<AppOptions>().Bind(configuration.GetSection("App"))
            .Validate(o => builder.Environment.IsDevelopment() || o.HasPublicShortLink, "App:ShortLinkBaseUrl must be a public https address outside Development.")
            .Validate(o => builder.Environment.IsDevelopment() || o.RequireAdminTwoStep, "App:RequireAdminTwoStep can be switched off in Development only.")
            .Validate(o => o.ScanRetentionDays >= 0, "App:ScanRetentionDays can't be negative.")
            .Validate(o => o.ApiUsageRetentionDays >= 0, "App:ApiUsageRetentionDays can't be negative.")
            .Validate(o => o.SecurityEventRetentionDays >= 0, "App:SecurityEventRetentionDays can't be negative.")
            .ValidateOnStart();
        services.AddOptions<CustomDomainOptions>().Bind(configuration.GetSection("CustomDomains"))
            .Validate(o => Uri.TryCreate(o.DnsUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback), "CustomDomains:DnsUrl must be an https address.")
            .ValidateOnStart();
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IRequestContext, RequestContext>();
        services.AddSingleton<RefreshTokenCookie>();
        services.AddSingleton<ExternalSignInCookie>();
        services.AddQrManagerApplication();
        services.AddQrManagerInfrastructure(configuration);

        builder.AddQrManagerAuthentication();
        services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, PlatformAdminHandler>();
        services.AddAuthorizationBuilder().AddPolicy(PlatformAdminPolicy.Name, p => p.RequireAuthenticatedUser().AddRequirements(new PlatformAdminRequirement()));

        services.AddExceptionHandler<ApiExceptionHandler>();
        services.AddProblemDetails();
        services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false)))
            .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(ApiResponse<object>.Fail(
                "Check the highlighted values and try again.",
                [.. context.ModelState.Where(e => e.Value?.Errors.Count > 0).Select(e => e.Key.TrimStart('$', '.')).Where(k => k.Length > 0)], context.HttpContext.TraceIdentifier)));
        services.AddApiDocs();
        AddRateLimits(services);

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
            options.ForwardLimit = configuration.GetValue("ForwardedHeaders:ForwardLimit", 1);
            // Without this list only loopback proxies are believed, so a client can't choose its own IP address.
            foreach (var value in (configuration["ForwardedHeaders:KnownNetworks"] ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(value));
        });
        services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });
    }

    public static void UseQrManagerPipeline(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.UseApiUsageLog();
        app.UseExceptionHandler();
        app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                if (!headers.ContainsKey("Cache-Control")) headers.CacheControl = "no-store";
                if (!headers.ContainsKey("Content-Security-Policy") && !context.Request.Path.StartsWithSegments("/scalar"))
                    headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                return Task.CompletedTask;
            });
            return next(context);
        });
        app.UseCustomHosts();
        // Not on a customer's domain: whether that name stays on https for a year is not ours to decide.
        if (!app.Environment.IsDevelopment()) app.UseWhen(c => c.Features.Get<CustomHost>() is null, own => own.UseHsts());
        app.UseRouting();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        app.MapControllers();
        app.MapApiDocs();
        app.MapDomainCheck();
        app.MapGet("/healthz", () => Results.Text("ok"));
        app.MapGet("/readyz", async (IDatabaseMaintenance database, CancellationToken ct) =>
            await database.CanConnectAsync(ct) ? Results.Text("ready") : Results.Text("database unavailable", statusCode: 503));
    }

    private static void AddRateLimits(IServiceCollection services) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, ct) =>
        {
            context.HttpContext.Response.Headers.RetryAfter = "60";
            await context.HttpContext.Response.WriteAsJsonAsync(ApiResponse<object>.Fail("Too many requests. Wait a minute and try again.", null, context.HttpContext.TraceIdentifier), ct);
        };
        static string Ip(HttpContext c) => c.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        static RateLimitPartition<string> PerMinute(string key, int permits) =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });

        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(c =>
            c.User.FindFirst(CurrentUserService.ApiKeyClaim) is { } key ? PerMinute($"key:{key.Value}", 120)
            : c.User.FindFirst("sub") is { } user ? PerMinute($"user:{user.Value}", 600)
            : RateLimitPartition.GetNoLimiter("anonymous"));
        options.AddPolicy(RateLimits.SignIn, c => PerMinute(Ip(c), 20));
        // Every page load refreshes the session, and an office shares one address.
        options.AddPolicy(RateLimits.Session, c => PerMinute(Ip(c), 300));
        options.AddPolicy(RateLimits.PublicForm, c => PerMinute(Ip(c), 5));
        // High, because a mobile network can put thousands of phones behind one address.
        options.AddPolicy(RateLimits.Redirect, c => PerMinute(Ip(c), 1200));
        // The gateway sends every customer's events from a few addresses, and tries again after a refusal.
        options.AddPolicy(RateLimits.PaymentWebhook, c => PerMinute(Ip(c), 600));
        options.AddPolicy(RateLimits.DnsCheck, c => PerMinute($"dns:{c.User.FindFirst("org_id")?.Value ?? Ip(c)}", 10));
        // One proxy asks for every new connection, and the answer comes from memory.
        options.AddPolicy(RateLimits.Internal, c => PerMinute($"internal:{Ip(c)}", 3000));
        // Checking a password is slow on purpose. This limits the work; CodePasswordGuard limits the guesses.
        options.AddPolicy(RateLimits.CodePassword, c => PerMinute(Ip(c), 120));
    });
}
