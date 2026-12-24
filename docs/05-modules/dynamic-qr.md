# Dynamic QR Module

## Scope
Short URL identifiers, redirect resolution, destination editing/history and activate/pause/archive lifecycle.

## Rules
On the "Rules" tab of a code ([ADR-0010](../10-decisions/ADR-0010-code-rules.md)):
- **Schedule:** when the code opens its link. Outside it visitors see a notice or go to a fallback link.
- **Password:** asked before the link opens, with an optional public hint.
- **Visitor rules:** another link by device, operating system, country, language, weekday or time. The first match wins.
- **Test:** shows what a given visitor gets, decided by the same code as a real scan.

Changing them needs `qr.update` and a plan with `code_rules`. They keep working after a plan ends, and can then only be removed or switched
off. Blocked and archived codes can't be changed.

## Acceptance criteria
- Dynamic identifiers are unique and non-guessable enough for the threat model.
- Redirect destinations are validated; unsafe schemes are rejected.
- Destination edits preserve history and create audit events.
- Paused/archived codes do not silently redirect.
- Redirect operations are monitored and resilient.
- A destination behind a password or outside its schedule is never revealed, also when the database fails.
- Bad rule data never breaks a redirect.
- Subscription cancellation/failure behavior is clearly communicated with notice and grace-period policy.

**Release gate:** Do not launch until redirect domain, HTTPS, monitoring, backup/restore, abuse handling and lifecycle policy are ready.

- Codes made with a custom domain keep it for life and also work on our own domain ([domains and branding](domains-and-branding.md)).

**Status:** Built, including rules; the release gate above is still open.
