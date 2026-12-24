using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Notifications;

public sealed record ReminderSettingsDto(bool PlanReminders = true, bool InvoiceReminders = true, bool ScanLimitReminders = true, bool ApiKeyReminders = true);

public interface IReminderSettingsService
{
    Task<ReminderSettingsDto> GetAsync(long organizationId, CancellationToken ct = default);
    Task<ReminderSettingsDto> UpdateAsync(long organizationId, ReminderSettingsDto request, CancellationToken ct = default);
}

public sealed class ReminderSettingsService(IRepository<ReminderSettings> settings, IAccessService access, IAuditLogService audit, IUnitOfWork unitOfWork) : IReminderSettingsService
{
    public async Task<ReminderSettingsDto> GetAsync(long organizationId, CancellationToken ct = default) =>
        Map(await settings.Query().FirstOrDefaultSafeAsync(s => s.OrganizationId == organizationId, ct));

    public async Task<ReminderSettingsDto> UpdateAsync(long organizationId, ReminderSettingsDto request, CancellationToken ct = default)
    {
        (await access.GetAsync(ct)).Require("organization.manage", null);
        var row = await settings.Query().FirstOrDefaultSafeAsync(s => s.OrganizationId == organizationId, ct);
        var before = Map(row);
        if (row is null) await settings.AddAsync(row = ReminderSettings.Create(organizationId), ct);
        row.Update(request.PlanReminders, request.InvoiceReminders, request.ScanLimitReminders, request.ApiKeyReminders);
        await audit.RecordAsync(organizationId, "organization.reminders_changed", "organization", organizationId, before, Map(row), ct: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(row);
    }

    private static ReminderSettingsDto Map(ReminderSettings? s) => s is null ? new() : new(s.PlanReminders, s.InvoiceReminders, s.ScanLimitReminders, s.ApiKeyReminders);
}
