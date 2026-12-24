using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

/// <summary>
/// An organization's claim on a short-link domain (table <c>domain_verifications</c>). Several organizations may claim one name;
/// the one that proves it controls the DNS is the owner. A failed check only flags the domain: codes printed with it keep resolving.
/// </summary>
public sealed class CustomDomain : AuditableEntity, ITenantOwned
{
    /// <summary>How long an owner's record must be missing before another organization that proves control may take the domain.</summary>
    public static readonly TimeSpan ReleaseAfter = TimeSpan.FromDays(7);
    private static readonly TimeSpan WarnEvery = TimeSpan.FromDays(7);

    private CustomDomain() { }

    public long OrganizationId { get; private set; }
    public string DomainName { get; private set; } = string.Empty;
    /// <summary>Published in DNS by the customer, so not a secret.</summary>
    public string VerificationToken { get; private set; } = string.Empty;
    public DomainStatus VerificationStatus { get; private set; }
    public DateTime? VerifiedAt { get; private set; }
    /// <summary>New dynamic codes are printed with this domain.</summary>
    public bool IsDefault { get; private set; }
    /// <summary>No new codes; existing ones keep working.</summary>
    public DateTime? RetiredAt { get; private set; }
    public DateTime? LastCheckedAt { get; private set; }
    public bool? TxtFound { get; private set; }
    public bool? CnameFound { get; private set; }
    public DateTime? FailingSince { get; private set; }
    public DateTime? WarnedAt { get; private set; }

    public bool IsVerified => VerificationStatus == DomainStatus.Verified;
    public bool TakesNewCodes => IsVerified && IsDefault && RetiredAt is null && FailingSince is null;

    public static CustomDomain Claim(long organizationId, string normalizedName, string token) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        DomainName = Guard.Required(normalizedName, 253, "Domain"),
        VerificationToken = Guard.Required(token, 100, "Token"),
    };

    /// <summary>Null means DNS gave no answer: nothing is concluded from that.</summary>
    public void RecordCheck(bool? txtFound, bool? cnameFound, DateTime utcNow)
    {
        LastCheckedAt = utcNow;
        TxtFound = txtFound ?? TxtFound;
        CnameFound = cnameFound ?? CnameFound;
        if (!IsVerified) return;
        if (txtFound == false || cnameFound == false) FailingSince ??= utcNow;
        else if (txtFound == true && cnameFound == true) (FailingSince, WarnedAt) = (null, null);
    }

    public void Verify(DateTime utcNow)
    {
        if (TxtFound != true || CnameFound != true) throw new InvalidOperationException("Both DNS records must be found first.");
        VerificationStatus = DomainStatus.Verified;
        VerifiedAt = utcNow;
        FailingSince = null;
    }

    /// <summary>Another organization proved that it controls the domain now.</summary>
    public void Revoke()
    {
        VerificationStatus = DomainStatus.Revoked;
        IsDefault = false;
        (FailingSince, WarnedAt) = (null, null);
    }

    public bool CanBeReleased(DateTime utcNow) => FailingSince is { } since && utcNow - since >= ReleaseAfter;

    public void SetDefault(bool isDefault)
    {
        if (isDefault && !IsVerified) throw new InvalidOperationException("Verify the domain before you use it for new codes.");
        if (isDefault && RetiredAt is not null) throw new InvalidOperationException("This domain is retired. Bring it back first.");
        if (isDefault && FailingSince is not null) throw new InvalidOperationException("The last DNS check of this domain failed. Fix its records and check again first.");
        IsDefault = isDefault;
    }

    public void Retire(DateTime utcNow)
    {
        IsDefault = false;
        RetiredAt ??= utcNow;
    }

    public void BringBack() => RetiredAt = null;

    /// <summary>True when the owner should hear about a failing domain now: at once, then weekly.</summary>
    public bool TakeWarning(DateTime utcNow)
    {
        if (FailingSince is null || (WarnedAt is { } last && utcNow - last < WarnEvery)) return false;
        WarnedAt = utcNow;
        return true;
    }
}

/// <summary>White-label look of an organization's public pages and sidebar. Kept when the plan lapses, but not shown.</summary>
public sealed class OrganizationBranding : AuditableEntity, ITenantOwned
{
    private OrganizationBranding() { }

    public long OrganizationId { get; private set; }
    public string BrandName { get; private set; } = string.Empty;
    /// <summary>PNG, JPEG or WebP data URI.</summary>
    public string? Logo { get; private set; }
    public string AccentColor { get; private set; } = "#1F5FD0";
    public string? SupportUrl { get; private set; }

    public static OrganizationBranding Create(long organizationId) => new() { OrganizationId = Guard.Id(organizationId, "Organization") };

    public void Update(string brandName, string? logo, string accentColor, string? supportUrl)
    {
        BrandName = Guard.Required(brandName, 80, "Brand name");
        Logo = logo;
        AccentColor = Guard.Color(accentColor, "Accent colour");
        SupportUrl = Guard.Optional(supportUrl, 2048, "Support link");
    }
}
