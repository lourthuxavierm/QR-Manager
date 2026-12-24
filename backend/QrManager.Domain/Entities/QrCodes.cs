using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

/// <summary>
/// A QR code. A static code stores its content in <see cref="EncodedPayload"/> and never changes meaning after printing.
/// A dynamic code encodes a short link; its destination is a <see cref="QrDestination"/> that can be replaced.
/// </summary>
public sealed class QrCode : AuditableEntity, ITenantOwned, IBranchScoped
{
    private QrCode() { }

    public long OrganizationId { get; private set; }
    public long? BranchId { get; private set; }
    public string QrName { get; private set; } = string.Empty;
    public string? ShortCode { get; private set; }
    /// <summary>The <see cref="CustomDomain"/> printed in a dynamic code; null is the platform's own domain. Set once, never changed.</summary>
    public long? ShortDomainId { get; private set; }
    public QrType QrType { get; private set; }
    public QrMode QrMode { get; private set; }
    public QrLifecycleStatus LifecycleStatus { get; private set; }
    /// <summary>JSON: the entered fields and, for a static code, the exact text in the symbol.</summary>
    public string? EncodedPayload { get; private set; }
    public DateTime? ArchivedAt { get; private set; }
    /// <summary>Set with the rows they describe, so a redirect knows without a query which rules to read.</summary>
    public bool HasSchedule { get; private set; }
    public bool HasPassword { get; private set; }
    public bool HasVisitorRules { get; private set; }

    public static QrCode CreateStatic(long organizationId, long? branchId, string name, QrType type, string payloadJson) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        BranchId = branchId,
        QrName = Guard.Required(name, 200, "Name"),
        QrType = type,
        QrMode = QrMode.Static,
        EncodedPayload = Guard.Required(payloadJson, 20_000, "Content"),
    };

    public static QrCode CreateDynamic(long organizationId, long? branchId, string name, QrType type, string shortCode, long? shortDomainId = null)
    {
        if (type is not (QrType.Url or QrType.Social))
            throw new ArgumentException("Only website and social link codes can be dynamic.");
        return new QrCode
        {
            OrganizationId = Guard.Id(organizationId, "Organization"),
            BranchId = branchId,
            QrName = Guard.Required(name, 200, "Name"),
            QrType = type,
            QrMode = QrMode.Dynamic,
            ShortCode = Guard.Required(shortCode, 50, "Short code"),
            ShortDomainId = shortDomainId,
        };
    }

    public void Rename(string name) => QrName = Guard.Required(name, 200, "Name");

    public void MoveToBranch(long? branchId) => BranchId = branchId;

    public void Pause()
    {
        if (QrMode != QrMode.Dynamic) throw new InvalidOperationException("Only a dynamic code can be paused: a printed static code always works.");
        if (LifecycleStatus != QrLifecycleStatus.Active) throw new InvalidOperationException("Only an active code can be paused.");
        LifecycleStatus = QrLifecycleStatus.Paused;
    }

    public void Activate()
    {
        if (LifecycleStatus == QrLifecycleStatus.Blocked) throw new InvalidOperationException("This code was blocked after a safety review. Contact support.");
        LifecycleStatus = QrLifecycleStatus.Active;
        ArchivedAt = null;
    }

    public void Archive(DateTime utcNow)
    {
        if (LifecycleStatus == QrLifecycleStatus.Blocked) throw new InvalidOperationException("A blocked code can't be archived.");
        LifecycleStatus = QrLifecycleStatus.Archived;
        ArchivedAt = utcNow;
    }

    /// <summary>Platform safety review only.</summary>
    public void Block() => LifecycleStatus = QrLifecycleStatus.Blocked;

    public void MarkRules(bool? schedule = null, bool? password = null, bool? visitorRules = null)
    {
        EnsureDestinationEditable();
        (HasSchedule, HasPassword, HasVisitorRules) = (schedule ?? HasSchedule, password ?? HasPassword, visitorRules ?? HasVisitorRules);
    }

    public void EnsureDestinationEditable()
    {
        if (QrMode != QrMode.Dynamic) throw new InvalidOperationException("A static code's content can't change after it is created.");
        if (LifecycleStatus is QrLifecycleStatus.Archived or QrLifecycleStatus.Blocked)
            throw new InvalidOperationException($"The code is {LifecycleStatus.ToString().ToLowerInvariant()}; its destination can't be changed.");
    }
}

