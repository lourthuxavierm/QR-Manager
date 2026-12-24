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

## Two-step verification
- Authenticator apps only (RFC 6238). Turned on under My account with the password and one code from the app.
- 10 recovery codes, shown once. Each replaces a code once. New ones can be made with the password and a code.
- Sign-in with a correct password answers with a challenge that lasts 5 minutes and is not a session. `POST /auth/login/two-step` finishes it.
- Wrong codes count toward the same lockout as wrong passwords. A password reset neither turns two-step verification off nor clears the lockout.
- The owner can require it for every member. Members without it can only set it up; the API refuses everything else with `TWO_STEP_REQUIRED`. API keys and redirects are not affected.

### Lost phone
1. The person signs in with a recovery code and uses "Move to another phone".
2. No recovery codes left: someone with "Manage users" and at least the same access resets it under Members. This works only for a member of a single organization, and never for the owner.
3. Everyone else needs support. Check the person's identity in a way that doesn't depend on their mailbox, record who approved it, then run as the database owner:

```sql
BEGIN;
UPDATE antony_qr.users SET mfa_enabled = FALSE WHERE record_id = :user_id;
DELETE FROM antony_qr.user_authenticators WHERE user_id = :user_id;
DELETE FROM antony_qr.user_recovery_codes WHERE user_id = :user_id;
UPDATE antony_qr.refresh_tokens SET revoked_at = now() WHERE user_id = :user_id AND revoked_at IS NULL;
COMMIT;
```

## Sign-in with Google
- The buttons show only when `GoogleSignIn__ClientId` and `GoogleSignIn__ClientSecret` are set.
- In Google Cloud, create an OAuth client of type "Web application" with the redirect URI `<App__WebBaseUrl>/api/v1/auth/google/callback`, once per environment. Scopes: `openid email profile`.
- A new person gives an organization name, or joins the organization of their invitation if the address matches.
- An existing account is linked after its password is entered once, or under My account.
- Google does not replace two-step verification.
- An account made with Google has no password. "Forgot your password?" sets one. It is needed before two-step verification can be turned on or Google can be unlinked.

**Status:** Built. Not built: other providers, security keys, and a list of active sessions.
