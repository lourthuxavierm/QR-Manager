using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

public sealed class AuditLog : Entity, ITenantOwned
{
    private AuditLog() { }

    public long OrganizationId { get; private set; }
    public long? ActorUserId { get; private set; }
    public string ActionCode { get; private set; } = string.Empty;
    public string EntityType { get; private set; } = string.Empty;
    public long? EntityRecordId { get; private set; }
    public string? OldValues { get; private set; }
    public string? NewValues { get; private set; }
    public DateTime OccurredAt { get; private set; }

    public static AuditLog Create(long organizationId, long? actorUserId, string action, string entityType, long? entityId, string? oldJson, string? newJson, DateTime utcNow) => new()
    {
        OrganizationId = organizationId, ActorUserId = actorUserId, ActionCode = action, EntityType = entityType,
        EntityRecordId = entityId, OldValues = oldJson, NewValues = newJson, OccurredAt = utcNow,
    };
}

public sealed class AbuseReport : Entity
{
    private AbuseReport() { }

    public long? QrCodeId { get; private set; }
    public string? ReportedUrl { get; private set; }
    public string? ReporterEmail { get; private set; }
    public string ReportReason { get; private set; } = string.Empty;
    public string? ReportDetails { get; private set; }
    public AbuseReviewStatus ReviewStatus { get; private set; }
    public long? ReviewedBy { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public static AbuseReport Create(long qrCodeId, string? url, string? reporterEmail, string reason, string? details, DateTime utcNow) => new()
    {
        QrCodeId = qrCodeId, ReportedUrl = url, ReporterEmail = string.IsNullOrWhiteSpace(reporterEmail) ? null : Guard.Email(reporterEmail),
        ReportReason = Guard.Required(reason, 100, "Reason"), ReportDetails = Guard.Optional(details, 2000, "Details"), CreatedAt = utcNow,
    };

    public void Close(bool actioned, long reviewerId, DateTime utcNow)
    {
        if (ReviewStatus is not (AbuseReviewStatus.Open or AbuseReviewStatus.UnderReview)) throw new InvalidOperationException("This report was already reviewed.");
        ReviewStatus = actioned ? AbuseReviewStatus.Actioned : AbuseReviewStatus.Rejected;
        ReviewedBy = reviewerId;
        ReviewedAt = utcNow;
    }
}

public sealed class BlockedDomain : CreatedEntity
{
    private BlockedDomain() { }

    public string DomainName { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public bool IsActive { get; private set; } = true;

    public static BlockedDomain Create(string domain, string? reason)
    {
        var name = Guard.Required(domain, 253, "Domain").ToLowerInvariant().TrimEnd('.');
        if (Uri.CheckHostName(name) != UriHostNameType.Dns || !name.Contains('.')) throw new ArgumentException("Enter a domain name such as example.com.");
        return new BlockedDomain { DomainName = name, Reason = Guard.Optional(reason, 500, "Reason") };
    }

    public void SetActive(bool active) => IsActive = active;
}
