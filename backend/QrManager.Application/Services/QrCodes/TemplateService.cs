using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.QrCodes;

public sealed record TemplateDto(long Id, string Name, string? Description, QrDesignSpec Design, bool IsPlatform);
public sealed record SaveTemplateRequest(string Name, string? Description, QrDesignSpec Design);

public interface ITemplateService
{
    Task<IReadOnlyList<TemplateDto>> ListAsync(long organizationId, CancellationToken ct = default);
    Task<TemplateDto> SaveAsync(long organizationId, long? id, SaveTemplateRequest request, CancellationToken ct = default);
    Task ArchiveAsync(long organizationId, long id, CancellationToken ct = default);
}

public sealed class TemplateService(IRepository<QrTemplate> templates, IUnitOfWork unitOfWork, IAuditLogService audit) : ITemplateService
{
    public async Task<IReadOnlyList<TemplateDto>> ListAsync(long organizationId, CancellationToken ct = default) =>
        [.. (await templates.Query().Where(t => (t.OrganizationId == null || t.OrganizationId == organizationId) && t.RecordStatus == RecordStatus.Active)
            .OrderBy(t => t.TemplateName).ToListSafeAsync(ct)).Select(Map)];

    public async Task<TemplateDto> SaveAsync(long organizationId, long? id, SaveTemplateRequest request, CancellationToken ct = default)
    {
        var json = (request.Design ?? new QrDesignSpec()).Validated().ToJson();
        QrTemplate template;
        if (id is { } existing)
        {
            template = await FindAsync(organizationId, existing, ct);
            template.Update(request.Name, request.Description, json);
        }
        else
        {
            template = QrTemplate.Create(organizationId, request.Name, request.Description, json);
            await templates.AddAsync(template, ct);
        }
        await unitOfWork.SaveChangesAsync(ct);
        await audit.RecordAsync(organizationId, id is null ? "template.created" : "template.updated", "qr_template", template.Id, newValues: new { template.TemplateName }, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(template);
    }

    public async Task ArchiveAsync(long organizationId, long id, CancellationToken ct = default)
    {
        (await FindAsync(organizationId, id, ct)).ChangeStatus(RecordStatus.Archived);
        await audit.RecordAsync(organizationId, "template.archived", "qr_template", id, ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<QrTemplate> FindAsync(long organizationId, long id, CancellationToken ct) =>
        await templates.Query().FirstOrDefaultSafeAsync(t => t.OrganizationId == organizationId && t.Id == id, ct) ?? throw new NotFoundException("Template not found.");

    private static TemplateDto Map(QrTemplate t) => new(t.Id, t.TemplateName, t.Description, QrDesignSpec.FromJson(t.DesignConfig), t.OrganizationId is null);
}
