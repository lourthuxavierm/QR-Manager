# Database Design

## Proposed entities

| Entity/table | Purpose |
|---|---|
| Users | Application identities and profile data |
| Organizations | Customer business accounts |
| Branches | Organization locations and operating units |
| Roles | Permission definitions |
| UserRoles | Organization/branch role assignments |
| QRCode | QR metadata, type, status and ownership |
| QRCodeDestinations | Current and historical dynamic destinations |
| QRCodeDesigns | Colors, logo references and layout settings |
| QRCodeCampaigns | Campaign grouping and metadata |
| QRCodeScans | Eligible scan events or event references |
| QRCodeTags | Search and categorization |
| QRCodeFiles | Generated image/export references |
| SubscriptionPlans | Plan definitions and entitlements |
| Subscriptions | Customer subscription state |
| Payments | Payment references and reconciliation status |
| APIKeys | Hashed API credentials and scopes |
| AuditLogs | Administrative and security activity |

## Data integrity requirements
- Use UUIDs for major entities.
- Enforce organization ownership in every relevant query and write.
- Uniquely constrain dynamic short identifiers.
- Index common lookup fields based on query patterns.
- Preserve destination history.
- Define retention, archival and deletion rules for scan events.
- Store API keys as hashes; never store raw API secrets.
- Use database constraints for invariants where practical.

## Implementation status
This document captures the proposed logical design. Confirm actual table names, columns, types, nullability, indexes and foreign keys against the SQL scripts and EF Core migrations.
