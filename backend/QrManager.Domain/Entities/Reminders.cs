using QrManager.Domain.Common;

namespace QrManager.Domain.Entities;

/// <summary>Which reminder emails an organization wants. Without a row, all of them.</summary>
public sealed class ReminderSettings : AuditableEntity, ITenantOwned
{
    private ReminderSettings() { }

    public long OrganizationId { get; private set; }
    public bool PlanReminders { get; private set; } = true;
    public bool InvoiceReminders { get; private set; } = true;
    public bool ScanLimitReminders { get; private set; } = true;
    public bool ApiKeyReminders { get; private set; } = true;

    public static ReminderSettings Create(long organizationId) => new() { OrganizationId = Guard.Id(organizationId, "Organization") };

    public void Update(bool plan, bool invoices, bool scanLimit, bool apiKeys) =>
        (PlanReminders, InvoiceReminders, ScanLimitReminders, ApiKeyReminders) = (plan, invoices, scanLimit, apiKeys);
}
