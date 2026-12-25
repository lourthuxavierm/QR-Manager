# Testing

- Unit and service tests: `backend/QrManager.Tests`. Services run on in-memory tables that apply the same tenant filter as the DbContext.
- `TenantIsolationTests` tries every operation with another organization's IDs. Extend it with every new endpoint.
- `Postgres/`: mapping and row-level security on a real database. Runs when `QRMANAGER_TEST_POSTGRES` is set; use the `qrmanager_app` role.
- Frontend: Vitest next to the code.
- [Browser tests](browser-tests.md): the whole product with Playwright, on every pull request.
- [QR scan tests](qr-scan-tests.md)
