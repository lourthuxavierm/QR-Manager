# Security Guidelines

- Enforce HTTPS for application and redirect domains.
- Apply organization/branch authorization on every API operation.
- Hash API keys; support scopes, rotation, expiry and revocation.
- Rate-limit login, generation, API and redirect abuse patterns.
- Validate destination URLs and block or review malicious destinations.
- Prevent open-redirect abuse and unsafe URL schemes.
- Scan uploaded logos and restrict file type, size and dimensions.
- Maintain audit records for destination edits, ownership and admin actions.
- Encrypt data in transit and at rest where supported.
- Test authorization boundaries, tenant isolation and backup restoration.
- Keep secrets in a managed secret store, not in Git.
