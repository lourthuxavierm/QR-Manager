# Environment Configuration

## Environments
| Environment | Purpose | Data |
|---|---|---|
| Local | Individual development | Synthetic data |
| Development | Shared integration | Synthetic/test data |
| Staging | Release validation | Sanitized test data |
| Production | Customer workloads | Live customer data |

## Rules
- Separate credentials and storage per environment.
- Do not copy production personal data into development.
- Validate required settings at startup.
- Keep `.env.local`, secrets and certificates out of Git.
- Custom-domain settings are listed in [custom domains](custom-domains.md).
- Maintain `.env.example` with names and safe placeholders only.
- Rotate credentials after suspected exposure.
- Document configuration changes and ownership.
