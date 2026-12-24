# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/).

## [Unreleased]

### Added
- .NET 10 backend in Billing360's Clean Architecture and a Next.js frontend with its theme and app shell.
- Phase 1: sign-up with email confirmation, sessions, organizations, roles, static QR codes, design, library, PNG and SVG.
- Phase 2: dynamic codes, short-link redirects, destination history, pause and archive, safety reviews, blocked websites.
- Phase 3: scan events, daily totals, reports and CSV export.
- Phase 4: branches, members, custom roles, campaigns, templates, bulk generation.
- Phase 5: plans, limits, invoices, manual payment confirmation, API keys.
- CI for backend, frontend and secrets.

### Changed
- Production short links use `https://qr.antonysoft.com/r`. Outside Development the API needs a public https short-link address to start.
- Individual scans are deleted after 366 days; daily totals stay. Reports show from which day device and country details are available.
- The database script moved to `backend/database/schema/0001_initial_schema.sql`. Statuses are `varchar` with checks
  instead of PostgreSQL enums; `qr_codes.campaign_id` is gone because `campaign_qr_codes` holds the link.

### Fixed
- The original script stopped with an error: `qr_designs` referenced a key that `qr_code_assets` did not have.
