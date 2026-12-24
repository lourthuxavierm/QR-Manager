# Authentication Flow

## Intended flow
1. User submits registration or sign-in details through the web application.
2. API validates input and authenticates against the configured identity system.
3. API issues a secure session/token according to the selected authentication design.
4. Frontend uses the session for subsequent authorized requests.
5. API resolves organization and branch memberships for each request.
6. Sign-out, expiry, recovery and credential changes invalidate or rotate relevant credentials.

```mermaid
sequenceDiagram
  participant User
  participant Web as Next.js
  participant API as .NET API
  participant ID as Identity Store
  User->>Web: Submit credentials
  Web->>API: HTTPS authentication request
  API->>ID: Validate credentials
  ID-->>API: Authentication result
  API-->>Web: Session response / secure cookie
  Web-->>User: Authenticated application
```

## Security requirements
- Use HTTPS.
- Prefer secure, HttpOnly and appropriate SameSite cookie settings when cookie-based sessions are selected.
- Apply CSRF protection where required by the chosen cookie architecture.
- Rate-limit login and recovery endpoints.
- Store password hashes using the selected identity framework's supported password hasher.
- Never log passwords, tokens or recovery secrets.
- Require authorization independently of successful authentication.

Exact token/cookie strategy is an implementation decision and must be recorded in an ADR before production.
