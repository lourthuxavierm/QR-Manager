# Antony QR Manager: contributor guide

Multi-tenant SaaS for static and dynamic QR codes, owned by Antony Soft Technologies. It follows Billing360's
architecture and conventions; differences are recorded in `docs/10-decisions`.

## Non-negotiable rules

1. **Attribution.** Nothing in the repo or on GitHub names a coding tool or assistant: commits, trailers, pull requests,
   code, comments, docs.
2. **Tenant isolation.** Every tenant query filters by `org_id` from `ICurrentUserService`, never from a request. Records
   with a branch also go through `AccessContext`. Another organization's record is a 404.
3. **Layering.** API → Application → Domain, and Infrastructure → Application → Domain. Application has no EF Core
   reference; only Infrastructure touches the DbContext.
4. **Migrations.** New migration only; never edit an applied one or its SQL script.
5. **Secrets.** Never commit `backend/env.development` or real values.
6. **Printed codes keep working.** No plan, billing or design change may break a code that is already printed.

## Layout

| Path | Holds |
|---|---|
| `backend/QrManager.Domain` | Entities, enums. No references |
| `backend/QrManager.Application` | Services, DTOs, interfaces |
| `backend/QrManager.Infrastructure` | DbContext, mappings, migrations, workers, mail, tokens, QR encoder |
| `backend/QrManager.API` | Controllers, authentication, error handler, startup |
| `backend/QrManager.Tests` | xUnit; `Postgres/` needs a real database |
| `backend/database` | `schema/` (migration SQL), `roles/`, `validation/` |
| `frontend/src/app` | Next.js routes: metadata and one feature page each |
| `frontend/src/features/<feature>` | `api`, `components`, `pages` |
| `frontend/e2e` | Browser tests with Playwright |
| `frontend/src/shared`, `core`, `layouts`, `theme` | Shared components, session and API client, shell, theme |

## Code rules

- Domain: private constructor, static factory, private setters, changes through methods. Guards throw `ArgumentException`
  or `InvalidOperationException`, which become 400.
- Services throw `AppException` (400), `NotFoundException` (404), `ConflictException` (409), `ForbiddenException` or
  `PlanLimitException` (403), `SignInException` (401).
- Queries use `IRepository<T>.Query()` with the `*SafeAsync` helpers. One query at a time per request.
- Several saves that belong together run in `IUnitOfWork.InTransactionAsync`, with a lock key when a limit is checked.
- `ITenantScope.EnterPlatform()` is only for sign-in, redirects, jobs and platform administration.
- Every change a person makes writes an audit row. Never pass secrets to it.
- Routes `/api/v1/<resource>`, responses `ApiResponse<T>`, a permission on every endpoint.
- `QrRenderer.cs` and `qrRenderer.ts` draw the same SVG: change both, then repeat `docs/10-testing/qr-scan-tests.md`.

## Commands

```bash
# backend/
dotnet build QrManager.slnx
dotnet test QrManager.slnx
dotnet run --project QrManager.API --launch-profile http   # http://localhost:5280, /scalar in Development
dotnet ef database update --project QrManager.Infrastructure --startup-project QrManager.API
# frontend/
npm run dev            # http://localhost:3000
npm run quality:core   # typecheck, lint, tests, build
npm run test:e2e       # browser tests, see docs/10-testing/browser-tests.md
```

## Adding a migration

1. Add `backend/database/schema/000N_<name>.sql`. A new table with `org_id` gets row-level security in the same script.
2. Add a class in `Data/Migrations` like `InitialSchema`, with a newer timestamp.
3. Map the table in `TableMappings`, and extend `backend/database/validation` when there is a new rule.
4. `PostgresTests.Every_mapped_table_can_be_read` fails in CI if the model and the database differ.
