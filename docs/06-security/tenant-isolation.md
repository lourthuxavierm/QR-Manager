# Tenant Isolation

## Security objective
One organization must never access another organization's users, branches, QR codes, destinations, files, campaigns, scans, subscriptions or reports.

## Mandatory controls
- Resolve tenant membership from authenticated server-side context.
- Do not trust `OrganizationId` or `BranchId` sent by the browser without authorization checks.
- Scope every query and mutation by authorized tenant context.
- Validate parent-child relationships on create/update.
- Protect exports, blob downloads, background jobs and analytics as well as ordinary API reads.
- Audit privileged cross-tenant support access.

## Test matrix
Attempt cross-tenant access using altered IDs for list, detail, update, delete, download, destination edit, campaign, analytics and bulk-job endpoints. Expected result: access denied or safely concealed, with no data leakage.
