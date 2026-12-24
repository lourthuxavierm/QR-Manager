# API Overview

The .NET 10 Web API is the application boundary for identity, organizations, QR assets, design settings, campaigns, analytics, billing and administration.

## API principles
- HTTPS only outside local development.
- Version public APIs, for example `/api/v1`.
- Use DTOs rather than exposing persistence entities.
- Validate all input server-side.
- Enforce tenant/branch authorization on every request.
- Return consistent error structures and correlation identifiers.
- Document request/response schemas in OpenAPI.
- Avoid returning internal exception details.
