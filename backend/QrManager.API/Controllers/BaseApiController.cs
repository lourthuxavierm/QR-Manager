using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;

namespace QrManager.API.Controllers;

/// <summary>Every controller needs a signed-in caller unless an endpoint opts out with [AllowAnonymous].</summary>
[ApiController]
[Authorize]
public abstract class BaseApiController : ControllerBase
{
    private ICurrentUserService CurrentUser => HttpContext.RequestServices.GetRequiredService<ICurrentUserService>();

    /// <summary>The tenant, from the verified identity.</summary>
    protected long OrgId => CurrentUser.OrganizationId ?? throw new ForbiddenException("Sign in to an organization first.");
    protected long UserId => CurrentUser.UserId ?? throw new ForbiddenException("This action needs a signed-in person, not an API key.");
    protected string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    protected IActionResult OkResponse<T>(T data, string message = "Success") => Ok(ApiResponse<T>.Ok(data, HttpContext.TraceIdentifier, message));
    protected IActionResult Done(string message) => Ok(ApiResponse<object?>.Ok(null, HttpContext.TraceIdentifier, message));
    protected IActionResult FileResponse(Application.Common.Models.FileResult file) => File(file.Content, file.ContentType, file.FileName);
}
