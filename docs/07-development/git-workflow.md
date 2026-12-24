# Git Workflow

## Branch naming
- `main`: protected integration/release branch.
- `feature/<short-name>`: new functionality.
- `fix/<short-name>`: bug fixes.
- `hotfix/<short-name>`: urgent production corrections.
- `docs/<short-name>`: documentation-only changes.

## Suggested workflow

```powershell
git switch main
git pull
git switch -c feature/static-qr-generator

# Make changes and run tests
git status
git add .
git commit -m "feat(qr): add static QR generation"
git push -u origin feature/static-qr-generator
```

Open a pull request, obtain review, pass CI and merge according to repository protection rules.

## Commit prefixes
`feat`, `fix`, `docs`, `test`, `refactor`, `build`, `ci`, `chore`.

Never commit secrets, generated credentials, local database dumps or production data.
