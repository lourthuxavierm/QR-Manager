using System.Text.Json.Nodes;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Billing;
using QrManager.Domain.Entities;

namespace QrManager.Application.Services.Webhooks;

/// <summary>Sends <c>scans.daily_summary</c> for each finished day, in the organization's time zone. One event a day replaces an event per scan.</summary>
public sealed class ScanSummaryTask(IRepository<WebhookEndpoint> endpoints, IRepository<WebhookDelivery> deliveries, IRepository<Organization> organizations,
    IRepository<ScanDailyAggregate> scans, IWebhookOutbox outbox, IEntitlementService entitlements, IUnitOfWork unitOfWork, TimeProvider clock) : IDailyTask
{
    /// <summary>Days looked back: the daily job drifts and can skip a calendar day.</summary>
    private const int DaysBack = 3;
    private const int TopCodes = 20;

    public string Name => "webhook scan summaries";

    public async Task RunAsync(CancellationToken ct = default)
    {
        var enabled = (await endpoints.Query().Where(e => e.IsEnabled).ToListSafeAsync(ct)).Where(e => e.Events().Contains(WebhookEvents.DailySummary)).ToList();
        foreach (var group in enabled.GroupBy(e => e.OrganizationId))
        {
            if (!(await entitlements.GetAsync(group.Key, ct)).Allows(Features.Webhooks)) continue;
            var organization = await organizations.Query().FirstOrDefaultSafeAsync(o => o.Id == group.Key, ct);
            if (organization is null) continue;
            var today = organization.LocalDate(clock.GetUtcNow().UtcDateTime);
            for (var back = DaysBack; back >= 1; back--)
            {
                var day = today.AddDays(-back);
                // Not for days before the webhook existed.
                var targets = group.Where(e => organization.LocalDate(e.CreatedAt) <= day).ToList();
                if (targets.Count > 0) await AddAsync(organization, day, targets, ct);
            }
        }
    }

    private Task AddAsync(Organization organization, DateOnly day, List<WebhookEndpoint> targets, CancellationToken ct) => unitOfWork.InTransactionAsync(async () =>
    {
        // The ID names the day, so a repeated run or a second instance finds the event and adds nothing.
        var (orgId, eventId) = (organization.Id, $"evt_scans_{organization.Id}_{day:yyyyMMdd}");
        var done = await deliveries.Query().Where(d => d.OrganizationId == orgId && d.EventId == eventId).Select(d => d.WebhookEndpointId).ToListSafeAsync(ct);
        var missing = targets.Where(t => !done.Contains(t.Id)).ToList();
        if (missing.Count == 0) return 0;
        var rows = await scans.Query().Where(s => s.OrganizationId == orgId && s.ScanDate == day && s.EligibleScans > 0).ToListSafeAsync(ct);
        await outbox.AddAsync(missing, eventId, WebhookEvents.DailySummary, new JsonObject
        {
            ["date"] = day.ToString("yyyy-MM-dd"), ["timezone"] = organization.Timezone, ["scans"] = rows.Sum(r => r.EligibleScans), ["scanned_qr_codes"] = rows.Count,
            ["top_qr_codes"] = new JsonArray([.. rows.OrderByDescending(r => r.EligibleScans).ThenBy(r => r.QrCodeId).Take(TopCodes)
                .Select(r => (JsonNode)new JsonObject { ["id"] = r.QrCodeId, ["scans"] = r.EligibleScans })]),
        }, ct);
        return await unitOfWork.SaveChangesAsync(ct);
    }, $"webhook-summary:{organization.Id}", ct);
}

/// <summary>Deletes deliveries after 30 days: they hold payloads and answers of customers' servers.</summary>
public sealed class WebhookRetentionTask(IRetentionStore store, TimeProvider clock) : IDailyTask
{
    public const int RetentionDays = 30;
    public string Name => "webhook delivery retention";
    public Task RunAsync(CancellationToken ct = default) => store.DeleteWebhookDeliveriesBeforeAsync(clock.GetUtcNow().UtcDateTime.AddDays(-RetentionDays), ct);
}
