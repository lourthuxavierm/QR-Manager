using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Security;

namespace QrManager.API.Authorization;

/// <summary>
/// Requires a permission the caller holds now, read from the database: a removed role or a suspended membership stops
/// working at once, not when the access token expires. Services check the branch as well.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequirePermissionAttribute(string code) : Attribute, IAsyncAuthorizationFilter
{
    public string Code { get; } = code;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true) return; // [Authorize] answers 401
        var access = await http.RequestServices.GetRequiredService<IAccessService>().GetAsync(http.RequestAborted);
        if (!access.Has(Code)) context.Result = Forbidden.Result(http, "Your role doesn't allow this. Ask an administrator for access.");
    }
}

/// <summary>A signed-in person who is an active member, for actions that need no special permission. API keys are refused.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireMemberAttribute : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true) return;
        var access = await http.RequestServices.GetRequiredService<IAccessService>().GetAsync(http.RequestAborted);
        if (!access.IsActive || access.UserId is null) context.Result = Forbidden.Result(http, "Sign in as a member of this organization.");
    }
}

internal static class Forbidden
{
    public static ObjectResult Result(HttpContext http, string message) =>
        new(ApiResponse<object>.Fail(message, null, http.TraceIdentifier)) { StatusCode = StatusCodes.Status403Forbidden };
}
