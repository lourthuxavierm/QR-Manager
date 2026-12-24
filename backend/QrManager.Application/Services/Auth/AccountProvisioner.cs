using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Auth;

/// <summary>What every kind of sign-up shares. Call inside a transaction and the platform scope.</summary>
public interface IAccountProvisioner
{
    /// <summary>A new organization with this person as its owner and the one system role.</summary>
    Task<Organization> CreateOrganizationAsync(User owner, string name, CancellationToken ct = default);

    /// <summary>Uses the invitation: membership and the role it grants.</summary>
    Task JoinAsync(User user, OrganizationInvitation invitation, CancellationToken ct = default);
}

public sealed class AccountProvisioner(
    IRepository<Organization> organizations, IRepository<OrganizationMembership> memberships, IRepository<Role> roles, IRepository<UserRole> userRoles,
    IUnitOfWork unitOfWork, IAuditLogService audit, TimeProvider clock) : IAccountProvisioner
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<Organization> CreateOrganizationAsync(User owner, string name, CancellationToken ct = default)
    {
        var organization = Organization.Create(name, SecureTokens.NewShortCode().ToLowerInvariant());
        await organizations.AddAsync(organization, ct);
        await unitOfWork.SaveChangesAsync(ct);
        var role = Role.CreateSuperAdmin(organization.Id);
        await roles.AddAsync(role, ct);
        await memberships.AddAsync(OrganizationMembership.Join(organization.Id, owner.Id, isOwner: true, Now), ct);
        await unitOfWork.SaveChangesAsync(ct);
        await userRoles.AddAsync(UserRole.Assign(organization.Id, owner.Id, role.Id, null), ct);
        await audit.RecordAsync(organization.Id, "organization.created", "organization", organization.Id, newValues: new { organization.Name }, actorUserId: owner.Id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return organization;
    }

    public async Task JoinAsync(User user, OrganizationInvitation invitation, CancellationToken ct = default)
    {
        var membership = await memberships.Query().FirstOrDefaultSafeAsync(m => m.OrganizationId == invitation.OrganizationId && m.UserId == user.Id, ct);
        if (membership is null) await memberships.AddAsync(OrganizationMembership.Join(invitation.OrganizationId, user.Id, isOwner: false, Now), ct);
        else membership.Reactivate();
        invitation.Accept(Now);
        await unitOfWork.SaveChangesAsync(ct);
        await userRoles.AddAsync(UserRole.Assign(invitation.OrganizationId, user.Id, invitation.RoleId, invitation.BranchId), ct);
        await audit.RecordAsync(invitation.OrganizationId, "member.joined", "user", user.Id, newValues: new { user.Email }, actorUserId: user.Id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
