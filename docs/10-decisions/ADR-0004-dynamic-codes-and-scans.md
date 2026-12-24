# ADR-0004: Dynamic codes and scan data

- **Status:** Accepted
- **Date:** 2026-12-24

## Decision

- Short links start with `https://qr.antonysoft.com/r/`. It is printed in every dynamic code and can't change later, so the API
  refuses to start outside Development without a public https address.
- The API serves short links at `/r/{code}` with a temporary redirect and `no-store`, so a change works on the next scan. A
  separate redirect service can be split off later without changing the links.
- **A lapsed plan never stops a printed code.** New dynamic codes are refused, and existing ones keep redirecting. Going over the
  monthly scan limit shows a notice.
- Destinations are checked when saved and again on every scan. Private addresses, other schemes and blocked websites are refused.
- Scans go through an in-memory queue, so analytics can't slow a redirect. A crash can lose scans that are not saved yet.
- A scan stores device, browser, system, country and referring site. It never stores the IP address or the full user agent.
- Individual scans are deleted after 366 days (`App__ScanRetentionDays`), which covers the longest report. Daily totals stay.
  Reports say so when a period starts before the kept scans.
- Logos are stored inside the design, up to 150 KB, so no file storage is needed yet.

## Open

- Legal review of the scan data and its retention under Indian privacy rules.
- Which CDN sets the country header. Without one, country stays unknown.
