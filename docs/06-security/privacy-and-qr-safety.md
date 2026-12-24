# Privacy and QR Safety

## Scan analytics privacy
Potential event fields include timestamp, QR identifier, user-agent category, device/browser category and referrer where available. IP-derived location is approximate and must not be presented as precise GPS. Avoid precise location collection unless justified, permissioned and disclosed.

Define:
- Privacy notice and lawful purpose.
- Data minimization and access controls.
- Retention periods and deletion processes. Set: individual scans are deleted after 366 days; daily totals, which hold no device data, stay.
- Handling of user requests and applicable Indian privacy obligations, with legal review.

## Addresses of people who use the app
- The audit log records the IP address and a browser summary ("Chrome on Windows") of people who change something in the app. The full user agent is not kept.
- Security events record the same for sign-ins, wrong passwords and password changes, and the address that used a refused API key. They are deleted after 366 days.
- Addresses are never recorded for scans, for changes made with an API key, or for our own staff in a customer's log.
- Organizations on a plan with the extended audit log can see and export them. The privacy notice must say so.
- Audit rows have no end date yet. ADR-0012 recommends clearing their addresses after 12 months.

## QR safety
- Show destination previews where practical.
- Validate destination URLs and block unsafe schemes.
- Use URL reputation checks and abuse reporting.
- Provide an operational process to review and disable harmful codes.
- Monitor redirect abuse and rate-limit suspicious activity.
- A customer's brand never appears on a blocked page, and a branded page with a form says that QR Manager provides it.
- A customer's domain serves only that customer's short links, never the API or another customer's codes.
- Never claim a QR image guarantees that its destination is safe.
