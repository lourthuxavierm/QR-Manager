# Functional Requirements

| ID | Requirement | Initial priority | Status |
|---|---|---:|---|
| FR-001 | Users can register, sign in and recover access securely. | P0 | Built |
| FR-002 | Users can create and manage organizations. | P1 | Built |
| FR-003 | Organizations can manage multiple branches. | P1 | Built |
| FR-004 | Users can generate static QR codes. | P0 | Built |
| FR-005 | Authorized users can generate dynamic QR codes. | P1 | Built |
| FR-006 | Users can customize colors, logos, patterns and frames. | P0 | Built |
| FR-007 | Authorized users can update dynamic destinations. | P1 | Built |
| FR-008 | Users can preview and download supported formats. | P0 | Built |
| FR-009 | The system records eligible dynamic scan events. | P2 | Built |
| FR-010 | Users can generate QR codes from validated CSV uploads. | P2 | Built |
| FR-011 | Users can group QR codes into campaigns. | P2 | Built |
| FR-012 | Organization and branch permissions are enforced. | P0 | Built |
| FR-013 | Plans and usage entitlements are enforced. | P3 | Built; Razorpay not tried with a real account |
| FR-014 | Dynamic codes support activate, pause and archive lifecycle states. | P1 | Built |
| FR-015 | Important administrative and destination changes are audited. | P1 | Built |

## Acceptance principles
- Validate user input on both client and server.
- Return consistent validation errors.
- Enforce authorization on every protected operation.
- Record audit events for sensitive changes.
- Provide automated tests for success, validation, authorization and failure paths.
- Do not mark a requirement complete until its acceptance tests pass.
