# Technology Stack

| Layer | Proposed technology | Notes |
|---|---|---|
| Web frontend | Next.js, React | Dashboard, generator, settings and reports |
| Language | TypeScript | Frontend implementation |
| Backend | ASP.NET Core / .NET 10 Web API | Business rules and APIs |
| Database | PostgreSQL 16 | Relational system of record |
| ORM | Entity Framework Core | Migrations and persistence |
| QR encoding | Maintained QR encoding library | Select and review during implementation |
| Image processing | Server-side image composition/export | Logo and branded artwork |
| Object storage | Azure Blob Storage | Generated exports and uploaded assets |
| Hosting | Microsoft Azure | Final services/regions to be selected |
| Authentication | ASP.NET Core Identity or equivalent | Secure identity and session lifecycle |
| API docs | OpenAPI / Swagger | Contract publication |
| Monitoring | Azure Application Insights | Logs, traces, metrics and alerts |
| Payments | India-supported payment gateway | Provider selection pending |

## Configuration rules
- Keep secrets out of source control.
- Use environment-specific configuration.
- Validate configuration at application startup.
- Do not assume local development settings are production-safe.
- Record material technology/provider choices as Architecture Decision Records.
