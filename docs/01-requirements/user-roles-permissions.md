# User Roles and Permissions

> **As built:** one system role, Super Admin, plus roles each organization creates, optionally limited to a branch. The matrix below is guidance for those roles, not seeded data. See [ADR-0002](../10-decisions/ADR-0002-billing360-conventions.md).

## Proposed roles
The case study requires organization/branch roles and administration but does not prescribe a final role matrix. The following is a starting proposal for product review.

| Role | Intended scope | Proposed capabilities |
|---|---|---|
| Platform Administrator | Entire platform | Platform configuration, abuse review, support and audit access |
| Organization Owner | One organization | Organization settings, branches, members, billing and all organization QR assets |
| Organization Admin | One organization | Manage members, branches and QR assets; billing access only if granted |
| Branch Manager | Assigned branch | Manage branch QR assets, campaigns and branch-level reports |
| Contributor | Assigned organization/branch | Create and update permitted QR assets |
| Viewer | Assigned organization/branch | Read permitted QR assets and reports |

## Authorization rules
- A role assignment must be scoped to an organization and optionally a branch.
- The API derives tenant scope from the authenticated identity and membership, not from a trusted browser-supplied tenant ID.
- Deny by default.
- Check authorization on reads, writes, exports, downloads and analytics.
- Platform support access must be explicit, limited and audited.

This matrix is proposed and must be approved before implementation.
