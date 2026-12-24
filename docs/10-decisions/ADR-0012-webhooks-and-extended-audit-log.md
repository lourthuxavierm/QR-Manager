# ADR-0012: Webhooks and the extended audit log

- **Status:** Accepted
- **Date:** 2026-12-25

## Decision: webhooks

- **Events come from audit rows.** `AuditLogService.RecordAsync` hands each audited change to `WebhookOutbox`. `WebhookEvents`
  maps audit actions to public event names and lists the fields that may leave. Nothing else of an audit row is sent.
- **Outbox in the same transaction.** Delivery rows are saved with the change. A change that rolls back sends nothing, and a
  change that is saved is not forgotten. Without webhooks an organization pays one small query per request that changes something.
- **At least once.** An event keeps its ID through every attempt and "Send again". Receivers must ignore repeats. Order is not promised.
- **Workers claim rows** with `FOR UPDATE SKIP LOCKED` and a lease of 2 minutes, so several API instances can run. A claim counts as an
  attempt, so a row that crashes a worker can't return for ever. There are 32 requests at once, and 4 for one organization.
- **Retries:** 8 attempts in about 24 hours. When a delivery runs out of attempts and the endpoint had no success for 3 days, it is
  turned off and the owner gets an email. Deliveries are deleted after 30 days.
- **Signature:** `QrManager-Signature: t=<unix time>,v1=<hex>`, HMAC-SHA256 of `<time>.<body>`. After a rotation both secrets sign for 24 hours.
  The secret is encrypted with `ISecretProtector`, not hashed, because we sign with it. It is shown once.
- **Scans** are sent as one summary a day. An event for each scan would cost more than the redirect itself.
- **A lapsed plan** stops sending. Webhooks stay listed and can be turned off or deleted. Events in that time are not sent later.

## Decision: customers choose the address, so it is not trusted

- Links are https, port 443, with a domain name and without a user name.
- The address is checked **when the connection is made**, in `SocketsHttpHandler.ConnectCallback`, and the checked address is the one used.
  A check at an earlier time could be beaten by a name that changes its answer (DNS rebinding).
- Private, loopback, link-local, carrier, multicast, documentation, tunnel and mapped addresses are refused, and so is Azure's host address
  168.63.129.16. One such address refuses the whole name.
- Redirects are not followed, no proxy is used, a request ends after 10 seconds, and 1 KB of the answer is read.

## Decision: audit log

- New rows record the kind of caller (person, API key, our staff, system) and a request ID. Address and browser are recorded only for
  people who act in their own organization. A database check enforces the address rule.
- Viewing, the action group and the record filter stay in every plan. Person and date filters, addresses and the full export need
  `advanced_audit`, and a role that covers the whole organization.
- The export holds at most 10,000 rows and is audited.
- Our staff appear as "QR Manager support", without a name or address.

## Decision: security events

- `security_events` holds sign-ins, wrong passwords, password changes, ended sessions and refused API keys. Owners with `advanced_audit` see them.
- A sign-in belongs to the organization it opened. Events of the account itself have no organization, so each organization the
  person belongs to at that moment gets its own row. If there is more than one, these rows have no address or browser, and one complete
  row without an organization stays for the platform.
- An unknown email address is not recorded: anyone could fill the table. Attempts on a locked account and repeated uses of a refused key are limited.
- Events are deleted after 366 days (`App__SecurityEventRetentionDays`).

## Audit retention: recommendation

The application role can't change or delete audit rows, and that should stay. Keep the rows while the organization exists. The owner
decided on 24 December 2026 to keep the addresses and browsers in them for ever too. They are personal data, so the privacy notice must say so,
and the legal review of Indian privacy rules must confirm it.

## Known limits

- Deleting a webhook in the same moment as a change that sends to it can refuse that change once. Trying again works.
- A bulk generation sends one event, not one for each code.
