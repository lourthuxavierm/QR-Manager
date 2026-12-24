# ADR-0003: SQL migrations and row-level security

- **Status:** Accepted
- **Date:** 2026-12-24

## Decision

- EF migrations run reviewed SQL from `backend/database/schema`. EF can't describe partitions, policies, partial indexes and
  functions, and a generated migration would hide them. There is no model snapshot, so `dotnet ef migrations add` is not used.
- The API connects as `qrmanager_app`, which owns nothing and can't bypass policies. Migrations run as the owner.
- Tenant isolation has two layers: the EF query filter and a PostgreSQL policy. `TenantConnectionInterceptor` sets
  `app.current_org_id` whenever EF opens a connection.
- Code that must cross tenants sets `app.platform_scope` through `ITenantScope.EnterPlatform()`.

## Consequences

- A forgotten filter returns nothing instead of another customer's data.
- The policy trusts the API to use the platform scope correctly. It does not protect against someone with the API's database password.
- Every opened connection costs one extra short query. Measure it under load; caching redirect lookups would remove most of it.
- A test reads every mapped table to replace EF's snapshot check.
