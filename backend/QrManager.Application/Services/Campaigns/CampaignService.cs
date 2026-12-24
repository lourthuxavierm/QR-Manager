using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Campaigns;

public sealed record CampaignDto(long Id, string Name, string? Code, string? Description, long? BranchId, string? BranchName, DateTime? StartsAt, DateTime? EndsAt, RecordStatus Status, int QrCodeCount, long Scans);
public sealed record SaveCampaignRequest(string Name, string? Code = null, string? Description = null, long? BranchId = null, DateTime? StartsAt = null, DateTime? EndsAt = null);
public sealed record CampaignCodesRequest(List<long> QrCodeIds);

public interface ICampaignService
{
    Task<PagedResult<CampaignDto>> ListAsync(long organizationId, PagedQuery query, CancellationToken ct = default);
    Task<CampaignDto> GetAsync(long organizationId, long id, CancellationToken ct = default);
    Task<CampaignDto> SaveAsync(long organizationId, long? id, SaveCampaignRequest request, CancellationToken ct = default);
    Task<CampaignDto> ChangeStatusAsync(long organizationId, long id, RecordStatus status, CancellationToken ct = default);
    Task AddCodesAsync(long organizationId, long id, IReadOnlyList<long> qrCodeIds, CancellationToken ct = default);
    Task RemoveCodeAsync(long organizationId, long id, long qrCodeId, CancellationToken ct = default);
}

