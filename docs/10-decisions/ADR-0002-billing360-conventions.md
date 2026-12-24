# ADR-0002: Follow Billing360's structure and conventions

- **Status:** Accepted
- **Date:** 2026-12-24
- **Replaces:** the `apps/`, `services/`, `src/Modules` layout proposed in ADR-0001

## Decision

- `backend/` with Domain, Application, Infrastructure, API and Tests; `frontend/` with Next.js, MUI and feature folders.
- Keys are `bigint` columns named `record_id`; the tenant is `org_id`; statuses are uppercase `varchar` with a check. The
  earlier documents suggested UUID keys and the first script used PostgreSQL enums.
- Sign-up verifies the email before the account exists.
- One system role, `super_admin`. Organizations create every other role. The six-role matrix in the requirements is a
  suggestion for customers, not seeded data.
- One owner per organization. Ownership is transferred, never shared.

## Differences from Billing360

- Application has no EF Core reference. Its `*SafeAsync` helpers read `IAsyncEnumerable`, so services can be tested without packages.
- The frontend is Next.js only. There is no Vite app to migrate from.
- A role can be limited to one branch.
