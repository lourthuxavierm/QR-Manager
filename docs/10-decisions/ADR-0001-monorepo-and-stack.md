# ADR-0001: Monorepo and Baseline Technology Stack

- **Status:** Accepted; the directory layout is replaced by [ADR-0002](ADR-0002-billing360-conventions.md)
- **Date:** 2026-12-16

## Context
Antony QR Manager needs a web application, backend API, database assets, documentation, tests and deployment configuration that can be developed together.

## Decision
Use a monorepo with Next.js/React/TypeScript, ASP.NET Core/.NET 10, PostgreSQL 16, Entity Framework Core and Azure as the proposed hosting platform.

## Consequences
- Shared versioning and coordinated changes are easier.
- CI must selectively build/test affected components.
- Module boundaries and dependency rules must be enforced to prevent a monolith from becoming tightly coupled.
- Hosting topology and individual service boundaries remain subject to later ADRs.
