using System.Text;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.QrCodes;

public interface IQrCodeService
{
    Task<PagedResult<QrCodeListItem>> ListAsync(long organizationId, QrCodeListQuery query, CancellationToken ct = default);
    Task<QrCodeDetail> GetAsync(long organizationId, long id, CancellationToken ct = default);
    Task<QrCodeDetail> CreateAsync(long organizationId, CreateQrCodeRequest request, CancellationToken ct = default);
    Task<QrCodeDetail> UpdateAsync(long organizationId, long id, UpdateQrCodeRequest request, CancellationToken ct = default);
    Task<QrCodeDetail> UpdateDesignAsync(long organizationId, long id, QrDesignSpec design, CancellationToken ct = default);
    Task<QrCodeDetail> ChangeDestinationAsync(long organizationId, long id, ChangeDestinationRequest request, CancellationToken ct = default);
    Task<QrCodeDetail> ChangeStatusAsync(long organizationId, long id, QrLifecycleStatus status, CancellationToken ct = default);
    Task<IReadOnlyList<DestinationDto>> ListDestinationsAsync(long organizationId, long id, CancellationToken ct = default);
    Task<FileResult> ExportAsync(long organizationId, long id, string format, int size, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListTagsAsync(long organizationId, CancellationToken ct = default);
    /// <summary>Finds a code the caller may use with <paramref name="permission"/>, or 404.</summary>
    Task<QrCode> FindAsync(long organizationId, long id, string permission, CancellationToken ct = default);
}

public sealed class QrCodeService(
    IRepository<QrCode> codes, IRepository<QrDestination> destinations, IRepository<QrDesign> designs, IRepository<QrTag> tags, IRepository<QrCodeTag> codeTags,
    IRepository<Branch> branches, IRepository<Campaign> campaigns, IRepository<CampaignQrCode> campaignCodes, IRepository<User> users,
    IRepository<ScanDailyAggregate> scans, IQrCodeWriter writer, IDestinationPolicy policy, IQrMatrixEncoder encoder, IEntitlementService entitlements,
    IAccessService access, IAuditLogService audit, IUnitOfWork unitOfWork, ICurrentUserService currentUser, IShortLinks shortLinks, TimeProvider clock) : IQrCodeService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<QrCodeListItem>> ListAsync(long organizationId, QrCodeListQuery query, CancellationToken ct = default)
    {
        var filtered = codes.Query().Where(c => c.OrganizationId == organizationId);
        if ((await access.GetAsync(ct)).BranchLimit("qr.view") is { } limit) filtered = filtered.Where(c => c.BranchId != null && limit.Contains(c.BranchId.Value));
        if (query.Mode is { } mode) filtered = filtered.Where(c => c.QrMode == mode);
        if (query.Type is { } type) filtered = filtered.Where(c => c.QrType == type);
        filtered = query.Status is { } status ? filtered.Where(c => c.LifecycleStatus == status) : filtered.Where(c => c.LifecycleStatus != QrLifecycleStatus.Archived);
        if (query.BranchId is { } branch) filtered = filtered.Where(c => c.BranchId == branch);
        if (query.Term is { } term) filtered = filtered.Where(c => c.QrName.ToLower().Contains(term) || (c.ShortCode != null && c.ShortCode.ToLower().Contains(term)));
        if (query.CampaignId is { } campaign)
        {
            var members = campaignCodes.Query().Where(m => m.OrganizationId == organizationId && m.CampaignId == campaign).Select(m => m.QrCodeId);
            filtered = filtered.Where(c => members.Contains(c.Id));
        }
        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var name = query.Tag.Trim().ToLowerInvariant();
            var tagIds = tags.Query().Where(t => t.OrganizationId == organizationId && t.TagName == name).Select(t => t.Id);
            var tagged = codeTags.Query().Where(t => t.OrganizationId == organizationId && tagIds.Contains(t.TagId)).Select(t => t.QrCodeId);
            filtered = filtered.Where(c => tagged.Contains(c.Id));
        }

