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
- Browser tests of the whole product on every pull request.
- Two-step verification with authenticator apps and recovery codes. An owner can require it for every member.
- Sign-in and sign-up with Google.
- Schedules, passwords and visitor rules for dynamic codes, with a test box.
- Online payment of invoices with Razorpay. Off until its keys are set.
- Reminder emails for plans, invoices, monthly scans and API keys. API usage log, kept for 90 days.
- Custom short-link domains with DNS verification, and an organization's own branding on public pages and in the sidebar.
- Webhooks with signed requests, retries and delivery history.
- Platform > Customers: every organization with its plan. Assign any paid plan, also Enterprise, at an agreed price until an agreed day. The customer gets the invoice by email.
- Audit log: filters by person and date, detail view, addresses, export, and security events for owners.

### Changed
- Reminders for a plan with an agreed end say "Contact us", because the Billing page can't renew it.
- A full refund takes back the time it paid for. The plan ends when no other payment covers it.
- Platform administrators must use two-step verification.
- Daily maintenance runs at start and at 04:00 UTC. Switching organization needs a live session.
- Short links on a host that is not ours or a connected domain answer 404.
- New setting `Encryption__Key` is needed for two-step verification and webhooks.
- Production short links use `https://qr.antonysoft.com/r`. Outside Development the API needs a public https short-link address to start.
- Individual scans are deleted after 366 days; daily totals stay. Reports show from which day device and country details are available.
- The database script moved to `backend/database/schema/0001_initial_schema.sql`. Statuses are `varchar` with checks
  instead of PostgreSQL enums; `qr_codes.campaign_id` is gone because `campaign_qr_codes` holds the link.

### Fixed
- Reloading a page twice quickly no longer signs people out on all their devices. A replaced session token works for 30 more seconds.
- The original script stopped with an error: `qr_designs` referenced a key that `qr_code_assets` did not have.
- Invitations of an organization whose name has a line break are sent. Sign-in requests never print a password in a log.
- Messages no longer cover the buttons at the bottom of a form.
- Joining with an invitation no longer asks for the used invitation again.
