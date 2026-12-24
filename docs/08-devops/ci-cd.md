# CI/CD

## Proposed GitHub Actions pipeline
1. Checkout source.
2. Install Node.js and .NET 10 SDK.
3. Restore dependencies.
4. Run frontend lint, typecheck and build when the web app exists.
5. Run backend build and tests when solution/projects exist.
6. Validate SQL/migration scripts.
7. Run security and dependency checks.
8. Publish build artifacts.
9. Deploy to staging after required approvals.
10. Run smoke tests before production promotion.

## Branch protections
Require pull requests, passing CI and review for `main`. Store deployment credentials as protected GitHub/Azure secrets or use federated identity; never store secrets in repository files.

The pipeline is a target plan. Mark individual stages implemented only after workflow files execute successfully.