        var total = await filtered.CountSafeAsync(ct);
        var page = await filtered.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id).Skip((query.Page - 1) * query.Size).Take(query.Size).ToListSafeAsync(ct);
        var ids = page.Select(c => c.Id).ToList();
        var current = (await destinations.Query().Where(d => d.OrganizationId == organizationId && d.IsCurrent && ids.Contains(d.QrCodeId)).ToListSafeAsync(ct)).ToDictionary(d => d.QrCodeId, d => d.DestinationUrl);
        var totals = (await scans.Query().Where(s => s.OrganizationId == organizationId && ids.Contains(s.QrCodeId))
            .GroupBy(s => s.QrCodeId).Select(g => new { g.Key, Scans = g.Sum(s => s.EligibleScans) }).ToListSafeAsync(ct)).ToDictionary(s => s.Key, s => s.Scans);
        var tagNames = await TagNamesAsync(organizationId, ids, ct);
        var branchNames = await BranchNamesAsync(organizationId, ct);
        var links = new Dictionary<long, string>();
        foreach (var code in page.Where(c => c.ShortCode is not null)) links[code.Id] = await shortLinks.ForAsync(code, ct);
        return new PagedResult<QrCodeListItem>([.. page.Select(c => new QrCodeListItem(c.Id, c.QrName, c.QrType, c.QrMode, c.LifecycleStatus, c.BranchId,
            c.BranchId is { } b ? branchNames.GetValueOrDefault(b) : null, links.GetValueOrDefault(c.Id), current.GetValueOrDefault(c.Id),
            tagNames[c.Id].ToList(), totals.GetValueOrDefault(c.Id), c.CreatedAt, c.UpdatedAt))], total, query.Page, query.Size);
    }

    public async Task<QrCodeDetail> GetAsync(long organizationId, long id, CancellationToken ct = default) =>
        await MapAsync(await FindAsync(organizationId, id, "qr.view", ct), ct);

    public async Task<QrCodeDetail> CreateAsync(long organizationId, CreateQrCodeRequest request, CancellationToken ct = default)
    {
        await RequireBranchAsync(organizationId, "qr.create", request.BranchId, ct);
        var prepared = await writer.PrepareAsync(request, ct);
        if (request.CampaignId is { } campaignId)
        {
            await entitlements.RequireAsync(organizationId, Features.Campaigns, ct);
            var campaign = await campaigns.Query().FirstOrDefaultSafeAsync(c => c.OrganizationId == organizationId && c.Id == campaignId, ct);
            if (campaign is null || !(await access.GetAsync(ct)).Covers("campaign.manage", campaign.BranchId)) throw new NotFoundException("Campaign not found.");
        }

        // The lock makes the plan's limit exact when two requests arrive together.
        var code = await unitOfWork.InTransactionAsync(async () =>
        {
            if (prepared.Mode == QrMode.Dynamic) await RequireDynamicCapacityAsync(organizationId, 1, ct);
            var created = (await writer.InsertAsync(organizationId, [prepared], ct))[0];
            if (request.CampaignId is { } id) await campaignCodes.AddAsync(CampaignQrCode.Create(organizationId, id, created.Id, currentUser.UserId, Now), ct);
            await audit.RecordAsync(organizationId, "qr.created", "qr_code", created.Id, newValues: new { created.QrName, type = created.QrType.ToString(), mode = created.QrMode.ToString(), prepared.DestinationUrl }, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return created;
        }, $"qr-create:{organizationId}", ct);
        return await MapAsync(code, ct);
    }

    public async Task<QrCodeDetail> UpdateAsync(long organizationId, long id, UpdateQrCodeRequest request, CancellationToken ct = default)
    {
        var code = await FindAsync(organizationId, id, "qr.update", ct);
        if (request.BranchId != code.BranchId) await RequireBranchAsync(organizationId, "qr.update", request.BranchId, ct);
        var before = new { code.QrName, code.BranchId };
        code.Rename(request.Name);
        code.MoveToBranch(request.BranchId);
        await audit.RecordAsync(organizationId, "qr.updated", "qr_code", id, before, new { code.QrName, code.BranchId }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        if (request.Tags is not null) await writer.SetTagsAsync(organizationId, id, request.Tags, ct);
        return await MapAsync(code, ct);
    }

    public async Task<QrCodeDetail> UpdateDesignAsync(long organizationId, long id, QrDesignSpec spec, CancellationToken ct = default)
    {
        var code = await FindAsync(organizationId, id, "qr.update", ct);
        var valid = spec.Validated();
        var design = await designs.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == organizationId && d.QrCodeId == id && d.IsCurrent, ct);
        if (design is null)
        {
            design = QrDesign.Create(code);
            await designs.AddAsync(design, ct);
        }
        QrCodeWriter.Apply(design, valid);
        await audit.RecordAsync(organizationId, "qr.design_changed", "qr_code", id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return await MapAsync(code, ct);
    }

    public async Task<QrCodeDetail> ChangeDestinationAsync(long organizationId, long id, ChangeDestinationRequest request, CancellationToken ct = default)
    {
        var code = await FindAsync(organizationId, id, "qr.update", ct);
        code.EnsureDestinationEditable();
        var url = await policy.CheckAsync(request.Url, ct);
        await unitOfWork.InTransactionAsync(async () =>
        {
            var latest = await destinations.Query().Where(d => d.OrganizationId == organizationId && d.QrCodeId == id).OrderByDescending(d => d.VersionNumber).FirstOrDefaultSafeAsync(ct)
                ?? throw new NotFoundException("The code has no destination.");
            if (latest.DestinationUrl == url) throw new AppException("This is already the current destination.");
            latest.Close(Now);
            await unitOfWork.SaveChangesAsync(ct); // before the insert: only one version may be current
            await destinations.AddAsync(QrDestination.Create(code, url, latest.VersionNumber + 1, request.Reason, Now), ct);
            await audit.RecordAsync(organizationId, "qr.destination_changed", "qr_code", id, new { url = latest.DestinationUrl }, new { url, request.Reason }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, $"qr-destination:{id}", ct);
        return await MapAsync(code, ct);
    }

    public async Task<QrCodeDetail> ChangeStatusAsync(long organizationId, long id, QrLifecycleStatus status, CancellationToken ct = default)
    {
        var code = await FindAsync(organizationId, id, status == QrLifecycleStatus.Archived ? "qr.archive" : "qr.update", ct);
        var before = code.LifecycleStatus;
        await unitOfWork.InTransactionAsync(async () =>
        {
            switch (status)
            {
                case QrLifecycleStatus.Active:
                    // Paused codes already count towards the limit; an archived one starts counting again.
                    if (before == QrLifecycleStatus.Archived && code.QrMode == QrMode.Dynamic) await RequireDynamicCapacityAsync(organizationId, 1, ct);
                    code.Activate();
                    break;
                case QrLifecycleStatus.Paused: code.Pause(); break;
                case QrLifecycleStatus.Archived: code.Archive(Now); break;
                default: throw new AppException("Choose active, paused or archived.");
            }
            await audit.RecordAsync(organizationId, "qr.status_changed", "qr_code", id, new { status = before.ToString() }, new { status = status.ToString() }, ct: ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, $"qr-create:{organizationId}", ct);
        return await MapAsync(code, ct);
    }

    public async Task<IReadOnlyList<DestinationDto>> ListDestinationsAsync(long organizationId, long id, CancellationToken ct = default)
    {
        await FindAsync(organizationId, id, "qr.view", ct);
        var rows = await destinations.Query().Where(d => d.OrganizationId == organizationId && d.QrCodeId == id).OrderByDescending(d => d.VersionNumber).ToListSafeAsync(ct);
        var names = await UserNamesAsync(rows.Select(r => r.CreatedBy), ct);
        return [.. rows.Select(d => new DestinationDto(d.VersionNumber, d.DestinationUrl, d.IsCurrent, d.EffectiveFrom, d.EffectiveTo, d.ChangeReason, d.CreatedBy is { } u ? names.GetValueOrDefault(u) : null))];
    }

    public async Task<FileResult> ExportAsync(long organizationId, long id, string format, int size, CancellationToken ct = default)
    {
        var code = await FindAsync(organizationId, id, "qr.view", ct);
        var design = await DesignAsync(code, ct);
        return Render(code, await TextOfAsync(code, ct), design, format, size);
    }

    private FileResult Render(QrCode code, string text, QrDesignSpec design, string format, int size)
    {
        var matrix = encoder.Encode(text, design.Logo is not null);
        var name = QrFileNames.Safe(code.QrName);
        return format.ToLowerInvariant() switch
        {
            "svg" => new FileResult(Encoding.UTF8.GetBytes(QrRenderer.ToSvg(matrix, design)), "image/svg+xml", name + ".svg"),
            "png" => new FileResult(QrRenderer.ToPng(matrix, design, size), "image/png", name + ".png"),
            _ => throw new AppException("Choose svg or png."),
        };
    }

    public async Task<IReadOnlyList<string>> ListTagsAsync(long organizationId, CancellationToken ct = default) =>
        await tags.Query().Where(t => t.OrganizationId == organizationId).OrderBy(t => t.TagName).Select(t => t.TagName).ToListSafeAsync(ct);

    public async Task<QrCode> FindAsync(long organizationId, long id, string permission, CancellationToken ct = default)
    {
        var code = await codes.Query().FirstOrDefaultSafeAsync(c => c.OrganizationId == organizationId && c.Id == id, ct);
        return code is not null && (await access.GetAsync(ct)).Covers(permission, code.BranchId) ? code : throw new NotFoundException("QR code not found.");
    }

    private async Task<string> TextOfAsync(QrCode code, CancellationToken ct) => code.ShortCode is not null ? await shortLinks.ForAsync(code, ct) : StoredPayload.FromJson(code.EncodedPayload).Text ?? "";

    private async Task RequireDynamicCapacityAsync(long organizationId, int adding, CancellationToken ct)
    {
        var used = await codes.Query().Where(c => c.OrganizationId == organizationId && c.QrMode == QrMode.Dynamic && c.LifecycleStatus != QrLifecycleStatus.Archived).CountSafeAsync(ct);
        await entitlements.RequireCapacityAsync(organizationId, Features.DynamicQr, used, adding, ct);
    }

    private async Task RequireBranchAsync(long organizationId, string permission, long? branchId, CancellationToken ct)
    {
        (await access.GetAsync(ct)).Require(permission, branchId);
        if (branchId is { } id && !await branches.Query().AnySafeAsync(b => b.OrganizationId == organizationId && b.Id == id && b.RecordStatus == RecordStatus.Active, ct))
            throw new AppException("Choose an active branch.");
    }

    private async Task<QrDesignSpec> DesignAsync(QrCode code, CancellationToken ct)
    {
        var design = await designs.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == code.OrganizationId && d.QrCodeId == code.Id && d.IsCurrent, ct);
        return design is null ? new QrDesignSpec() : QrDesignSpec.FromJson(design.DesignConfig);
    }

    private async Task<QrCodeDetail> MapAsync(QrCode c, CancellationToken ct)
    {
        var payload = StoredPayload.FromJson(c.EncodedPayload);
        var destination = await destinations.Query().FirstOrDefaultSafeAsync(d => d.OrganizationId == c.OrganizationId && d.QrCodeId == c.Id && d.IsCurrent, ct);
        var campaignIds = await campaignCodes.Query().Where(m => m.OrganizationId == c.OrganizationId && m.QrCodeId == c.Id).Select(m => m.CampaignId).ToListSafeAsync(ct);
        var inCampaigns = await campaigns.Query().Where(m => m.OrganizationId == c.OrganizationId && campaignIds.Contains(m.Id)).ToListSafeAsync(ct);
        var branchNames = await BranchNamesAsync(c.OrganizationId, ct);
        var creators = await UserNamesAsync([c.CreatedBy], ct);
        var text = await TextOfAsync(c, ct);
        return new QrCodeDetail(c.Id, c.QrName, c.QrType, c.QrMode, c.LifecycleStatus, c.BranchId, c.BranchId is { } b ? branchNames.GetValueOrDefault(b) : null,
            c.ShortCode is null ? null : text, destination?.DestinationUrl, text, payload.Fields, await DesignAsync(c, ct),
            (await TagNamesAsync(c.OrganizationId, [c.Id], ct))[c.Id].ToList(), [.. inCampaigns.Select(m => new NamedId(m.Id, m.CampaignName))],
            c.CreatedBy is { } u ? creators.GetValueOrDefault(u) : null, c.CreatedAt, c.UpdatedAt, c.ShortDomainId is null ? null : shortLinks.Standard(c));
    }

    private async Task<ILookup<long, string>> TagNamesAsync(long organizationId, List<long> ids, CancellationToken ct)
    {
        var links = await codeTags.Query().Where(t => t.OrganizationId == organizationId && ids.Contains(t.QrCodeId)).ToListSafeAsync(ct);
        var tagIds = links.Select(l => l.TagId).Distinct().ToList();
        var names = (await tags.Query().Where(t => t.OrganizationId == organizationId && tagIds.Contains(t.Id)).ToListSafeAsync(ct)).ToDictionary(t => t.Id, t => t.TagName);
        return links.ToLookup(l => l.QrCodeId, l => names[l.TagId]);
    }

    private async Task<Dictionary<long, string>> BranchNamesAsync(long organizationId, CancellationToken ct) =>
        (await branches.Query().Where(b => b.OrganizationId == organizationId).ToListSafeAsync(ct)).ToDictionary(b => b.Id, b => b.BranchName);

    private async Task<Dictionary<long, string>> UserNamesAsync(IEnumerable<long?> values, CancellationToken ct)
    {
        var ids = values.OfType<long>().Distinct().ToList();
        return (await users.Query().Where(u => ids.Contains(u.Id)).ToListSafeAsync(ct)).ToDictionary(u => u.Id, u => u.DisplayName);
    }
}

public static class QrFileNames
{
    /// <summary>Letters of any language, digits, spaces, dot, dash and underscore.</summary>
    public static string Safe(string name)
    {
        var clean = new string(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' ? c : '-').ToArray()).Trim(' ', '-');
        return clean.Length == 0 ? "qr-code" : clean[..Math.Min(clean.Length, 80)];
    }
}
