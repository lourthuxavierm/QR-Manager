# Authentication Module

## Scope
Registration, sign-in, sign-out, account recovery and optional MFA capabilities.

## Acceptance criteria
- Validate email/identity inputs and password policy.
- Prevent user enumeration in recovery responses.
- Rate-limit authentication and recovery operations.
- Secure session/token issuance, rotation, expiry and revocation.
- Audit security-sensitive account events.
- Test invalid credentials, lockout/rate limits, recovery and authorization boundaries.

**Status:** Built. Not built: two-step verification and external sign-in.
