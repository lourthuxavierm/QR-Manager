# Contributing

Read [AGENTS.md](AGENTS.md) for the rules and [local setup](docs/07-development/local-setup.md) to run the project.

- Branch from `main` as `<type>/<short-description>`: `feat/`, `fix/`, `docs/`, `chore/`, `test/`, `refactor/`.
- Use Conventional Commits: `feat(campaigns): add archive action`. One logical change per commit.
- Before a pull request run `dotnet test QrManager.slnx` in `backend/` and `npm run quality:core` in `frontend/`.
- Fill in the pull request template and add a line to [CHANGELOG.md](CHANGELOG.md).
- Report a vulnerability as described in [SECURITY.md](SECURITY.md), not in a public issue.