public sealed class CampaignService(IRepository<Campaign> campaigns, IRepository<CampaignQrCode> links, IRepository<QrCode> codes, IRepository<Branch> branches,
    IRepository<ScanDailyAggregate> scans, IUnitOfWork unitOfWork, IEntitlementService entitlements, IAccessService access, IAuditLogService audit,
    ICurrentUserService currentUser, TimeProvider clock) : ICampaignService
{
    public async Task<PagedResult<CampaignDto>> ListAsync(long organizationId, PagedQuery query, CancellationToken ct = default)
    {
        var filtered = campaigns.Query().Where(c => c.OrganizationId == organizationId && c.RecordStatus != RecordStatus.Archived);
        if ((await access.GetAsync(ct)).BranchLimit("campaign.view") is { } limit) filtered = filtered.Where(c => c.BranchId != null && limit.Contains(c.BranchId.Value));
        if (query.Term is { } term) filtered = filtered.Where(c => c.CampaignName.ToLower().Contains(term));
        var total = await filtered.CountSafeAsync(ct);
        var page = await filtered.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        return new PagedResult<CampaignDto>(await MapAsync(organizationId, page, ct), total, query.Page, query.Size);
    }

    public async Task<CampaignDto> GetAsync(long organizationId, long id, CancellationToken ct = default) =>
        (await MapAsync(organizationId, [await FindAsync(organizationId, id, "campaign.view", ct)], ct))[0];

    public async Task<CampaignDto> SaveAsync(long organizationId, long? id, SaveCampaignRequest request, CancellationToken ct = default)
    {
        await entitlements.RequireAsync(organizationId, Features.Campaigns, ct);
        (await access.GetAsync(ct)).Require("campaign.manage", request.BranchId);
        if (request.BranchId is { } branch && !await branches.Query().AnySafeAsync(b => b.OrganizationId == organizationId && b.Id == branch && b.RecordStatus == RecordStatus.Active, ct))
            throw new AppException("Choose an active branch.");

        var campaign = id is { } existing ? await FindAsync(organizationId, existing, "campaign.manage", ct) : Campaign.Create(organizationId);
        campaign.Update(request.Name, request.Code, request.Description, request.BranchId, request.StartsAt.AsUtc(), request.EndsAt.AsUtc());
        var own = campaign.Id;
        if (campaign.CampaignCode is { } code && await campaigns.Query().AnySafeAsync(c => c.OrganizationId == organizationId && c.CampaignCode == code && c.Id != own, ct))
            throw new ConflictException($"Campaign code {code} is already used.");
        if (id is null) await campaigns.AddAsync(campaign, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await audit.RecordAsync(organizationId, id is null ? "campaign.created" : "campaign.updated", "campaign", campaign.Id, newValues: new { campaign.CampaignName, campaign.StartsAt, campaign.EndsAt }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return (await MapAsync(organizationId, [campaign], ct))[0];
    }

    public async Task<CampaignDto> ChangeStatusAsync(long organizationId, long id, RecordStatus status, CancellationToken ct = default)
    {
        var campaign = await FindAsync(organizationId, id, "campaign.manage", ct);
        campaign.ChangeStatus(status);
        await audit.RecordAsync(organizationId, "campaign.status_changed", "campaign", id, newValues: new { status = status.ToString() }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return (await MapAsync(organizationId, [campaign], ct))[0];
    }

    public async Task AddCodesAsync(long organizationId, long id, IReadOnlyList<long> qrCodeIds, CancellationToken ct = default)
    {
        await FindAsync(organizationId, id, "campaign.manage", ct);
        var wanted = (qrCodeIds ?? []).Distinct().ToList();
        if (wanted.Count is 0 or > 500) throw new AppException("Choose between 1 and 500 QR codes.");
        // Codes of another organization or an uncovered branch are reported as missing, without saying which exist.
        var found = await codes.Query().Where(c => c.OrganizationId == organizationId && wanted.Contains(c.Id)).ToListSafeAsync(ct);
        var rights = await access.GetAsync(ct);
        if (found.Count(c => rights.Covers("qr.view", c.BranchId)) != wanted.Count) throw new NotFoundException("One or more QR codes were not found.");
        var current = await links.Query().Where(l => l.OrganizationId == organizationId && l.CampaignId == id).Select(l => l.QrCodeId).ToListSafeAsync(ct);
        foreach (var code in wanted.Except(current)) await links.AddAsync(CampaignQrCode.Create(organizationId, id, code, currentUser.UserId, clock.GetUtcNow().UtcDateTime), ct);
        await audit.RecordAsync(organizationId, "campaign.codes_added", "campaign", id, newValues: new { qrCodeIds = wanted }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemoveCodeAsync(long organizationId, long id, long qrCodeId, CancellationToken ct = default)
    {
        await FindAsync(organizationId, id, "campaign.manage", ct);
        var link = await links.Query().FirstOrDefaultSafeAsync(l => l.OrganizationId == organizationId && l.CampaignId == id && l.QrCodeId == qrCodeId, ct)
            ?? throw new NotFoundException("The QR code is not in this campaign.");
        links.Remove(link);
        await audit.RecordAsync(organizationId, "campaign.code_removed", "campaign", id, oldValues: new { qrCodeId }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<Campaign> FindAsync(long organizationId, long id, string permission, CancellationToken ct)
    {
        var campaign = await campaigns.Query().FirstOrDefaultSafeAsync(c => c.OrganizationId == organizationId && c.Id == id, ct);
        return campaign is not null && (await access.GetAsync(ct)).Covers(permission, campaign.BranchId) ? campaign : throw new NotFoundException("Campaign not found.");
    }

    private async Task<List<CampaignDto>> MapAsync(long organizationId, IReadOnlyList<Campaign> items, CancellationToken ct)
    {
        var ids = items.Select(c => c.Id).ToList();
        var members = await links.Query().Where(l => l.OrganizationId == organizationId && ids.Contains(l.CampaignId)).ToListSafeAsync(ct);
        var codeIds = members.Select(m => m.QrCodeId).Distinct().ToList();
        var totals = (await scans.Query().Where(s => s.OrganizationId == organizationId && codeIds.Contains(s.QrCodeId))
            .GroupBy(s => s.QrCodeId).Select(g => new { g.Key, Scans = g.Sum(s => s.EligibleScans) }).ToListSafeAsync(ct)).ToDictionary(s => s.Key, s => s.Scans);
        var branchNames = (await branches.Query().Where(b => b.OrganizationId == organizationId).ToListSafeAsync(ct)).ToDictionary(b => b.Id, b => b.BranchName);
        return [.. items.Select(c =>
        {
            var own = members.Where(m => m.CampaignId == c.Id).ToList();
            return new CampaignDto(c.Id, c.CampaignName, c.CampaignCode, c.Description, c.BranchId, c.BranchId is { } b ? branchNames.GetValueOrDefault(b) : null,
                c.StartsAt, c.EndsAt, c.RecordStatus, own.Count, own.Sum(m => totals.GetValueOrDefault(m.QrCodeId)));
        })];
    }
}
