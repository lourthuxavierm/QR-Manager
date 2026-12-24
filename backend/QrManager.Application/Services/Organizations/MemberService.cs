using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Organizations;

public sealed record RoleAssignmentDto(long RoleId, string RoleName, long? BranchId, string? BranchName);
public sealed record MemberDto(long UserId, string Name, string Email, bool IsOwner, MembershipStatus Status, DateTime? JoinedAt, DateTime? LastLoginAt, IReadOnlyList<RoleAssignmentDto> Roles, bool TwoStepEnabled);
public sealed record InvitationDto(long Id, string Email, string RoleName, string? BranchName, DateTime ExpiresAt, bool Expired);
public sealed record AssignmentRequest(long RoleId, long? BranchId = null);
public sealed record InviteMemberRequest(string Email, long RoleId, long? BranchId = null);
public sealed record SetRolesRequest(List<AssignmentRequest> Roles);

public sealed record PermissionDto(string Code, string Name, string? Description);
public sealed record RoleDto(long Id, string Code, string Name, string? Description, bool IsSystem, RecordStatus Status, IReadOnlyList<string> Permissions, int MemberCount);
public sealed record SaveRoleRequest(string Name, string? Description, List<string> Permissions);

public interface IMemberService
{
    Task<IReadOnlyList<MemberDto>> ListAsync(long organizationId, CancellationToken ct = default);
    Task<IReadOnlyList<InvitationDto>> ListInvitationsAsync(long organizationId, CancellationToken ct = default);
    Task InviteAsync(long organizationId, InviteMemberRequest request, CancellationToken ct = default);
    Task RevokeInvitationAsync(long organizationId, long id, CancellationToken ct = default);
    Task SetRolesAsync(long organizationId, long userId, SetRolesRequest request, CancellationToken ct = default);
    Task SetStatusAsync(long organizationId, long userId, MembershipStatus status, CancellationToken ct = default);
    Task TransferOwnershipAsync(long organizationId, long toUserId, CancellationToken ct = default);
    /// <summary>Turns off the two-step verification of a member who lost their phone and recovery codes.</summary>
    Task ResetTwoStepAsync(long organizationId, long userId, CancellationToken ct = default);
    Task<IReadOnlyList<PermissionDto>> ListPermissionsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<RoleDto>> ListRolesAsync(long organizationId, CancellationToken ct = default);
    Task<RoleDto> SaveRoleAsync(long organizationId, long? id, SaveRoleRequest request, CancellationToken ct = default);
    Task ArchiveRoleAsync(long organizationId, long id, CancellationToken ct = default);
}

