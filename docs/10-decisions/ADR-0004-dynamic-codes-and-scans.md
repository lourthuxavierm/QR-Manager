# ADR-0004: Dynamic codes and scan data

- **Status:** Accepted, except the open points
- **Date:** 2026-12-24

## Decision

- The API serves short links at `/r/{code}` with a temporary redirect and `no-store`, so a change works on the next scan. A
  separate redirect service can be split off later without changing the links.
- **A lapsed plan never stops a printed code.** New dynamic codes are refused, and existing ones keep redirecting. Going over the
  monthly scan limit shows a notice.
- Destinations are checked when saved and again on every scan. Private addresses, other schemes and blocked websites are refused.
- Scans go through an in-memory queue, so analytics can't slow a redirect. A crash can lose scans that are not saved yet.
- A scan stores device, browser, system, country and referring site. It never stores the IP address or the full user agent.
- Logos are stored inside the design, up to 150 KB, so no file storage is needed yet.

## Open

- The short-link domain. It is printed in every dynamic code and can't change later.
- How long to keep individual scans (`App__ScanRetentionDays`, now unlimited), with legal review of Indian privacy rules.
- Which CDN sets the country header. Without one, country stays unknown.
