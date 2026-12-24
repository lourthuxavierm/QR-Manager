# Database Conventions

- PostgreSQL 16 is the target database.
- Use `bigint` identity keys named `record_id` ([ADR-0002](../10-decisions/ADR-0002-billing360-conventions.md)).
- Store statuses as uppercase `varchar` with a check constraint.
- Use explicit foreign keys, unique constraints and check constraints for domain invariants.
- Use UTC timestamps for persisted event times; convert for display at the client boundary.
- Add `org_id`, with row-level security, to tenant-owned records where appropriate and enforce tenant scoping in repository/query patterns.
- Index foreign keys and measured high-frequency filters.
- Avoid storing raw API keys, passwords, payment credentials or unnecessary personal data.
- Keep schema changes in reviewed, ordered migrations.
- Test migrations from an empty database and from the previous release version.
- Define backup, restore, retention and archival procedures before production.
