using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.API.Authorization;

/// <summary>Antony Soft staff only. Read from the database on every call. Needs two-step verification (ADR-0008).</summary>
public static class PlatformAdminPolicy
{
    public const string Name = "PlatformAdmin";
}

public sealed class PlatformAdminRequirement : IAuthorizationRequirement;

public sealed class PlatformAdminHandler(ICurrentUserService currentUser, IRepository<User> users, IOptions<AppOptions> options) : AuthorizationHandler<PlatformAdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PlatformAdminRequirement requirement)
    {
        var optional = !options.Value.RequireAdminTwoStep;
        if (currentUser.UserId is { } id && await users.Query().AnySafeAsync(u => u.Id == id && u.IsPlatformAdmin && (optional || u.MfaEnabled) && u.RecordStatus == RecordStatus.Active))
            context.Succeed(requirement);
    }
}
