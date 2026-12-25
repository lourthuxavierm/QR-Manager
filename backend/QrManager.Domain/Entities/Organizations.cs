using System.Text;
using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

/// <summary>The tenant.</summary>
public sealed class Organization : MasterEntity
{
    private Organization() { }

    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public string? LegalName { get; private set; }
    public string? TaxIdentifier { get; private set; }
    public string DefaultCurrency { get; private set; } = "INR";
    public string Timezone { get; private set; } = "Asia/Kolkata";
    /// <summary>Members without two-step verification can't use this organization's data.</summary>
    public bool RequireTwoStep { get; private set; }

    public static Organization Create(string name, string slugSuffix)
    {
        var clean = Guard.Required(name, 200, "Organization name");
        return new Organization { Name = clean, Slug = $"{Slugify(clean)}-{slugSuffix}" };
    }

    public void SetTwoStepRequirement(bool required) => RequireTwoStep = required;

    public void UpdateProfile(string name, string? legalName, string? taxIdentifier, string timezone)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out _)) throw new ArgumentException("Choose a valid time zone.");
        Name = Guard.Required(name, 200, "Organization name");
        LegalName = Guard.Optional(legalName, 250, "Legal name");
        TaxIdentifier = Guard.Optional(taxIdentifier, 40, "Tax identifier")?.ToUpperInvariant();
        Timezone = timezone;
    }

    /// <summary>The calendar day of an instant in this organization's time zone (scan reports are daily).</summary>
    public DateOnly LocalDate(DateTime utc) => LocalDate(Timezone, utc);

    public static DateOnly LocalDate(string timezone, DateTime utc) => DateOnly.FromDateTime(LocalTime(timezone, utc));

    public static DateTime LocalTime(string timezone, DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.TryFindSystemTimeZoneById(timezone, out var zone) ? zone : TimeZoneInfo.Utc);

    /// <summary>The last second of a calendar day in this organization's time zone.</summary>
    public DateTime EndOfDayUtc(DateOnly day)
    {
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(Timezone, out var found) ? found : TimeZoneInfo.Utc;
        var local = day.ToDateTime(new TimeOnly(23, 59, 59), DateTimeKind.Unspecified);
        // A few zones move the clock at the end of the day, which skips this time.
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(-30);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static string Slugify(string name)
    {
        var builder = new StringBuilder();
        foreach (var c in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c)) builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }
        var slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "org" : slug[..Math.Min(slug.Length, 80)].Trim('-');
    }
}

public sealed class OrganizationMembership : AuditableEntity, ITenantOwned
{
    private OrganizationMembership() { }

    public long OrganizationId { get; private set; }
    public long UserId { get; private set; }
    public bool IsOwner { get; private set; }
    public MembershipStatus MembershipStatus { get; private set; }
    public DateTime? JoinedAt { get; private set; }

    public static OrganizationMembership Join(long organizationId, long userId, bool isOwner, DateTime utcNow) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        UserId = Guard.Id(userId, "User"),
        IsOwner = isOwner,
        MembershipStatus = MembershipStatus.Active,
        JoinedAt = utcNow,
    };

    public void Suspend()
    {
        EnsureNotOwner();
        MembershipStatus = MembershipStatus.Suspended;
    }

    public void Reactivate() => MembershipStatus = MembershipStatus.Active;

    public void Leave()
    {
        EnsureNotOwner();
        MembershipStatus = MembershipStatus.Left;
    }

    /// <summary>First half of an ownership transfer; save it before <see cref="ReceiveOwnership"/> (one owner per organization).</summary>
    public void GiveUpOwnership() => IsOwner = false;

    public void ReceiveOwnership()
    {
        if (MembershipStatus != MembershipStatus.Active) throw new InvalidOperationException("Only an active member can become the owner.");
        IsOwner = true;
    }

    private void EnsureNotOwner()
    {
        if (IsOwner) throw new InvalidOperationException("The owner can't be suspended or removed. Transfer ownership first.");
    }
}

public sealed class OrganizationInvitation : CreatedEntity, ITenantOwned
{
    private OrganizationInvitation() { }

