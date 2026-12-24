# Antony QR Manager Documentation

**Company:** Antony Soft Technologies  
**Product:** Antony QR Manager  
**Tagline:** Create. Customize. Manage. Measure.

This documentation is the working source of truth for product scope, architecture, database, APIs, security, development and delivery. It follows the repository's monorepo layout and the product case study dated 16 December 2026.

## Documentation map

| Area | Purpose |
|---|---|
| [00 - Overview](00-overview/README.md) | Product context, vision and technology |
| [01 - Requirements](01-requirements/README.md) | Functional and non-functional requirements, roles |
| [02 - Architecture](02-architecture/README.md) | System structure, flows and technical decisions |
| [03 - Database](03-database/README.md) | PostgreSQL design, ERD and conventions |
| [04 - API](04-api/README.md) | API standards and planned endpoint catalogue |
| [05 - Modules](05-modules/README.md) | Module scope and acceptance criteria |
| [06 - Security](06-security/README.md) | Tenant isolation, privacy and QR safety |
| [07 - Development](07-development/README.md) | Local setup, Git, standards and testing |
| [08 - DevOps](08-devops/README.md) | CI/CD, Azure and environments |
| [09 - Planning](09-project-planning/README.md) | Roadmap, backlog and release plan |
| [10 - Decisions](10-decisions/README.md) | Architecture decision records |

## Status vocabulary

- **Planned:** described in product scope but not implemented.
- **Scaffolded:** repository structure or placeholder exists.
- **Implemented:** code exists and has been reviewed.
- **Tested:** automated or documented verification has passed.
- **Production-ready:** security, reliability, operational and release criteria have been met.

Do not describe a planned feature as implemented. Update the relevant document and status when implementation changes.

## Baseline stack

- Next.js, React and TypeScript
- ASP.NET Core Web API / .NET 10
- PostgreSQL 16 and Entity Framework Core
- Azure Blob Storage (planned; nothing needs file storage yet)
- Microsoft Azure hosting and Application Insights (planned)
- OpenAPI / Swagger

## Product direction

Start with a reliable static QR generator, design customization, downloads and QR library. Add dynamic QR redirects only after the redirect domain, monitoring, backups, abuse controls and lifecycle policies are ready.

| [10 - Testing](10-testing/README.md) | Test levels and QR scan results |
| [11 - Product Research](11-product-research/README.md) | Competitor analysis, SWOT, personas, pricing, GTM, UI/UX, KPIs and risks |
