# Azure Deployment

## Proposed Azure responsibilities
- Host the Next.js application.
- Host the .NET API.
- Host the redirect endpoint independently when dynamic QR launches.
- Use managed PostgreSQL hosting or an approved PostgreSQL 16 deployment.
- Store generated assets in Azure Blob Storage.
- Use Application Insights for telemetry and alerting.
- Use managed identity or secure workload identity where supported.

## Deployment stages
1. Local development.
2. Shared development/integration.
3. Staging with production-like configuration.
4. Production with monitoring, backups and rollback.

## Decisions still required
Select Azure services, region, networking, database hosting, secrets management, custom domains, backup policy, cost budget and deployment strategy. This document does not assert that any Azure resource has been created.
