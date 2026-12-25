# Browser tests

Playwright tests of the whole product: the production web build, the real API and PostgreSQL. They are in `frontend/e2e`
and run on every pull request that changes the backend or the frontend (`browser-tests.yml`).

## What they cover

| File | Checks |
|---|---|
| `auth.spec.ts` | Sign-up by email link, protected pages, session after a reload, sign-out, wrong password, password reset, two-step verification |
| `qr-codes.spec.ts` | Downloaded images are decoded and opened, destination change after printing, pause, scan count, password, visitor rule, bulk CSV |
| `organization.spec.ts` | Invitation and role limits, another organization's code, audit log |
| `billing.spec.ts` | Plan limits, invoice, confirmed payment, Enterprise at an agreed price, platform pages closed to customers |
| `integrations.spec.ts` | API key rights and usage log, webhook delivery record |
| `pages.spec.ts` | Every page on a computer and a phone: no console error, no sideways scrolling |

**Not covered:** Razorpay, Google, custom domains, branding and other Enterprise features, email delivery through a real
server, Safari and Firefox, and printed codes on real phones.

## Run them on your computer

You need PostgreSQL 16 with an empty database only for these tests. In `frontend/`:

```bash
npx playwright install chromium   # once
npm run e2e:build                 # after each change of the web app
E2E_DATABASE="Host=localhost;Port=5432;Database=qrmanager_e2e;Username=postgres;Password=..." E2E_MIGRATE=true npm run test:e2e
```

In PowerShell set the two variables first: `$env:E2E_DATABASE = "..."; $env:E2E_MIGRATE = "true"; npm run test:e2e`.

- The tests start their own servers on ports 3100 (web), 5380 (API), 2625 and 8125 (mail and a pretend website). Your development
  servers and data are not touched. The database can be used again: every test makes its own organization.
- With the `postgres` user row-level security is not tested. GitHub runs the API as `qrmanager_app`.
- After a failure `npx playwright show-report` shows screenshots and each step. `E2E_API_LOG=1` prints the API log.
- `E2E_BROWSER_PATH` uses a browser that is already installed.

## Writing a test

- `newOwner('BUSINESS')` signs up an organization with a paid plan and returns its page. `visitor()` is a person who scans.
- Do in the browser what the test is about, and prepare the rest with `api`.
- Find elements by label, role or text, as a person does. Wait for what appears, never for a time.
- A test fails when a page logs an error. Set `allowConsoleErrors` only where a request must be refused.
- Sign-in is limited to 20 a minute, also here, so a run pauses now and then.
