using QrManager.Domain.Common;
using QrManager.Domain.Enums;

namespace QrManager.Domain.Entities;

public sealed class Campaign : MasterEntity, ITenantOwned, IBranchScoped
{
    private Campaign() { }

    public long OrganizationId { get; private set; }
    public long? BranchId { get; private set; }
    public string CampaignName { get; private set; } = string.Empty;
    public string? CampaignCode { get; private set; }
    public string? Description { get; private set; }
    public DateTime? StartsAt { get; private set; }
    public DateTime? EndsAt { get; private set; }

    public static Campaign Create(long organizationId) => new() { OrganizationId = Guard.Id(organizationId, "Organization") };

    public void Update(string name, string? code, string? description, long? branchId, DateTime? startsAt, DateTime? endsAt)
    {
        if (startsAt is { } start && endsAt is { } end && end <= start) throw new ArgumentException("The end date must be after the start date.");
        CampaignName = Guard.Required(name, 200, "Campaign name");
        CampaignCode = Guard.Optional(code, 80, "Campaign code")?.ToUpperInvariant();
        Description = Guard.Optional(description, 2000, "Description");
        BranchId = branchId;
        StartsAt = startsAt;
        EndsAt = endsAt;
    }
}

public sealed class CampaignQrCode : ITenantOwned
{
    private CampaignQrCode() { }

    public long OrganizationId { get; private set; }
    public long CampaignId { get; private set; }
    public long QrCodeId { get; private set; }
    public DateTime AssignedAt { get; private set; }
    public long? AssignedBy { get; private set; }

    public static CampaignQrCode Create(long organizationId, long campaignId, long qrCodeId, long? userId, DateTime utcNow) => new()
    {
        OrganizationId = organizationId, CampaignId = campaignId, QrCodeId = qrCodeId, AssignedBy = userId, AssignedAt = utcNow,
    };
}

public sealed class BulkJob : CreatedEntity, ITenantOwned, IBranchScoped
{
    private BulkJob() { }

    public long OrganizationId { get; private set; }
    public long? BranchId { get; private set; }
    public string JobName { get; private set; } = string.Empty;
    public JobStatus Status { get; private set; }
    public int TotalItems { get; private set; }
    public int ProcessedItems { get; private set; }
    public int FailedItems { get; private set; }
    public DateTime? StartedAt { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    public static BulkJob Start(long organizationId, long? branchId, string name, int totalItems, DateTime utcNow) => new()
    {
        OrganizationId = Guard.Id(organizationId, "Organization"),
        BranchId = branchId,
        JobName = Guard.Required(name, 200, "Job name"),
        Status = JobStatus.Running,
        TotalItems = totalItems,
        StartedAt = utcNow,
    };

    public void Complete(int processed, int failed, DateTime utcNow)
    {
        if (Status != JobStatus.Running) throw new InvalidOperationException("Only a running job can be completed.");
        ProcessedItems = processed;
        FailedItems = failed;
        Status = processed == failed && processed > 0 ? JobStatus.Failed : JobStatus.Completed;
        CompletedAt = utcNow;
    }
}

public sealed class BulkJobItem : Entity, ITenantOwned
{
    private BulkJobItem() { }

    public long OrganizationId { get; private set; }
    public long BulkJobId { get; private set; }
    public int RowNumber { get; private set; }
    public string InputData { get; private set; } = "{}";
    public long? GeneratedQrId { get; private set; }
    public BulkItemStatus ItemStatus { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    public static BulkJobItem Create(BulkJob job, int rowNumber, string inputJson) => new()
    {
        OrganizationId = job.OrganizationId, BulkJobId = Guard.Id(job.Id, "Bulk job"), RowNumber = rowNumber, InputData = inputJson,
    };

    public void Succeed(long qrCodeId, DateTime utcNow)
    {
        GeneratedQrId = qrCodeId;
        ItemStatus = BulkItemStatus.Success;
        ProcessedAt = utcNow;
    }

    public void Fail(string error, DateTime utcNow)
    {
        ErrorMessage = error;
        ItemStatus = BulkItemStatus.Failed;
        ProcessedAt = utcNow;
    }
}
