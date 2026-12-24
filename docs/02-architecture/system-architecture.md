# System Architecture

## Logical components
- Next.js web application: QR generator, dashboard, organization settings and reports.
- .NET API: authentication, business rules, QR records, billing and administration.
- QR generation component: encodes content, composes design/logo and creates exports.
- Redirect component: resolves dynamic identifiers, validates status and redirects.
- PostgreSQL: users, organizations, QR metadata, destinations, subscriptions and events.
- Blob storage: generated images, exports and uploaded assets.
- Analytics pipeline: ingests, filters, aggregates and reports scan events.

## High-level diagram

```mermaid
flowchart LR
  U[Browser / Mobile] --> WEB[Next.js Web App]
  WEB --> API[.NET 10 Web API]
  API --> DB[(PostgreSQL 16)]
  API --> BLOB[Azure Blob Storage]
  API --> QR[QR Generation Component]
  SCAN[Phone QR Scanner] --> REDIR[Dynamic Redirect Endpoint]
  REDIR --> DB
  REDIR --> EVENTS[Scan Event Pipeline]
  EVENTS --> DB
  API --> MON[Application Insights]
  REDIR --> MON
```

## Design guidance
- Keep redirect handling lightweight and independently scalable.
- Consider caching active destination lookups, while defining how quickly destination changes and pause actions take effect.
- Make organization ownership explicit in domain and persistence boundaries.
- Store destination history instead of overwriting it without traceability.
- Use asynchronous processing for scan analytics where appropriate, with resilient delivery and observable failure handling.

## Deployment topology
Azure services and exact hosting topology remain to be selected. See the DevOps documentation; do not infer production resources from this logical diagram.
