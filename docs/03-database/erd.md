# Entity Relationship Diagram

The diagram is conceptual and intentionally omits detailed columns and cardinalities that require final schema review.

```mermaid
erDiagram
  USERS ||--o{ USER_ROLES : assigned
  ORGANIZATIONS ||--o{ BRANCHES : contains
  ORGANIZATIONS ||--o{ USER_ROLES : scopes
  BRANCHES o|--o{ USER_ROLES : scopes
  ORGANIZATIONS ||--o{ QRCODE : owns
  BRANCHES o|--o{ QRCODE : groups
  QRCODE ||--o{ QRCODE_DESTINATIONS : has_history
  QRCODE ||--o{ QRCODE_DESIGNS : uses
  QRCODE ||--o{ QRCODE_SCANS : receives
  QRCODE }o--o{ QRCODE_CAMPAIGNS : grouped_in
  ORGANIZATIONS ||--o{ SUBSCRIPTIONS : subscribes
  SUBSCRIPTION_PLANS ||--o{ SUBSCRIPTIONS : defines
  ORGANIZATIONS ||--o{ APIKEYS : owns
  USERS ||--o{ AUDITLOGS : performs
```

Review this diagram against the implemented schema before using it to generate migrations.