    public long OrganizationId { get; private set; }
    public string NormalizedEmail { get; private set; } = string.Empty;
    public long RoleId { get; private set; }
    public long? BranchId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime ExpiresAt { get; private set; }
    public DateTime? AcceptedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    public static OrganizationInvitation Create(long organizationId, string email, long roleId, long? branchId, string tokenHash, DateTime utcNow) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        NormalizedEmail = Guard.NormalizeEmail(email),
        RoleId = Guard.Id(roleId, "Role"),
        BranchId = branchId,
        TokenHash = tokenHash,
        ExpiresAt = utcNow.AddDays(7),
    };

    public bool IsOpen(DateTime utcNow) => AcceptedAt is null && RevokedAt is null && ExpiresAt > utcNow;

    public void Accept(DateTime utcNow)
    {
        if (!IsOpen(utcNow)) throw new InvalidOperationException("This invitation has expired or was already used.");
        AcceptedAt = utcNow;
    }

    public void Revoke(DateTime utcNow) => RevokedAt ??= utcNow;
}

public sealed class Branch : MasterEntity, ITenantOwned
{
    private Branch() { }

    public long OrganizationId { get; private set; }
    public string BranchCode { get; private set; } = string.Empty;
    public string BranchName { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? AddressLine1 { get; private set; }
    public string? City { get; private set; }
    public string? State { get; private set; }
    public string? PostalCode { get; private set; }

    public static Branch Create(long organizationId, string code) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        BranchCode = Guard.Required(code, 50, "Branch code").ToUpperInvariant(),
    };

    public void Update(string name, string? email, string? phone, string? addressLine1, string? city, string? state, string? postalCode)
    {
        BranchName = Guard.Required(name, 200, "Branch name");
        Email = string.IsNullOrWhiteSpace(email) ? null : Guard.Email(email);
        Phone = Guard.Optional(phone, 30, "Phone");
        AddressLine1 = Guard.Optional(addressLine1, 250, "Address");
        City = Guard.Optional(city, 100, "City");
        State = Guard.Optional(state, 100, "State");
        PostalCode = Guard.Optional(postalCode, 20, "Postal code");
    }
}

public sealed class Permission : Entity
{
    private Permission() { }

    public string PermissionCode { get; private set; } = string.Empty;
    public string PermissionName { get; private set; } = string.Empty;
    public string? Description { get; private set; }

    public static Permission Create(string code, string name) => new() { PermissionCode = code, PermissionName = name };
}

/// <summary>
/// An organization's role. Sign-up creates one system role, <see cref="SuperAdminCode"/>, which holds every permission;
/// every other role is created by the organization itself.
/// </summary>
public sealed class Role : MasterEntity, ITenantOptional
{
    public const string SuperAdminCode = "super_admin";

    private Role() { }

    public long? OrganizationId { get; private set; }
    public string RoleCode { get; private set; } = string.Empty;
    public string RoleName { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public bool IsSystem { get; private set; }

    public bool HasEveryPermission => IsSystem && RoleCode == SuperAdminCode;

    public static Role CreateSuperAdmin(long organizationId) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        RoleCode = SuperAdminCode,
        RoleName = "Super Admin",
        Description = "Every permission in the organization",
        IsSystem = true,
    };

    public static Role Create(long organizationId, string name, string? description)
    {
        var role = new Role { OrganizationId = Guard.Id(organizationId, "Organization") };
        role.Update(name, description);
        role.RoleCode = Code(role.RoleName);
        if (role.RoleCode is SuperAdminCode or "platform_admin" or "")
            throw new ArgumentException("Choose a different role name.");
        return role;
    }

    public void Update(string name, string? description)
    {
        EnsureEditable();
        RoleName = Guard.Required(name, 120, "Role name");
        Description = Guard.Optional(description, 500, "Description");
    }

    public void EnsureEditable()
    {
        if (IsSystem) throw new InvalidOperationException("System roles can't be changed.");
    }

    private static string Code(string name)
    {
        var code = new string(name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
        return code[..Math.Min(code.Length, 80)];
    }
}

public sealed class RolePermission
{
    private RolePermission() { }

    public long RoleId { get; private set; }
    public long PermissionId { get; private set; }

    public static RolePermission Create(long roleId, long permissionId) => new() { RoleId = roleId, PermissionId = permissionId };
}

/// <summary>A role held by a member, for the whole organization or for one branch.</summary>
public sealed class UserRole : CreatedEntity, ITenantOwned
{
    private UserRole() { }

    public long OrganizationId { get; private set; }
    public long UserId { get; private set; }
    public long RoleId { get; private set; }
    public long? BranchId { get; private set; }

    public static UserRole Assign(long organizationId, long userId, long roleId, long? branchId) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        UserId = Guard.Id(userId, "User"),
        RoleId = Guard.Id(roleId, "Role"),
        BranchId = branchId,
    };
}
