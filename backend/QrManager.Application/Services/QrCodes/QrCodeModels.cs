using QrManager.Application.Common.Models;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.QrCodes;

public sealed record CreateQrCodeRequest(string Name, QrType Type, QrMode Mode, Dictionary<string, string?> Fields,
    long? BranchId = null, List<string>? Tags = null, QrDesignSpec? Design = null, long? CampaignId = null);

/// <summary>Name, branch and tags. Content of a static code never changes; a dynamic destination has its own endpoint.</summary>
public sealed record UpdateQrCodeRequest(string Name, long? BranchId = null, List<string>? Tags = null);
public sealed record ChangeDestinationRequest(string Url, string? Reason = null);
public sealed record ChangeLifecycleRequest(QrLifecycleStatus Status);

public sealed record QrCodeListQuery(int PageNumber = 1, int PageSize = 25, string? Search = null, QrMode? Mode = null, QrType? Type = null,
    QrLifecycleStatus? Status = null, long? BranchId = null, long? CampaignId = null, string? Tag = null) : PagedQuery(PageNumber, PageSize, Search);

public sealed record QrCodeListItem(long Id, string Name, QrType Type, QrMode Mode, QrLifecycleStatus Status, long? BranchId, string? BranchName,
    string? ShortUrl, string? DestinationUrl, IReadOnlyList<string> Tags, long Scans, DateTime CreatedAt, DateTime UpdatedAt);

/// <param name="StandardUrl">For a code printed with a custom domain: the same code on our own domain, which always works too.</param>
public sealed record QrCodeDetail(long Id, string Name, QrType Type, QrMode Mode, QrLifecycleStatus Status, long? BranchId, string? BranchName,
    string? ShortUrl, string? DestinationUrl, string Content, IReadOnlyDictionary<string, string?> Fields, QrDesignSpec Design,
    IReadOnlyList<string> Tags, IReadOnlyList<NamedId> Campaigns, string? CreatedByName, DateTime CreatedAt, DateTime UpdatedAt, string? StandardUrl = null);

public sealed record NamedId(long Id, string Name);
public sealed record DestinationDto(int Version, string Url, bool IsCurrent, DateTime EffectiveFrom, DateTime? EffectiveTo, string? Reason, string? ChangedBy);
