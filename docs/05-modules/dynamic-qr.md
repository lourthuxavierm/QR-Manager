# Dynamic QR Module

## Scope
Short URL identifiers, redirect resolution, destination editing/history and activate/pause/archive lifecycle.

## Acceptance criteria
- Dynamic identifiers are unique and non-guessable enough for the threat model.
- Redirect destinations are validated; unsafe schemes are rejected.
- Destination edits preserve history and create audit events.
- Paused/archived codes do not silently redirect.
- Redirect operations are monitored and resilient.
- Subscription cancellation/failure behavior is clearly communicated with notice and grace-period policy.

**Release gate:** Do not launch until redirect domain, HTTPS, monitoring, backup/restore, abuse handling and lifecycle policy are ready.

- Codes made with a custom domain keep it for life and also work on our own domain ([domains and branding](domains-and-branding.md)).

**Status:** Built; the release gate above is still open. Not built: rules, schedules and passwords (tables exist).
