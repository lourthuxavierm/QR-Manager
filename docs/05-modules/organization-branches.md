# Organization and Branches Module

## Scope
Customer organizations, branches, memberships and organization/branch-scoped role assignments.

## Acceptance criteria
- Organization ownership is explicit.
- Branches belong to one organization.
- Membership and role changes are authorized and audited.
- Users cannot read or mutate another tenant's data by changing identifiers.
- Branch-level users are restricted to assigned branches.
- Test tenant isolation for list, detail, update, export and analytics endpoints.

The owner can require two-step verification for every member; see [authentication](authentication.md).

**Status:** Built.