/// <summary>Members, invitations and roles. A person can grant only permissions they hold themselves.</summary>
public sealed class MemberService(
    IRepository<OrganizationMembership> memberships, IRepository<User> users, IRepository<OrganizationInvitation> invitations, IRepository<Organization> organizations,
    IRepository<Role> roles, IRepository<UserRole> userRoles, IRepository<RolePermission> rolePermissions, IRepository<Permission> permissions,
    IRepository<Branch> branches, IUnitOfWork unitOfWork, IEntitlementService entitlements, IAccessService access, IAuditLogService audit,
    IEmailSender email, IOptions<AppOptions> options, TimeProvider clock, ITwoStepService twoStep) : IMemberService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<MemberDto>> ListAsync(long organizationId, CancellationToken ct = default)
    {
        var members = await memberships.Query().Where(m => m.OrganizationId == organizationId && m.MembershipStatus != MembershipStatus.Left).ToListSafeAsync(ct);
        var ids = members.Select(m => m.UserId).ToList();
        var people = (await users.Query().Where(u => ids.Contains(u.Id)).ToListSafeAsync(ct)).ToDictionary(u => u.Id);
        var assignments = await userRoles.Query().Where(r => r.OrganizationId == organizationId).ToListSafeAsync(ct);
        var roleNames = await RoleNamesAsync(organizationId, ct);
        var branchNames = await BranchNamesAsync(organizationId, ct);
        return [.. members.Where(m => people.ContainsKey(m.UserId)).Select(m =>
        {
            var user = people[m.UserId];
            return new MemberDto(user.Id, user.DisplayName, user.Email, m.IsOwner, m.MembershipStatus, m.JoinedAt, user.LastLoginAt,
                [.. assignments.Where(a => a.UserId == user.Id && roleNames.ContainsKey(a.RoleId))
                    .Select(a => new RoleAssignmentDto(a.RoleId, roleNames[a.RoleId], a.BranchId, a.BranchId is { } b ? branchNames.GetValueOrDefault(b) : null))], user.MfaEnabled);
        }).OrderByDescending(m => m.IsOwner).ThenBy(m => m.Name)];
    }

    public async Task<IReadOnlyList<InvitationDto>> ListInvitationsAsync(long organizationId, CancellationToken ct = default)
    {
        var open = await invitations.Query().Where(i => i.OrganizationId == organizationId && i.AcceptedAt == null && i.RevokedAt == null).ToListSafeAsync(ct);
        var roleNames = await RoleNamesAsync(organizationId, ct);
        var branchNames = await BranchNamesAsync(organizationId, ct);
        return [.. open.OrderByDescending(i => i.Id).Select(i => new InvitationDto(i.Id, i.NormalizedEmail, roleNames.GetValueOrDefault(i.RoleId, ""),
            i.BranchId is { } b ? branchNames.GetValueOrDefault(b) : null, i.ExpiresAt, i.ExpiresAt <= Now))];
    }

    public async Task InviteAsync(long organizationId, InviteMemberRequest request, CancellationToken ct = default)
    {
        await entitlements.RequireAsync(organizationId, Features.TeamMembers, ct);
        await CheckAssignmentsAsync(organizationId, [new AssignmentRequest(request.RoleId, request.BranchId)], ct);
        var token = SecureTokens.NewToken();
        var invitation = OrganizationInvitation.Create(organizationId, request.Email, request.RoleId, request.BranchId, SecureTokens.Hash(token), Now);

        var existing = await users.Query().FirstOrDefaultSafeAsync(u => u.NormalizedEmail == invitation.NormalizedEmail, ct);
        if (existing is not null && await memberships.Query().AnySafeAsync(m => m.OrganizationId == organizationId && m.UserId == existing.Id && m.MembershipStatus != MembershipStatus.Left, ct))
            throw new ConflictException("This person is already a member.");
        // A new invitation replaces an open one. Saved first: only one may be open per address.
        foreach (var open in await invitations.Query().Where(i => i.OrganizationId == organizationId && i.NormalizedEmail == invitation.NormalizedEmail && i.AcceptedAt == null && i.RevokedAt == null).ToListSafeAsync(ct))
            open.Revoke(Now);
        await unitOfWork.SaveChangesAsync(ct);

        await invitations.AddAsync(invitation, ct);
        await audit.RecordAsync(organizationId, "member.invited", "invitation", null, newValues: new { email = invitation.NormalizedEmail, request.RoleId, request.BranchId }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == organizationId, ct);
        await email.SendAsync(invitation.NormalizedEmail, $"Join {organization?.Name} on Antony QR Manager",
            $"You have been invited to {organization?.Name}. Open this link within 7 days:\n{options.Value.WebBaseUrl.TrimEnd('/')}/accept-invite#token={token}", ct);
    }

    public async Task RevokeInvitationAsync(long organizationId, long id, CancellationToken ct = default)
    {
        var invitation = await invitations.Query().FirstOrDefaultSafeAsync(i => i.OrganizationId == organizationId && i.Id == id, ct) ?? throw new NotFoundException("Invitation not found.");
        invitation.Revoke(Now);
        await audit.RecordAsync(organizationId, "member.invitation_revoked", "invitation", id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetRolesAsync(long organizationId, long userId, SetRolesRequest request, CancellationToken ct = default)
    {
        var membership = await FindMemberAsync(organizationId, userId, ct);
        if (membership.IsOwner) throw new AppException("The owner always has full access. Transfer ownership to change this.");
        if (request.Roles.Count == 0) throw new AppException("Choose at least one role.");
        await CheckAssignmentsAsync(organizationId, request.Roles, ct);
        var current = await userRoles.Query().Where(r => r.OrganizationId == organizationId && r.UserId == userId).ToListSafeAsync(ct);
        // The roles being taken away count too: nobody may demote someone with more access than their own.
        await CheckAssignmentsAsync(organizationId, [.. current.Select(r => new AssignmentRequest(r.RoleId, r.BranchId))], ct, removing: true);
        var wanted = request.Roles.Distinct().ToList();
        foreach (var role in current.Where(r => !wanted.Contains(new AssignmentRequest(r.RoleId, r.BranchId)))) userRoles.Remove(role);
        foreach (var add in wanted.Where(w => !current.Any(r => r.RoleId == w.RoleId && r.BranchId == w.BranchId)))
            await userRoles.AddAsync(UserRole.Assign(organizationId, userId, add.RoleId, add.BranchId), ct);
        await audit.RecordAsync(organizationId, "member.roles_changed", "user", userId,
            current.Select(r => new { r.RoleId, r.BranchId }).ToList(), wanted, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SetStatusAsync(long organizationId, long userId, MembershipStatus status, CancellationToken ct = default)
    {
        var membership = await FindMemberAsync(organizationId, userId, ct);
        var held = await userRoles.Query().Where(r => r.OrganizationId == organizationId && r.UserId == userId).ToListSafeAsync(ct);
        await CheckAssignmentsAsync(organizationId, [.. held.Select(r => new AssignmentRequest(r.RoleId, r.BranchId))], ct, removing: true);
        var before = membership.MembershipStatus;
        switch (status)
        {
            case MembershipStatus.Active: membership.Reactivate(); break;
            case MembershipStatus.Suspended: membership.Suspend(); break;
            case MembershipStatus.Left:
                membership.Leave();
                foreach (var role in held) userRoles.Remove(role);
                break;
            default: throw new AppException("Choose active, suspended or left.");
        }
        await audit.RecordAsync(organizationId, "member.status_changed", "user", userId, new { status = before.ToString() }, new { status = status.ToString() }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task TransferOwnershipAsync(long organizationId, long toUserId, CancellationToken ct = default)
    {
        var caller = await access.GetAsync(ct);
        if (!caller.IsOwner || caller.UserId is not { } ownerId) throw new ForbiddenException("Only the owner can transfer ownership.");
        if (toUserId == ownerId) throw new AppException("You are already the owner.");
        await unitOfWork.InTransactionAsync(async () =>
        {
            var from = await FindMemberAsync(organizationId, ownerId, ct);
            var to = await FindMemberAsync(organizationId, toUserId, ct);
            if (await organizations.Query().AnySafeAsync(o => o.Id == organizationId && o.RequireTwoStep, ct) && !await users.Query().AnySafeAsync(u => u.Id == toUserId && u.MfaEnabled, ct))
                throw new AppException("Your organization requires two-step verification. The new owner must turn it on first.");
            from.GiveUpOwnership();
            await unitOfWork.SaveChangesAsync(ct);
            to.ReceiveOwnership();
            await audit.RecordAsync(organizationId, "organization.ownership_transferred", "organization", organizationId, new { ownerUserId = ownerId }, new { ownerUserId = toUserId }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, $"owner:{organizationId}", ct);
    }

    public async Task ResetTwoStepAsync(long organizationId, long userId, CancellationToken ct = default)
    {
        if ((await access.GetAsync(ct)).UserId == userId) throw new AppException("Change your own two-step verification under My account.");
        await FindMemberAsync(organizationId, userId, ct);
        var held = await userRoles.Query().Where(r => r.OrganizationId == organizationId && r.UserId == userId).ToListSafeAsync(ct);
        await CheckAssignmentsAsync(organizationId, [.. held.Select(r => new AssignmentRequest(r.RoleId, r.BranchId))], ct, removing: true);
        await twoStep.ResetMemberAsync(organizationId, userId, ct);
    }

    public async Task<IReadOnlyList<PermissionDto>> ListPermissionsAsync(CancellationToken ct = default) =>
        [.. (await permissions.Query().OrderBy(p => p.PermissionCode).ToListSafeAsync(ct)).Select(p => new PermissionDto(p.PermissionCode, p.PermissionName, p.Description))];

    public async Task<IReadOnlyList<RoleDto>> ListRolesAsync(long organizationId, CancellationToken ct = default)
    {
        var all = await roles.Query().Where(r => r.OrganizationId == organizationId && r.RecordStatus != RecordStatus.Archived).ToListSafeAsync(ct);
        var result = new List<RoleDto>();
        foreach (var role in all.OrderByDescending(r => r.IsSystem).ThenBy(r => r.RoleName)) result.Add(await MapAsync(role, ct));
        return result;
    }

    public async Task<RoleDto> SaveRoleAsync(long organizationId, long? id, SaveRoleRequest request, CancellationToken ct = default)
    {
        var caller = await access.GetAsync(ct);
        var codes = (request.Permissions ?? []).Distinct().ToList();
        var known = await permissions.Query().Where(p => codes.Contains(p.PermissionCode)).ToListSafeAsync(ct);
        if (known.Count != codes.Count) throw new AppException("The list contains an unknown permission.");
        if (codes.FirstOrDefault(c => !caller.Covers(c, null)) is { } missing) throw new ForbiddenException($"You can only grant permissions you have. You don't have {missing}.");

        Role role;
        var before = new List<string>();
        if (id is { } roleId)
        {
            role = await FindRoleAsync(organizationId, roleId, ct);
            before = await RoleCodesAsync(roleId, ct);
            if (before.FirstOrDefault(c => !caller.Covers(c, null)) is { } above) throw new ForbiddenException($"This role has more access than you ({above}), so you can't change it.");
            role.Update(request.Name, request.Description);
        }
        else
        {
            role = Role.Create(organizationId, request.Name, request.Description);
            if (await roles.Query().AnySafeAsync(r => r.OrganizationId == organizationId && r.RoleCode == role.RoleCode, ct)) throw new ConflictException("A role with this name already exists.");
            await roles.AddAsync(role, ct);
        }
        await unitOfWork.SaveChangesAsync(ct);

        var wanted = known.Select(p => p.Id).ToHashSet();
        var current = await rolePermissions.Query().Where(p => p.RoleId == role.Id).ToListSafeAsync(ct);
        foreach (var old in current.Where(p => !wanted.Contains(p.PermissionId))) rolePermissions.Remove(old);
        foreach (var add in wanted.Except(current.Select(p => p.PermissionId))) await rolePermissions.AddAsync(RolePermission.Create(role.Id, add), ct);
        await audit.RecordAsync(organizationId, id is null ? "role.created" : "role.updated", "role", role.Id, id is null ? null : new { permissions = before }, new { role.RoleName, permissions = codes }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(role, ct);
    }

    public async Task ArchiveRoleAsync(long organizationId, long id, CancellationToken ct = default)
    {
        var role = await FindRoleAsync(organizationId, id, ct);
        role.EnsureEditable();
        if (await userRoles.Query().AnySafeAsync(r => r.OrganizationId == organizationId && r.RoleId == id, ct)) throw new ConflictException("Members still have this role. Give them another role first.");
        role.ChangeStatus(RecordStatus.Archived);
        await audit.RecordAsync(organizationId, "role.archived", "role", id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>Role and branch belong to this organization, and the caller holds everything the role grants, in that branch.</summary>
    private async Task CheckAssignmentsAsync(long organizationId, IReadOnlyList<AssignmentRequest> requested, CancellationToken ct, bool removing = false)
    {
        var caller = await access.GetAsync(ct);
        foreach (var item in requested)
        {
            var role = await FindRoleAsync(organizationId, item.RoleId, ct);
            if (!removing && !role.IsUsable) throw new AppException("This role is not active.");
            if (!removing && item.BranchId is { } branchId && !await branches.Query().AnySafeAsync(b => b.OrganizationId == organizationId && b.Id == branchId && b.RecordStatus == RecordStatus.Active, ct))
                throw new AppException("Choose an active branch.");
            if (role.HasEveryPermission && item.BranchId is not null) throw new AppException("Super Admin applies to the whole organization, not one branch.");
            if (caller.HasEverything) continue;
            if (role.HasEveryPermission) throw new ForbiddenException("Only a Super Admin can manage Super Admins.");
            if ((await RoleCodesAsync(role.Id, ct)).Any(c => !caller.Covers(c, item.BranchId))) throw new ForbiddenException("This role has more access than you, so you can't assign or remove it.");
        }
    }

    private async Task<OrganizationMembership> FindMemberAsync(long organizationId, long userId, CancellationToken ct) =>
        await memberships.Query().FirstOrDefaultSafeAsync(m => m.OrganizationId == organizationId && m.UserId == userId && m.MembershipStatus != MembershipStatus.Left, ct)
        ?? throw new NotFoundException("Member not found.");

    private async Task<Role> FindRoleAsync(long organizationId, long id, CancellationToken ct) =>
        await roles.Query().FirstOrDefaultSafeAsync(r => r.OrganizationId == organizationId && r.Id == id, ct) ?? throw new NotFoundException("Role not found.");

    private async Task<List<string>> RoleCodesAsync(long roleId, CancellationToken ct)
    {
        var ids = await rolePermissions.Query().Where(p => p.RoleId == roleId).Select(p => p.PermissionId).ToListSafeAsync(ct);
        return await permissions.Query().Where(p => ids.Contains(p.Id)).OrderBy(p => p.PermissionCode).Select(p => p.PermissionCode).ToListSafeAsync(ct);
    }

    private async Task<Dictionary<long, string>> RoleNamesAsync(long organizationId, CancellationToken ct) =>
        (await roles.Query().Where(r => r.OrganizationId == organizationId).ToListSafeAsync(ct)).ToDictionary(r => r.Id, r => r.RoleName);

    private async Task<Dictionary<long, string>> BranchNamesAsync(long organizationId, CancellationToken ct) =>
        (await branches.Query().Where(b => b.OrganizationId == organizationId).ToListSafeAsync(ct)).ToDictionary(b => b.Id, b => b.BranchName);

    private async Task<RoleDto> MapAsync(Role role, CancellationToken ct) => new(role.Id, role.RoleCode, role.RoleName, role.Description, role.IsSystem, role.RecordStatus,
        role.HasEveryPermission ? [.. (await ListPermissionsAsync(ct)).Select(p => p.Code)] : await RoleCodesAsync(role.Id, ct),
        await userRoles.Query().Where(r => r.RoleId == role.Id).CountSafeAsync(ct));
}
