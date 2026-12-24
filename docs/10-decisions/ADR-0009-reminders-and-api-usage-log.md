# ADR-0009: Reminder emails and the API usage log

- **Status:** Accepted
- **Date:** 2026-12-25

## Reminder emails

- A daily task sends them. Each subject (a plan period, an invoice, a month's scans, an API key) has one current stage, worked out from
  its dates. A missed run therefore sends the right reminder late, never several old ones.
- Stages: plan ends in 7 days, in 1 day, ended with grace period, now Free; a cancelled plan gets one notice with its end date, in its last
  7 days. Invoice due in 2 days, overdue. Scans at 80% and 100%. API key expires in 7 days.
- Dates are days in the organization's time zone. Only active organizations get reminders.
- Recipients are the owner and active members with `billing.manage` (API keys: `api.manage`) for the whole organization. A role limited to
  a branch does not count. Each category can be switched off; an ended plan and an overdue invoice still reach the owner.
- **Once per event and person.** `reminder_deliveries` has a unique key that is claimed before sending. A refused email is tried again on
  later runs, three times at most and at least an hour apart. If the API stops between the claim and the mail server's answer, the
  email is not sent again: we accept a rare missing reminder rather than a duplicate.
- `notification_logs` was not used: it has no event key, no attempt count and no row-level security, and it stores the address.
  `reminder_deliveries` holds the user's ID and the event, no address and no text.
- **Time of day.** The maintenance worker runs at start and then every day at 04:00 UTC, 09:30 in India. Before, it ran every 24 hours from
  the start of the API, at any hour. Reminders skip a run outside 08:00 to 21:00 in India, so a deployment at night sends nothing
  until the morning. Organizations far from India may get them at night; add a time per organization when there are such customers.
- Line breaks and text direction marks in customer names are removed, so a name can't add a header or fake a line. Emails are plain text without tracking.

## API usage log

- One row per request with a genuine API key: method, route template, status, duration, request ID, key and time. Never the address, its
  values, the query string, the body or the key. Requests with a revoked, expired or over-limit key are included; an unknown key can't be assigned to anyone.
- Written through a bounded in-memory queue in batches, like scans. When it is full, entries are dropped. A crash can lose the last ones.
- Refused calls (401 and 429) have no rate limit of their own, so only 120 per key and minute are recorded.
- `usage_date` is the day in the organization's time zone when the request was made, like scan days, so reports group by a plain column.
- Entries are deleted after 90 days (`App__ApiUsageRetentionDays`). The API role may add and delete them, not change them.

## Open

- No summary table. If a customer makes millions of requests a month, add daily totals before raising the limits.
