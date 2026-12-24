# API Management Module

## Scope
API keys, scopes, quotas, usage, rotation, revocation and developer documentation.

## Acceptance criteria
- API credentials are displayed only once at creation and stored as hashes.
- Keys support scopes, expiry, rotation and revocation.
- Quotas and rate limits are enforced server-side.
- Usage is attributable to the correct organization and key.
- API errors and OpenAPI contracts are documented.

## Usage log
The Usage tab shows requests per day, key and endpoint, and each request with its result and time ([ADR-0009](../10-decisions/ADR-0009-reminders-and-api-usage-log.md)). It stores the route template, never values or query strings. Entries are kept for 90 days.

**Status:** Built: scopes, expiry, expiry reminder, revocation, rate limit, usage log.
