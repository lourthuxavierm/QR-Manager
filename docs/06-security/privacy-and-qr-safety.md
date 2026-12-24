# Privacy and QR Safety

## Scan analytics privacy
Potential event fields include timestamp, QR identifier, user-agent category, device/browser category and referrer where available. IP-derived location is approximate and must not be presented as precise GPS. Avoid precise location collection unless justified, permissioned and disclosed.

Define:
- Privacy notice and lawful purpose.
- Data minimization and access controls.
- Retention periods and deletion processes. Set: individual scans are deleted after 366 days; daily totals, which hold no device data, stay.
- Handling of user requests and applicable Indian privacy obligations, with legal review.

## QR safety
- Show destination previews where practical.
- Validate destination URLs and block unsafe schemes.
- Use URL reputation checks and abuse reporting.
- Provide an operational process to review and disable harmful codes.
- Monitor redirect abuse and rate-limit suspicious activity.
- A customer's brand never appears on a blocked page, and a branded page with a form says that QR Manager provides it.
- A customer's domain serves only that customer's short links, never the API or another customer's codes.
- Never claim a QR image guarantees that its destination is safe.
