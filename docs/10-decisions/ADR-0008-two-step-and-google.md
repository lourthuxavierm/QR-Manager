# ADR-0008: Two-step verification and sign-in with Google

- **Status:** Accepted; the points under "For the owner to confirm" are open
- **Date:** 2026-12-24

## Context

An account can belong to several organizations, so its protection is the person's own and not one organization's. Passwords alone are weak protection for codes that are already printed.

## Decision

**One place starts sessions.** `SessionService.SignInAsync` checks for the second step. Password, Google, invitation and sign-up all go through it.

**Two-step verification**
- TOTP with SHA-1, 6 digits and 30 seconds, because every app supports it. One step early or late is accepted. The last used time step is stored, so a code works once.
- Secrets are encrypted with `Encryption__Key`, bound to the person. Recovery codes hold about 79 random bits, so SHA-256 is enough for their hashes.
- All checks of one person run under one database lock, and rows are read after it is taken.
- The first step answers with a challenge: 5 minutes, single use, 5 attempts. Only a finished sign-in clears the count of failures. Otherwise a known password, or a mailbox that can reset it, would give unlimited guesses.
- Turning it on ends every other session. Switching organization now needs a live refresh token, because an access token outlives a revoked session by up to 15 minutes.
- A person who must set it up has no permissions in that organization. `AccessService` decides this on every request.
- The owner needs it for themselves first, can't turn it off while it is required, and can hand ownership only to someone who has it. So a required organization always has an owner who can get in.

**Google**
- OpenID Connect authorization code flow with PKCE, state and nonce, done by the API. State, nonce and verifier are one-way values of a random token in an HttpOnly, SameSite=Lax cookie, so an answer works only in the browser that asked.
- The ID token's signature, issuer, audience, lifetime and nonce are checked against Google's published keys. Only RS256 is accepted.
- Accounts are matched by Google's subject. An equal email address never opens or links an existing account: the password is needed once, and the code too when two-step verification is on.
- The callback stores the answer and redirects to a page. That page finishes the sign-in with a POST, so no token is ever in a URL.
- `user_external_logins` has a provider column, so another provider needs a new `IExternalIdentityProvider` and routes, not a new table.

## Alternatives

- **Codes by SMS or email:** weaker, and email already resets the password.
- **Linking by verified email:** convenient, but whoever controls the address at Google later would get the account.
- **Google's browser library:** loads third-party script on the sign-in page.

## For the owner to confirm

1. **Resetting a member's lost second step.** Allowed for people with "Manage users" who have at least the member's access, and only if the member belongs to no other organization. Never for the owner or platform administrators. Others go through support, which runs a documented script. Allowing more would let one organization weaken an account that another depends on.
2. **Google-only accounts must set a password** before they turn on two-step verification or unlink Google.
3. **A person can't turn it off** while any of their organizations requires it.
4. **Platform administrators** must use it: without it they only get the setup screen, and they can't turn it off. `App__RequireAdminTwoStep=false` switches this off in Development only.

## Consequences

- Losing or changing `Encryption__Key` makes every authenticator unusable. People then need recovery codes. Back the key up.
- The tables hold no organization data and have no row-level security, like `users` and `refresh_tokens`.
- An access token of a session that was ended still works for up to 15 minutes.
