# Dynamic QR Redirect Flow

A dynamic QR code encodes a short URL such as `https://qr.antonysoft.com/r/{code}`.

```mermaid
sequenceDiagram
  participant Scanner
  participant Redirect as Redirect Service
  participant Store as Destination Store
  participant Events as Scan Event Pipeline
  Scanner->>Redirect: GET /r/{code}
  Redirect->>Store: Resolve identifier and status
  Store-->>Redirect: Current destination and status
  Redirect->>Redirect: Validate destination and policy
  Redirect->>Events: Record eligible event
  Redirect-->>Scanner: HTTP redirect
```

## Required behavior
- Validate the identifier and code status.
- Apply the schedule, then the password. Stay closed when either can't be read ([ADR-0010](../10-decisions/ADR-0010-code-rules.md)).
- Resolve the destination: the first matching visitor rule, otherwise the current one.
- Apply destination safety checks and reject unsafe schemes.
- Record eligible scan events without making the redirect depend on a fragile analytics operation.
- Return an appropriate HTTP redirect.
- Monitor failures and unusual traffic without collecting unnecessary personal data.

## Operational prerequisites
Do not launch dynamic QR codes until redirect-domain ownership, HTTPS, monitoring, alerting, backup/recovery, abuse reporting and subscription lifecycle behavior are ready.
