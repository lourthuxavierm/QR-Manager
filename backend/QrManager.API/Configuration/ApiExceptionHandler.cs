using Microsoft.AspNetCore.Diagnostics;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Models;
using QrManager.Domain.Common;

namespace QrManager.API.Configuration;

/// <summary>
/// Turns exceptions into the standard <see cref="ApiResponse{T}"/> body: not found 404, conflict 409, forbidden and plan
/// limit 403 (the latter with <c>PLAN_LIMIT</c> in <c>errors</c>), wrong credentials 401, other rule violations 400, everything else 500.
/// An <see cref="InvalidOperationException"/> is a rule violation only when the Domain threw it.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger, IHostEnvironment environment) : IExceptionHandler
{
    public const string PlanLimitCode = "PLAN_LIMIT";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested) return true;

        var (status, message) = Map(exception);
        var correlationId = httpContext.TraceIdentifier;
        if (status >= 500)
            logger.LogError(exception, "Unhandled exception for {Method} {Path} (correlation {CorrelationId})", httpContext.Request.Method, httpContext.Request.Path, correlationId);
        else
            logger.LogInformation("{Status} for {Method} {Path}: {Message}", status, httpContext.Request.Method, httpContext.Request.Path, exception.Message);
        if (httpContext.Response.HasStarted) return false;

        httpContext.Response.StatusCode = status;
        List<string>? errors = exception is PlanLimitException limit ? [PlanLimitCode, limit.Feature] : null;
        await httpContext.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(message, errors, correlationId), cancellationToken);
        return true;
    }

    private (int Status, string Message) Map(Exception exception) => exception switch
    {
        NotFoundException e => (404, e.Message),
        ConflictException e => (409, e.Message),
        ForbiddenException or PlanLimitException => (403, exception.Message),
        SignInException e => (401, e.Message),
        AppException e => (400, e.Message),
        ArgumentException e when IsDomain(e) => (400, e.Message),
        InvalidOperationException e when IsDomain(e) => (400, e.Message),
        BadHttpRequestException e => (e.StatusCode, e.StatusCode == 413 ? "The request is too large." : "The request is invalid."),
        _ => (500, environment.IsDevelopment() ? $"An unexpected error occurred: {exception.Message}" : "An unexpected error occurred."),
    };

    private static bool IsDomain(Exception exception) => exception.TargetSite?.DeclaringType?.Assembly == typeof(Entity).Assembly;
}
