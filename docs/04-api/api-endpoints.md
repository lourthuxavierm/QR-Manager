# API endpoints

From the controllers. Request and response fields: `/scalar` on a Development API.

| Method | Route | Needs |
|---|---|---|
| POST | `/api/v1/auth/signup` | Public |
| POST | `/api/v1/auth/signup/confirm` | Public |
| POST | `/api/v1/auth/login` | Public |
| POST | `/api/v1/auth/refresh` | Public |
| POST | `/api/v1/auth/logout` | Public |
| POST | `/api/v1/auth/forgot-password` | Public |
| POST | `/api/v1/auth/reset-password` | Public |
| POST | `/api/v1/auth/invitations/preview` | Public |
| POST | `/api/v1/auth/invitations/accept` | Public |
| GET | `/api/v1/auth/me` | Signed-in member |
| PUT | `/api/v1/auth/me` | Signed-in member |
| POST | `/api/v1/auth/switch-organization` | Signed-in member |
| POST | `/api/v1/auth/change-password` | Signed-in member |
| GET | `/api/v1/billing/plans` | `billing.view` |
| GET | `/api/v1/billing/subscription` | `billing.view` |
| GET | `/api/v1/billing/invoices` | `billing.view` |
| POST | `/api/v1/billing/checkout` | `billing.manage` |
| POST | `/api/v1/billing/invoices/{id}/void` | `billing.manage` |
| POST | `/api/v1/billing/subscription/cancel` | `billing.manage` |
| GET | `/api/v1/api-keys` | `api.manage` |
| GET | `/api/v1/api-keys/scopes` | `api.manage` |
| POST | `/api/v1/api-keys` | `api.manage` |
| DELETE | `/api/v1/api-keys/{id}` | `api.manage` |
| POST | `/api/v1/public/abuse-reports` | Public |
| GET | `/api/v1/platform/abuse-reports` | Platform administrator |
| POST | `/api/v1/platform/abuse-reports/{id}/review` | Platform administrator |
| GET | `/api/v1/platform/blocked-domains` | Platform administrator |
| POST | `/api/v1/platform/blocked-domains` | Platform administrator |
| PUT | `/api/v1/platform/blocked-domains/{id}` | Platform administrator |
| GET | `/api/v1/platform/payments` | Platform administrator |
| POST | `/api/v1/platform/payments/{id}/confirm` | Platform administrator |
| GET | `/api/v1/organization` | `organization.view` |
| PUT | `/api/v1/organization` | `organization.manage` |
| GET | `/api/v1/branches` | `branches.view` |
| POST | `/api/v1/branches` | `branches.manage` |
| PUT | `/api/v1/branches/{id}` | `branches.manage` |
| PUT | `/api/v1/branches/{id}/status` | `branches.manage` |
| GET | `/api/v1/members` | `users.view` |
| GET | `/api/v1/members/invitations` | `users.view` |
| POST | `/api/v1/members/invitations` | `users.manage` |
| DELETE | `/api/v1/members/invitations/{id}` | `users.manage` |
| PUT | `/api/v1/members/{userId}/roles` | `users.manage` |
| PUT | `/api/v1/members/{userId}/status` | `users.manage` |
| POST | `/api/v1/members/{userId}/transfer-ownership` | Signed-in member |
| GET | `/api/v1/roles` | `users.view` |
| GET | `/api/v1/roles/permissions` | `users.view` |
| POST | `/api/v1/roles` | `roles.manage` |
| PUT | `/api/v1/roles/{id}` | `roles.manage` |
| DELETE | `/api/v1/roles/{id}` | `roles.manage` |
| GET | `/api/v1/audit-logs` | `audit.view` |
| GET | `/api/v1/qr-codes` | `qr.view` |
| GET | `/api/v1/qr-codes/tags` | `qr.view` |
| POST | `/api/v1/qr-codes` | `qr.create` |
| GET | `/api/v1/qr-codes/{id}` | `qr.view` |
| PUT | `/api/v1/qr-codes/{id}` | `qr.update` |
| PUT | `/api/v1/qr-codes/{id}/design` | `qr.update` |
| PUT | `/api/v1/qr-codes/{id}/destination` | `qr.update` |
| GET | `/api/v1/qr-codes/{id}/destinations` | `qr.view` |
| PUT | `/api/v1/qr-codes/{id}/status` | `qr.view` |
| GET | `/api/v1/qr-codes/{id}/export` | `qr.view` |
| GET | `/api/v1/templates` | `template.view` |
| POST | `/api/v1/templates` | `template.manage` |
| PUT | `/api/v1/templates/{id}` | `template.manage` |
| DELETE | `/api/v1/templates/{id}` | `template.manage` |
| GET | `/api/v1/campaigns` | `campaign.view` |
| GET | `/api/v1/campaigns/{id}` | `campaign.view` |
| POST | `/api/v1/campaigns` | `campaign.manage` |
| PUT | `/api/v1/campaigns/{id}` | `campaign.manage` |
| PUT | `/api/v1/campaigns/{id}/status` | `campaign.manage` |
| POST | `/api/v1/campaigns/{id}/qr-codes` | `campaign.manage` |
| DELETE | `/api/v1/campaigns/{id}/qr-codes/{qrCodeId}` | `campaign.manage` |
| GET | `/api/v1/bulk-jobs` | `bulk.manage` |
| POST | `/api/v1/bulk-jobs` | `bulk.manage` |
| GET | `/api/v1/bulk-jobs/{id}/download` | `bulk.manage` |
| GET | `/api/v1/analytics/dashboard` | `qr.view` |
| GET | `/api/v1/analytics/summary` | `analytics.view` |
| GET | `/api/v1/analytics/export` | `analytics.view` |
| GET | `/r/{code}` | Public short link |
| GET | `/healthz`, `/readyz` | Public health checks |

The organization always comes from the signed-in identity, so no route carries it. API keys can use endpoints that need `qr.*`, `analytics.view` or `campaign.view`.
