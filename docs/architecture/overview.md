# Architecture Overview

## Logical components

- **Next.js web app:** QR generator, dashboard, organization settings and reports.
- **.NET 10 API:** authentication, business rules, QR records, billing and administration.
- **QR generation service:** encodes payloads, composes logos/designs and exports files.
- **Redirect service:** resolves dynamic short identifiers, checks status and redirects safely.
- **PostgreSQL 16:** identity, tenant, QR metadata, destinations, subscriptions and scan events.
- **Azure Blob Storage:** generated images, exports and uploaded assets.
- **Analytics pipeline:** ingests, filters, aggregates and reports scan events.

Keep the redirect path lightweight and independently scalable. Define a consistency window
for destination edits and pause actions. Record eligible events through a resilient pipeline.
