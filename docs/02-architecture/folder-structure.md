# Repository structure

```text
QR-Manager/
├── backend/
│   ├── QrManager.Domain/          # Entities, enums
│   ├── QrManager.Application/     # Services, DTOs, interfaces
│   ├── QrManager.Infrastructure/  # EF Core, migrations, workers, mail, tokens, QR encoder
│   ├── QrManager.API/             # Controllers, authentication, startup, /r/{code} redirects
│   ├── QrManager.Tests/           # xUnit
│   └── database/                  # schema (migration SQL), roles, validation
├── frontend/
│   └── src/                       # app (routes), features, shared, core, layouts, providers, theme
├── docs/
└── .github/workflows/             # backend-ci, frontend-quality, secret-scan
```

References go API → Application → Domain and Infrastructure → Application → Domain. See [AGENTS.md](../../AGENTS.md) for the code rules.
