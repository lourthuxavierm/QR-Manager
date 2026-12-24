# Coding Standards

## General
- Prefer readable, small and cohesive modules.
- Use consistent naming and formatting; enforce with EditorConfig and automated formatters.
- Keep business rules out of UI components and HTTP controllers.
- Validate inputs at trust boundaries.
- Use structured logging with correlation/trace identifiers.
- Avoid logging secrets or unnecessary personal data.
- Document non-obvious decisions and public contracts.

## Frontend
- TypeScript strictness should remain enabled.
- Keep API access in a shared typed client layer.
- Handle loading, empty, validation, authorization and server-error states.
- Meet keyboard and contrast accessibility expectations.

## Backend
- Separate API, application/domain and infrastructure responsibilities.
- Use async I/O and cancellation tokens.
- Use DTOs and explicit validation.
- Enforce authorization at application/service boundaries.
- Use EF Core migrations for schema evolution.
