using Microsoft.AspNetCore.Authorization;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.API.Authorization;

/// <summary>Antony Soft staff only. Read from the database on every call.</summary>
public static class PlatformAdminPolicy
{
    public const string Name = "PlatformAdmin";
}

public sealed class PlatformAdminRequirement : IAuthorizationRequirement;

public sealed class PlatformAdminHandler(ICurrentUserService currentUser, IRepository<User> users) : AuthorizationHandler<PlatformAdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PlatformAdminRequirement requirement)
    {
        if (currentUser.UserId is { } id && await users.Query().AnySafeAsync(u => u.Id == id && u.IsPlatformAdmin && u.RecordStatus == RecordStatus.Active))
            context.Succeed(requirement);
    }
}