/// <summary>One version of a dynamic code's destination. Versions are kept, never overwritten.</summary>
public sealed class QrDestination : CreatedEntity, ITenantOwned
{
    private QrDestination() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public string DestinationUrl { get; private set; } = string.Empty;
    public int VersionNumber { get; private set; }
    public bool IsCurrent { get; private set; }
    public DateTime EffectiveFrom { get; private set; }
    public DateTime? EffectiveTo { get; private set; }
    public string? ChangeReason { get; private set; }

    public static QrDestination Create(QrCode code, string url, int version, string? reason, DateTime utcNow) => new()
    {
        OrganizationId = code.OrganizationId,
        QrCodeId = Guard.Id(code.Id, "QR code"),
        DestinationUrl = Guard.Required(url, 2048, "Destination"),
        VersionNumber = version > 0 ? version : throw new ArgumentException("Version must be positive."),
        IsCurrent = true,
        EffectiveFrom = utcNow,
        ChangeReason = Guard.Optional(reason, 500, "Reason"),
    };

    public void Close(DateTime utcNow)
    {
        IsCurrent = false;
        EffectiveTo = utcNow < EffectiveFrom ? EffectiveFrom : utcNow;
    }
}

public sealed class QrDesign : AuditableEntity, ITenantOwned
{
    private QrDesign() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public string DesignName { get; private set; } = "Default";
    public string ForegroundColor { get; private set; } = "#000000";
    public string BackgroundColor { get; private set; } = "#FFFFFF";
    public string? EyeColor { get; private set; }
    public string? ModulePattern { get; private set; }
    public string? EyePattern { get; private set; }
    /// <summary>JSON: frame text, logo and margin.</summary>
    public string DesignConfig { get; private set; } = "{}";
    public bool IsCurrent { get; private set; } = true;

    public static QrDesign Create(QrCode code) => new() { OrganizationId = code.OrganizationId, QrCodeId = Guard.Id(code.Id, "QR code") };

    public void Apply(string foreground, string background, string? eye, string modulePattern, string eyePattern, string configJson)
    {
        ForegroundColor = Guard.Color(foreground, "Foreground colour");
        BackgroundColor = Guard.Color(background, "Background colour");
        EyeColor = eye is null ? null : Guard.Color(eye, "Eye colour");
        ModulePattern = modulePattern;
        EyePattern = eyePattern;
        DesignConfig = configJson;
    }
}

public sealed class QrTag : CreatedEntity, ITenantOwned
{
    private QrTag() { }

    public long OrganizationId { get; private set; }
    public string TagName { get; private set; } = string.Empty;

    public static QrTag Create(long organizationId, string name) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        TagName = Guard.Required(name, 80, "Tag"),
    };
}

public sealed class QrCodeTag : ITenantOwned
{
    private QrCodeTag() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public long TagId { get; private set; }

    public static QrCodeTag Create(long organizationId, long qrCodeId, long tagId) => new() { OrganizationId = organizationId, QrCodeId = qrCodeId, TagId = tagId };
}

/// <summary>A reusable design. Platform templates have no organization and are read-only for tenants.</summary>
public sealed class QrTemplate : MasterEntity, ITenantOptional
{
    private QrTemplate() { }

    public long? OrganizationId { get; private set; }
    public string TemplateName { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string DesignConfig { get; private set; } = "{}";

    public static QrTemplate Create(long organizationId, string name, string? description, string designJson)
    {
        var template = new QrTemplate { OrganizationId = Guard.Id(organizationId, "Organization") };
        template.Update(name, description, designJson);
        return template;
    }

    public void Update(string name, string? description, string designJson)
    {
        TemplateName = Guard.Required(name, 160, "Template name");
        Description = Guard.Optional(description, 500, "Description");
        DesignConfig = designJson;
    }
}
