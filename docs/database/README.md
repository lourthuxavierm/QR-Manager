# Database

PostgreSQL 16 is the target database. Use snake_case names, UTC `TIMESTAMPTZ` values and
explicit organization ownership for tenant data.

The schema is `backend/database/schema/0001_initial_schema.sql`, applied by an EF migration. Keys are `bigint`
`record_id` columns. See [ADR-0003](../10-decisions/ADR-0003-sql-migrations-and-row-level-security.md).
