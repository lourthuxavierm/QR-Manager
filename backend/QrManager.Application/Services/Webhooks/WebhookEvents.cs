using System.Text.Json;
using System.Text.Json.Nodes;

namespace QrManager.Application.Services.Webhooks;

public sealed record WebhookEventType(string Type, string Description);

/// <summary>
/// The public events and the audit actions they come from. Only the listed fields leave the system: audit values can hold
/// email addresses, reasons and references that a webhook receiver must not get. Names and fields are a contract, so add but don't rename.
/// </summary>
public static class WebhookEvents
{
    public const string DailySummary = "scans.daily_summary";
    /// <summary>Sent only by "Send test event"; it can't be chosen.</summary>
    public const string Test = "webhook.test";

    private sealed record Source(string Type, string IdName, params string[] Fields);

    /// <summary>Audit action to event. A field is "audit name:public name"; "old." reads the values before the change.</summary>
    private static readonly Dictionary<string, Source> ByAction = new()
    {
        ["qr.created"] = new("qr_code.created", "id", "qrName:name", "type:type", "mode:mode", "destinationUrl:destination_url"),
        ["qr.updated"] = new("qr_code.updated", "id", "qrName:name", "branchId:branch_id"),
        ["qr.design_changed"] = new("qr_code.design_changed", "id"),
        ["qr.destination_changed"] = new("qr_code.destination_changed", "id", "url:destination_url"),
        ["qr.status_changed"] = new("qr_code.status_changed", "id", "status:status"),
        ["qr.blocked_by_platform"] = new("qr_code.blocked", "id"),
        ["bulk.completed"] = new("bulk_job.completed", "id", "jobName:name", "created:created", "failed:failed"),
        ["campaign.created"] = new("campaign.created", "id", "campaignName:name", "startsAt:starts_at", "endsAt:ends_at"),
        ["campaign.updated"] = new("campaign.updated", "id", "campaignName:name", "startsAt:starts_at", "endsAt:ends_at"),
        ["campaign.status_changed"] = new("campaign.status_changed", "id", "status:status"),
        ["campaign.codes_added"] = new("campaign.codes_added", "id", "qrCodeIds:qr_code_ids"),
        ["campaign.code_removed"] = new("campaign.code_removed", "id", "old.qrCodeId:qr_code_id"),
        ["member.joined"] = new("member.joined", "user_id"),
        ["member.status_changed"] = new("member.status_changed", "user_id", "status:status"),
        ["billing.invoice_issued"] = new("invoice.issued", "id", "invoiceNumber:number", "totalAmount:total"),
        ["billing.payment_confirmed"] = new("payment.confirmed", "invoice_id", "invoiceNumber:invoice_number"),
        ["billing.plan_shortened_by_refund"] = new("subscription.shortened", "id", "accessUntil:access_until"),
        ["billing.subscription_cancelled"] = new("subscription.cancelled", "id", "accessUntil:access_until"),
    };

    private const string Archived = "qr_code.archived";

    public static readonly IReadOnlyList<WebhookEventType> All =
    [
        new("qr_code.created", "A QR code was created. Bulk generation sends one bulk_job.completed instead."),
        new("qr_code.updated", "A QR code's name, branch or tags changed"),
        new("qr_code.design_changed", "A QR code's design changed"),
        new("qr_code.destination_changed", "A dynamic code points to a new link"),
        new("qr_code.status_changed", "A QR code was paused or activated"),
        new(Archived, "A QR code was archived"),
        new("qr_code.blocked", "We blocked a QR code after a safety review"),
        new("bulk_job.completed", "A bulk generation finished"),
        new("campaign.created", "A campaign was created"),
        new("campaign.updated", "A campaign's details changed"),
        new("campaign.status_changed", "A campaign was started, stopped or archived"),
        new("campaign.codes_added", "QR codes were added to a campaign"),
        new("campaign.code_removed", "A QR code was removed from a campaign"),
        new("member.joined", "A person joined the organization"),
        new("member.status_changed", "A member was suspended, activated or removed"),
        new("invoice.issued", "An invoice was issued"),
        new("payment.confirmed", "A payment was confirmed"),
        new("subscription.cancelled", "The subscription was cancelled"),
        new("subscription.shortened", "A payment was refunded in full, so the plan ends earlier or has ended"),
        new(DailySummary, "Yesterday's scans, once a day"),
    ];

    /// <summary>True when an audit action has a public event, before any value is read.</summary>
    public static bool IsPublic(string action) => ByAction.ContainsKey(action);

    /// <summary>The event for an audited change, with only its public fields.</summary>
    public static (string Type, JsonObject Data)? FromAudit(string action, long entityId, object? oldValues, object? newValues)
    {
        if (!ByAction.TryGetValue(action, out var source)) return null;
        var (before, after) = (Read(oldValues), Read(newValues));
        var data = new JsonObject { [source.IdName] = entityId };
        foreach (var field in source.Fields)
        {
            var (from, to) = (field[..field.IndexOf(':')], field[(field.IndexOf(':') + 1)..]);
            var value = from.StartsWith("old.", StringComparison.Ordinal) ? before?[from[4..]] : after?[from];
            // Enum names are written like everywhere else in the API: past_due, not PastDue.
            data[to] = to is "type" or "mode" or "status" && value is not null ? JsonNamingPolicy.SnakeCaseLower.ConvertName(value.GetValue<string>()) : value?.DeepClone();
        }
        var type = source.Type == "qr_code.status_changed" && (string?)data["status"] == "archived" ? Archived : source.Type;
        return (type, data);
    }

    public static string Payload(string eventId, string type, long organizationId, DateTime utcNow, JsonObject data) => new JsonObject
    {
        ["id"] = eventId, ["type"] = type, ["created_at"] = utcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
        ["organization_id"] = organizationId, ["data"] = data.DeepClone(),
    }.ToJsonString();

    private static JsonObject? Read(object? values) => values is null ? null : JsonSerializer.SerializeToNode(values, JsonSerializerOptions.Web) as JsonObject;
}
