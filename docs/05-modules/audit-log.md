# Audit Log Module

## Scope
Who changed what in an organization, and the security events of its members.

| | Every plan | `advanced_audit` |
|---|---|---|
| List, action group, record, details with old and new values | Yes | Yes |
| CSV of the rows on the page | Yes | Yes |
| Person and date filters, address, browser, request ID | | Yes |
| CSV of all matching rows, 10,000 at most | | Yes |
| Security events | | Owner only |

`audit.view` opens the page. The extended parts also need a role that covers every branch.

## Security events

Signed in, wrong password, account locked, password changed, password reset, all sessions ended after an old session was used again, API key refused.
Signing out and refreshing a session are not recorded.

An event of a person who belongs to several organizations is shown without address and browser, because it can't be tied to one of them.

## Acceptance criteria
- The application can add audit rows, but not change or delete them.
- Secrets are never recorded.
- An owner learns nothing about a member's other organizations.
- Exports can't run formulas in a spreadsheet, and are audited.

**Status:** Built. Decisions: [ADR-0012](../10-decisions/ADR-0012-webhooks-and-extended-audit-log.md).
