# Bulk Generation Module

## Scope
CSV import, validation, batch generation and export packaging.

## Acceptance criteria
- Validate headers, row limits, data formats and destination URLs before processing.
- Provide row-level validation results.
- Make jobs observable with status and failure details.
- Prevent duplicate submissions from creating duplicate jobs.
- Enforce plan entitlements and tenant authorization.
- Scan uploaded files and enforce size/type limits.

**Status:** Built, up to 500 rows per file. Not built: a check against submitting the same file twice.
