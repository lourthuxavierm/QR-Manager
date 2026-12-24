using Microsoft.AspNetCore.Mvc;
using QrManager.API.Authorization;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.Security;
using QrManager.Domain.Enums;

namespace QrManager.API.Controllers;

public sealed record MemberStatusBody(MembershipStatus Status);

/// <summary>The current organization. Routes carry no organization ID: it always comes from the signed-in identity.</summary>
[Route("api/v1/organization")]
public sealed class OrganizationController(IOrganizationService organizations) : BaseApiController
{
    [RequirePermission("organization.view"), HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => OkResponse(await organizations.GetAsync(OrgId, ct));

    [RequirePermission("organization.manage"), HttpPut]
    public async Task<IActionResult> Update(UpdateOrganizationRequest body, CancellationToken ct) => OkResponse(await organizations.UpdateAsync(OrgId, body, ct));
}

/// <summary>Which reminder emails the organization wants.</summary>
[Route("api/v1/organization/reminders")]
public sealed class ReminderSettingsController(IReminderSettingsService settings) : BaseApiController
{
    [RequirePermission("organization.view"), HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => OkResponse(await settings.GetAsync(OrgId, ct));

    [RequirePermission("organization.manage"), HttpPut]
    public async Task<IActionResult> Update(ReminderSettingsDto body, CancellationToken ct) => OkResponse(await settings.UpdateAsync(OrgId, body, ct));
}

[Route("api/v1/branches")]
public sealed class BranchController(IOrganizationService organizations) : BaseApiController
{
    /// <summary>Holds only the branches the caller's roles cover.</summary>
    [RequirePermission("branches.view"), HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await organizations.ListBranchesAsync(OrgId, ct));

    [RequirePermission("branches.manage"), HttpPost]
    public async Task<IActionResult> Create(SaveBranchRequest body, CancellationToken ct) => OkResponse(await organizations.CreateBranchAsync(OrgId, body, ct));

    [RequirePermission("branches.manage"), HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveBranchRequest body, CancellationToken ct) => OkResponse(await organizations.UpdateBranchAsync(OrgId, id, body, ct));

    [RequirePermission("branches.manage"), HttpPut("{id:long}/status")]
    public async Task<IActionResult> ChangeStatus(long id, ChangeStatusRequest body, CancellationToken ct) => OkResponse(await organizations.ChangeBranchStatusAsync(OrgId, id, body.Status, ct));
}

[Route("api/v1/members")]
public sealed class MemberController(IMemberService members) : BaseApiController
{
    [RequirePermission("users.view"), HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await members.ListAsync(OrgId, ct));

    [RequirePermission("users.view"), HttpGet("invitations")]
    public async Task<IActionResult> Invitations(CancellationToken ct) => OkResponse(await members.ListInvitationsAsync(OrgId, ct));

    [RequirePermission("users.manage"), HttpPost("invitations")]
    public async Task<IActionResult> Invite(InviteMemberRequest body, CancellationToken ct)
    {
        await members.InviteAsync(OrgId, body, ct);
        return Done("Invitation sent.");
    }

    [RequirePermission("users.manage"), HttpDelete("invitations/{id:long}")]
    public async Task<IActionResult> RevokeInvitation(long id, CancellationToken ct)
    {
        await members.RevokeInvitationAsync(OrgId, id, ct);
        return Done("Invitation cancelled.");
    }

    [RequirePermission("users.manage"), HttpPut("{userId:long}/roles")]
    public async Task<IActionResult> SetRoles(long userId, SetRolesRequest body, CancellationToken ct)
    {
        await members.SetRolesAsync(OrgId, userId, body, ct);
        return Done("Roles updated.");
    }

    [RequirePermission("users.manage"), HttpPut("{userId:long}/status")]
    public async Task<IActionResult> SetStatus(long userId, MemberStatusBody body, CancellationToken ct)
    {
        await members.SetStatusAsync(OrgId, userId, body.Status, ct);
        return Done("Member updated.");
    }

    [RequireMember, HttpPost("{userId:long}/transfer-ownership")]
    public async Task<IActionResult> TransferOwnership(long userId, CancellationToken ct)
    {
        await members.TransferOwnershipAsync(OrgId, userId, ct);
        return Done("Ownership transferred.");
    }
}

[Route("api/v1/roles")]
public sealed class RoleController(IMemberService members) : BaseApiController
{
    [RequirePermission("users.view"), HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => OkResponse(await members.ListRolesAsync(OrgId, ct));

    [RequirePermission("users.view"), HttpGet("permissions")]
    public async Task<IActionResult> Permissions(CancellationToken ct) => OkResponse(await members.ListPermissionsAsync(ct));

    [RequirePermission("roles.manage"), HttpPost]
    public async Task<IActionResult> Create(SaveRoleRequest body, CancellationToken ct) => OkResponse(await members.SaveRoleAsync(OrgId, null, body, ct));

    [RequirePermission("roles.manage"), HttpPut("{id:long}")]
    public async Task<IActionResult> Update(long id, SaveRoleRequest body, CancellationToken ct) => OkResponse(await members.SaveRoleAsync(OrgId, id, body, ct));

    [RequirePermission("roles.manage"), HttpDelete("{id:long}")]
    public async Task<IActionResult> Archive(long id, CancellationToken ct)
    {
        await members.ArchiveRoleAsync(OrgId, id, ct);
        return Done("Role archived.");
    }
}

[Route("api/v1/audit-logs")]
public sealed class AuditLogController(IAuditLogService audit, ISecurityEventService security) : BaseApiController
{
    [RequirePermission("audit.view"), HttpGet]
    public async Task<IActionResult> List([FromQuery] PagedQuery query, [FromQuery] AuditFilter filter, CancellationToken ct) => OkResponse(await audit.ListAsync(OrgId, query, filter, ct));

    [RequirePermission("audit.view"), HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken ct) => OkResponse(await audit.GetOptionsAsync(OrgId, ct));

    [RequirePermission("audit.view"), HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? search, [FromQuery] AuditFilter filter, CancellationToken ct) => FileResponse(await audit.ExportAsync(OrgId, search, filter, ct));

    /// <summary>Sign-in, password and key events, for the owner.</summary>
    [RequirePermission("audit.view"), HttpGet("security")]
    public async Task<IActionResult> Security([FromQuery] PagedQuery query, CancellationToken ct) => OkResponse(await security.ListAsync(OrgId, query, ct));
}
