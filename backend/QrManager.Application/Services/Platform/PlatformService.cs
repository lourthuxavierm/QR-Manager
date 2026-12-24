using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.CodeRules;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Platform;

public sealed record ReportAbuseRequest(string ShortCode, string Reason, string? Details = null, string? Email = null);
/// <param name="OtherUrls">Links of the code's rules now. A harmful link can hide behind a rule or a password.</param>
public sealed record AbuseReportDto(long Id, long? QrCodeId, string? QrName, string? OrganizationName, string? Url, string Reason, string? Details, string? ReporterEmail, AbuseReviewStatus Status, DateTime CreatedAt, bool HasPassword, IReadOnlyList<string> OtherUrls);
public sealed record BlockedDomainDto(long Id, string Domain, string? Reason, bool IsActive, DateTime CreatedAt);

public interface IPlatformService
{
    Task ReportAbuseAsync(ReportAbuseRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<AbuseReportDto>> ListReportsAsync(bool openOnly, CancellationToken ct = default);
    /// <summary>Closes a report. <paramref name="block"/> also stops the code's redirect at once.</summary>
    Task ReviewReportAsync(long id, bool block, CancellationToken ct = default);
    Task<IReadOnlyList<BlockedDomainDto>> ListBlockedDomainsAsync(CancellationToken ct = default);
    Task<BlockedDomainDto> BlockDomainAsync(string domain, string? reason, CancellationToken ct = default);
    Task SetDomainActiveAsync(long id, bool active, CancellationToken ct = default);
}

/// <summary>Safety work of the platform team, across organizations. Every action is written to the affected organization's audit log.</summary>
public sealed class PlatformService(IRepository<AbuseReport> reports, IRepository<QrCode> codes, IRepository<QrDestination> destinations, IRepository<Organization> organizations,
    IRepository<BlockedDomain> domains, ICodeRuleResolver rules, IUnitOfWork unitOfWork, ITenantScope tenantScope, ICurrentUserService currentUser, IAuditLogService audit, TimeProvider clock) : IPlatformService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task ReportAbuseAsync(ReportAbuseRequest request, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        // People paste the whole short link; the code is its last part.
        var shortCode = (request.ShortCode ?? "").Trim().TrimEnd('/').Split('/')[^1];
        var code = await codes.Query().FirstOrDefaultSafeAsync(c => c.ShortCode == shortCode, ct) ?? throw new NotFoundException("We don't know this short link. Check it and try again.");
        var destination = await destinations.Query().FirstOrDefaultSafeAsync(d => d.QrCodeId == code.Id && d.IsCurrent, ct);
        await reports.AddAsync(AbuseReport.Create(code.Id, destination?.DestinationUrl, request.Email, request.Reason, request.Details, Now), ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AbuseReportDto>> ListReportsAsync(bool openOnly, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var query = reports.Query();
        if (openOnly) query = query.Where(r => r.ReviewStatus == AbuseReviewStatus.Open || r.ReviewStatus == AbuseReviewStatus.UnderReview);
        var page = await query.OrderByDescending(r => r.Id).Take(500).ToListSafeAsync(ct);
        var ids = page.Where(r => r.QrCodeId != null).Select(r => r.QrCodeId!.Value).Distinct().ToList();
        var byId = (await codes.Query().Where(c => ids.Contains(c.Id)).ToListSafeAsync(ct)).ToDictionary(c => c.Id);
        var orgIds = byId.Values.Select(c => c.OrganizationId).Distinct().ToList();
        var names = (await organizations.Query().Where(o => orgIds.Contains(o.Id)).ToListSafeAsync(ct)).ToDictionary(o => o.Id, o => o.Name);
        var otherLinks = await rules.OtherLinksAsync(ids, ct);
        return [.. page.Select(r =>
        {
            var code = r.QrCodeId is { } id ? byId.GetValueOrDefault(id) : null;
            return new AbuseReportDto(r.Id, r.QrCodeId, code?.QrName, code is null ? null : names.GetValueOrDefault(code.OrganizationId), r.ReportedUrl, r.ReportReason, r.ReportDetails, r.ReporterEmail, r.ReviewStatus, r.CreatedAt,
                code?.HasPassword == true, r.QrCodeId is { } key ? [.. otherLinks[key]] : []);
        })];
    }

    public async Task ReviewReportAsync(long id, bool block, CancellationToken ct = default)
    {
        using var _ = tenantScope.EnterPlatform();
        var report = await reports.Query().FirstOrDefaultSafeAsync(r => r.Id == id, ct) ?? throw new NotFoundException("Report not found.");
        report.Close(block, currentUser.UserId ?? throw new ForbiddenException("Sign in as a platform administrator."), Now);
        if (block && await codes.Query().FirstOrDefaultSafeAsync(c => c.Id == report.QrCodeId, ct) is { } code)
        {
            code.Block();
            await audit.RecordAsync(code.OrganizationId, "qr.blocked_by_platform", "qr_code", code.Id, newValues: new { report.ReportReason }, ct: ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<BlockedDomainDto>> ListBlockedDomainsAsync(CancellationToken ct = default) =>
        [.. (await domains.Query().OrderBy(d => d.DomainName).ToListSafeAsync(ct)).Select(Map)];

    public async Task<BlockedDomainDto> BlockDomainAsync(string domain, string? reason, CancellationToken ct = default)
    {
        var entry = BlockedDomain.Create(domain, reason);
        if (await domains.Query().AnySafeAsync(d => d.DomainName == entry.DomainName, ct)) throw new ConflictException("This domain is already listed.");
        await domains.AddAsync(entry, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(entry);
    }

    public async Task SetDomainActiveAsync(long id, bool active, CancellationToken ct = default)
    {
        (await domains.Query().FirstOrDefaultSafeAsync(d => d.Id == id, ct) ?? throw new NotFoundException("Domain not found.")).SetActive(active);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private static BlockedDomainDto Map(BlockedDomain d) => new(d.Id, d.DomainName, d.Reason, d.IsActive, d.CreatedAt);
}
