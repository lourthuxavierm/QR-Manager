## Summary

<!-- What changes and why, in two or three sentences. Link the issue. -->

**Type:** <!-- feature / fix / schema change / refactor / docs / chore -->

## API and database

<!-- New or changed endpoints and migrations. "None" if none. -->

## Checklist

- [ ] Tenant data filtered by organization, and by branch where the record has one
- [ ] New tenant endpoint: a case in `TenantIsolationTests`
- [ ] No business logic in controllers; no `DbContext` outside Infrastructure
- [ ] New migration only; no applied migration or schema script edited
- [ ] New table with `org_id` has row-level security
- [ ] Tests added or updated; backend CI and `npm run quality:core` pass
- [ ] Docs and `CHANGELOG.md` updated
- [ ] No secrets or real customer data

## Deployment notes

<!-- Config changes, manual steps, backup needed. "None" if none. -->
