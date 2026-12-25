# ADR-0006: Sessions

- **Status:** Accepted
- **Date:** 2026-12-24

## Decision

- Access tokens last 15 minutes and live in browser memory. They hold the user and organization, not permissions.
- Refresh tokens last 7 days in an HttpOnly, Secure, SameSite=Strict cookie, are replaced on every use and stored as hashes.
- A replaced token still works for 30 seconds, because the answer with the new one can get lost when a page is reloaded or the
  connection drops. The new token takes over from the newest one, so a session never has two that work. After 30 seconds, using a
  replaced token ends all sessions of that person. A token of a session that was signed out never works again.
  The price: someone who copies a token can use it in those 30 seconds. They are found out when the real browser renews its
  session, usually within 15 minutes, because its token no longer works.
- Permissions are read from the database on every request, so a removed role or suspended member loses access at once.
- Five wrong passwords lock an account for 15 minutes, and sign-in is limited per address.
- API keys use the `X-Api-Key` header, are stored as hashes, expire within a year and can't manage members, billing or keys.

## Not built

A list of active sessions. Two-step verification and sign-in with Google are in [ADR-0008](ADR-0008-two-step-and-google.md).
