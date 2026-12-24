# Testing Strategy

## Test levels
- Unit: domain rules, validators, QR content and status transitions.
- Integration: API/database behavior, migrations, authorization and storage.
- End-to-end: registration, QR creation, preview/download, destination update and user journeys.
- Security: tenant isolation, IDOR, unsafe redirects, upload validation, rate limits.
- Performance: generation, redirect latency and scan-event throughput.
- Compatibility: common browsers, mobile scanners and printed QR sizes.

## Release quality gates
- Build succeeds.
- Automated tests pass.
- Migrations apply from empty and previous supported schema.
- No unresolved critical/high security findings.
- Tenant isolation tests pass.
- QR exports scan successfully in a documented device matrix.
- Rollback and backup restore are tested for production releases.
