# Webhooks Module

## Scope
Outgoing https requests that tell a customer's own system about changes. Professional and Enterprise. Needs `webhooks.manage` for the whole organization.

## A request

```
POST /webhooks/qr HTTP/1.1
Content-Type: application/json; charset=utf-8
User-Agent: QrManager-Webhooks/1.0
QrManager-Event-Id: evt_0194f5c0...
QrManager-Event-Type: qr_code.destination_changed
QrManager-Signature: t=1766642400,v1=5257a869...

{"id":"evt_0194f5c0...","type":"qr_code.destination_changed","created_at":"2026-12-25T06:00:00Z","organization_id":12,
 "data":{"id":345,"destination_url":"https://example.com/new"}}
```

New fields can be added. Existing ones keep their name and meaning.

## Events

| Event | `data` |
|---|---|
| `qr_code.created` | `id`, `name`, `type`, `mode`, `destination_url` |
| `qr_code.updated` | `id`, `name`, `branch_id` |
| `qr_code.design_changed` | `id` |
| `qr_code.destination_changed` | `id`, `destination_url` |
| `qr_code.status_changed` | `id`, `status` (`active`, `paused`) |
| `qr_code.archived` | `id`, `status` |
| `qr_code.blocked` | `id` |
| `bulk_job.completed` | `id`, `name`, `created`, `failed` |
| `campaign.created`, `campaign.updated` | `id`, `name`, `starts_at`, `ends_at` |
| `campaign.status_changed` | `id`, `status` |
| `campaign.codes_added` | `id`, `qr_code_ids` |
| `campaign.code_removed` | `id`, `qr_code_id` |
| `member.joined` | `user_id` |
| `member.status_changed` | `user_id`, `status` |
| `invoice.issued` | `id`, `number`, `total` |
| `payment.confirmed` | `invoice_id`, `invoice_number` |
| `subscription.cancelled` | `id`, `access_until` |
| `subscription.shortened` | `id`, `access_until` |
| `scans.daily_summary` | `date`, `timezone`, `scans`, `scanned_qr_codes`, `top_qr_codes` (20 at most, `id` and `scans`) |
| `webhook.test` | `message` |

Payloads hold no names or email addresses of people. Read more through the API with the ID.

`scans.daily_summary` is sent once a day for the day before, in the organization's time zone, and also when there were no scans.

## Checking a request

1. Read the raw body, before parsing it.
2. Split `QrManager-Signature` at the commas. `t` is a Unix time; there can be two `v1` values for a day after the secret was replaced.
3. Compute HMAC-SHA256 of `t`, a dot and the body, with the whole secret including `whsec_`, as lowercase hex.
4. Compare it with each `v1` in constant time. Refuse a `t` that is more than 5 minutes away.
5. Answer 2xx within 10 seconds and do slow work afterwards. Ignore an `id` you have already handled.

## Adding an event

Audit the change after the record is saved, then add the audit action to `WebhookEvents.ByAction` and the event to `WebhookEvents.All`.
List only fields that any manager of the organization may see.

## Acceptance criteria
- An event is sent only for a change that was saved, and at least once.
- Requests never reach private or special addresses, also when the name changes its address.
- The secret is shown once, stored encrypted and never logged or audited.
- A slow or broken customer does not delay others.
- A lapsed plan stops sending; webhooks can still be deleted.

**Status:** Built. Decisions: [ADR-0012](../10-decisions/ADR-0012-webhooks-and-extended-audit-log.md).
