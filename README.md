# Antony QR Manager

Create. Customize. Manage. Measure. A QR code platform for Indian businesses, by Antony Soft Technologies.

| | |
|---|---|
| Backend | .NET 10, ASP.NET Core, Clean Architecture, EF Core 10, PostgreSQL 16 |
| Frontend | Next.js, React 19, TypeScript, MUI, TanStack Query, Zustand |

## What works

| Phase | Scope | State |
|---|---|---|
| 1. MVP | Sign-up and sign-in, two-step verification, Google sign-in, static codes, design, PNG/SVG, library | Built |
| 2. Dynamic QR | Short links, destination history, pause, archive, safety review, schedules, passwords, visitor rules | Built |
| 3. Analytics | Scans, trends, devices, countries, CSV | Built |
| 4. Business management | Branches, members, roles, campaigns, templates, bulk | Built |
| 5. Monetization | Plans, limits, invoices, payments by hand or with Razorpay, reminder emails, API keys and usage log | Built; Razorpay not tried with a real account |
| 6. Enterprise | Custom domains, own branding, webhooks, extended audit log | Built; custom domains need hosting that issues certificates |

"Built" is not "ready to launch": see the [release plan](docs/09-project-planning/release-plan.md).

## Quick start

You need the .NET 10 SDK, Node.js 22 and PostgreSQL 16.

```bash
createdb qrmanager
cd backend
cp env.development.example env.development    # set the connection string, Jwt__Secret, Encryption__Key and DevAuth__Password
dotnet run --project QrManager.API --launch-profile http

cd ../frontend
npm ci
npm run dev
```

Open http://localhost:3000 and sign in as `admin@qrmanager.local` with your `DevAuth__Password`.

More: [local setup](docs/07-development/local-setup.md), [contributor guide](AGENTS.md), [documentation](docs/README.md),
[decisions](docs/10-decisions/README.md).
