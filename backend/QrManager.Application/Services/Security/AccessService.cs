using Microsoft.Extensions.Options;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Security;

/// <summary>What the caller may do now, read from the database rather than from the access token.</summary>
public sealed class AccessContext
{
    public static readonly AccessContext None = new();

    public long OrganizationId { get; init; }
    public long? UserId { get; init; }
    public bool IsActive { get; init; }
    /// <summary>The organization requires two-step verification and this person has not turned it on: no access until they do.</summary>
    public bool NeedsTwoStep { get; init; }
    public bool IsOwner { get; init; }
    public bool HasEverything { get; init; }
    public IReadOnlySet<string> OrganizationWide { get; init; } = new HashSet<string>();
    /// <summary>Permission code to the branches it is limited to.</summary>
    public IReadOnlyDictionary<string, HashSet<long>> ByBranch { get; init; } = new Dictionary<string, HashSet<long>>();

    public bool Has(string code) => IsActive && (HasEverything || OrganizationWide.Contains(code) || ByBranch.ContainsKey(code));

    /// <summary>Null: every branch and organization-level records. Otherwise only records of these branches.</summary>
    public IReadOnlyList<long>? BranchLimit(string code) =>
        !Has(code) ? [] : HasEverything || OrganizationWide.Contains(code) ? null : [.. ByBranch[code]];

    public bool Covers(string code, long? branchId) =>
        BranchLimit(code) is not { } branches || (branchId is { } id && branches.Contains(id));

    public void Require(string code, long? branchId)
    {
        if (!Covers(code, branchId)) throw new ForbiddenException("Your role doesn't cover this branch. Choose one of your branches.");
    }
}

public interface IAccessService
{
    /// <summary>The caller's access in their current organization, read once per request.</summary>
    Task<AccessContext> GetAsync(CancellationToken ct = default);

    /// <summary>A user's access in an organization, e.g. to build the sign-in response.</summary>
    Task<AccessContext> LoadUserAsync(long userId, long organizationId, CancellationToken ct = default);
}

public sealed class AccessService(
    ICurrentUserService currentUser, IRepository<User> users, IRepository<Organization> organizations, IRepository<OrganizationMembership> memberships,
    IRepository<UserRole> userRoles, IRepository<Role> roles, IRepository<RolePermission> rolePermissions,
    IRepository<Permission> permissions, IRepository<ApiKey> apiKeys, IRepository<ApiKeyScope> scopes, IOptions<AppOptions> options, TimeProvider clock) : IAccessService
{
    private AccessContext? _current;

    public async Task<AccessContext> GetAsync(CancellationToken ct = default) => _current ??= currentUser switch
    {
        { OrganizationId: { } org, ApiKeyId: { } key } => await LoadApiKeyAsync(key, org, ct),
        { OrganizationId: { } org, UserId: { } user } => await LoadUserAsync(user, org, ct),
        _ => AccessContext.None,
    };

    public async Task<AccessContext> LoadUserAsync(long userId, long organizationId, CancellationToken ct = default)
    {
        var membership = await memberships.Query().FirstOrDefaultSafeAsync(
            m => m.UserId == userId && m.OrganizationId == organizationId && m.MembershipStatus == MembershipStatus.Active, ct);
        if (membership is null) return AccessContext.None;
        // Single values, not entities: services that lock a person's row must load it after they hold the lock.
        var requiresTwoStep = await organizations.Query().Where(o => o.Id == organizationId && o.RecordStatus == RecordStatus.Active).Select(o => (bool?)o.RequireTwoStep).FirstOrDefaultSafeAsync(ct);
        var person = await users.Query().Where(u => u.Id == userId && u.RecordStatus == RecordStatus.Active).Select(u => new { u.MfaEnabled, u.IsPlatformAdmin }).FirstOrDefaultSafeAsync(ct);
        if (requiresTwoStep is null || person is null) return AccessContext.None;
        if (!person.MfaEnabled && (requiresTwoStep.Value || (person.IsPlatformAdmin && options.Value.RequireAdminTwoStep))) return new AccessContext { OrganizationId = organizationId, UserId = userId, NeedsTwoStep = true };

        var assignments = await userRoles.Query().Where(r => r.UserId == userId && r.OrganizationId == organizationId).ToListSafeAsync(ct);
        var roleIds = assignments.Select(a => a.RoleId).Distinct().ToList();
        var active = await roles.Query()
            .Where(r => roleIds.Contains(r.Id) && r.OrganizationId == organizationId && r.RecordStatus == RecordStatus.Active).ToListSafeAsync(ct);
        var superAdmin = active.Where(r => r.HasEveryPermission).Select(r => r.Id).ToHashSet();
        var activeIds = active.Select(r => r.Id).ToList();
        var granted = await rolePermissions.Query().Where(p => activeIds.Contains(p.RoleId)).ToListSafeAsync(ct);
        var permissionIds = granted.Select(g => g.PermissionId).Distinct().ToList();
        var codes = (await permissions.Query().Where(p => permissionIds.Contains(p.Id)).ToListSafeAsync(ct)).ToDictionary(p => p.Id, p => p.PermissionCode);

        var wide = new HashSet<string>();
        var byBranch = new Dictionary<string, HashSet<long>>();
        foreach (var assignment in assignments)
        {
            foreach (var code in granted.Where(g => g.RoleId == assignment.RoleId).Select(g => codes[g.PermissionId]))
            {
                if (assignment.BranchId is not { } branch) wide.Add(code);
                else if (byBranch.TryGetValue(code, out var set)) set.Add(branch);
                else byBranch[code] = [branch];
            }
        }

        return new AccessContext
        {
            OrganizationId = organizationId, UserId = userId, IsActive = true, IsOwner = membership.IsOwner,
            HasEverything = membership.IsOwner || assignments.Any(a => a.BranchId is null && superAdmin.Contains(a.RoleId)),
            OrganizationWide = wide, ByBranch = byBranch,
        };
    }

    private async Task<AccessContext> LoadApiKeyAsync(long keyId, long organizationId, CancellationToken ct)
    {
        var key = await apiKeys.Query().FirstOrDefaultSafeAsync(k => k.Id == keyId && k.OrganizationId == organizationId, ct);
        if (key is null || !key.IsActive(clock.GetUtcNow().UtcDateTime) || !await IsUsableAsync(organizationId, ct)) return AccessContext.None;
        var codes = await scopes.Query().Where(s => s.ApiKeyId == keyId).Select(s => s.ScopeCode).ToListSafeAsync(ct);
        return new AccessContext { OrganizationId = organizationId, IsActive = true, OrganizationWide = codes.ToHashSet() };
    }

    private Task<bool> IsUsableAsync(long organizationId, CancellationToken ct) =>
        organizations.Query().AnySafeAsync(o => o.Id == organizationId && o.RecordStatus == RecordStatus.Active, ct);
}
