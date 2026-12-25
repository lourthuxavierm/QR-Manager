# API endpoints

From the controllers. Request and response fields: `/scalar` on a Development API.

| Method | Route | Needs |
|---|---|---|
| GET | `/internal/domains/allowed` | Shared key, or the same machine |
| GET | `/healthz` | Public |
| GET | `/readyz` | Public |
| POST | `/api/v1/auth/signup` | Public |
| POST | `/api/v1/auth/signup/confirm` | Public |
| POST | `/api/v1/auth/login` | Public |
| POST | `/api/v1/auth/login/two-step` | Public |
| POST | `/api/v1/auth/refresh` | Public |
| POST | `/api/v1/auth/logout` | Public |
| POST | `/api/v1/auth/forgot-password` | Public |
| POST | `/api/v1/auth/reset-password` | Public |
| POST | `/api/v1/auth/invitations/preview` | Public |
| POST | `/api/v1/auth/invitations/accept` | Public |
| GET | `/api/v1/auth/me` | Signed-in member |
| PUT | `/api/v1/auth/me` | Signed-in member |
| POST | `/api/v1/auth/switch-organization` | Signed-in person |
| POST | `/api/v1/auth/change-password` | Signed-in person |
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
| GET | `/api/v1/api-keys/usage` | `api.manage` |
| GET | `/api/v1/api-keys/usage/summary` | `api.manage` |
| POST | `/api/v1/public/abuse-reports` | Public |
| GET | `/api/v1/platform/abuse-reports` | Platform administrator |
| POST | `/api/v1/platform/abuse-reports/{id}/review` | Platform administrator |
| GET | `/api/v1/platform/blocked-domains` | Platform administrator |
| POST | `/api/v1/platform/blocked-domains` | Platform administrator |
| PUT | `/api/v1/platform/blocked-domains/{id}` | Platform administrator |
| GET | `/api/v1/platform/customers` | Platform administrator |
| GET | `/api/v1/platform/plans` | Platform administrator |
| POST | `/api/v1/platform/customers/{id}/plan` | Platform administrator |
| POST | `/api/v1/platform/customers/{id}/invoices/{invoiceId}/void` | Platform administrator |
| GET | `/api/v1/platform/payments` | Platform administrator |
| POST | `/api/v1/platform/payments/{id}/confirm` | Platform administrator |
| GET | `/api/v1/branding/workspace` | Signed-in member |
| GET | `/api/v1/branding` | `branding.manage` |
| PUT | `/api/v1/branding` | `branding.manage` |
| DELETE | `/api/v1/branding` | `branding.manage` |
| GET | `/api/v1/domains` | `branding.manage` |
| POST | `/api/v1/domains` | `branding.manage` |
| POST | `/api/v1/domains/{id}/check` | `branding.manage` |
| PUT | `/api/v1/domains/default` | `branding.manage` |
| PUT | `/api/v1/domains/{id}/retired` | `branding.manage` |
| DELETE | `/api/v1/domains/{id}` | `branding.manage` |
| GET | `/api/v1/qr-codes/{id}/rules` | `qr.view` |
| PUT | `/api/v1/qr-codes/{id}/rules` | `qr.update` |
| PUT | `/api/v1/qr-codes/{id}/schedule` | `qr.update` |
| PUT | `/api/v1/qr-codes/{id}/password` | `qr.update` |
| POST | `/api/v1/qr-codes/{id}/rules/test` | `qr.view` |
| POST | `/api/v1/billing/invoices/{id}/online-payment` | `billing.manage` |
| POST | `/api/v1/billing/invoices/{id}/online-payment/confirm` | `billing.manage` |
| POST | `/api/v1/public/payment-webhooks/{gateway}` | Public; signature of the gateway |
| GET | `/api/v1/platform/payments/received` | Platform administrator |
| POST | `/api/v1/platform/payments/{id}/close-review` | Platform administrator |
| GET | `/api/v1/organization` | `organization.view` |
| PUT | `/api/v1/organization` | `organization.manage` |
| GET | `/api/v1/organization/reminders` | `organization.view` |
| PUT | `/api/v1/organization/reminders` | `organization.manage` |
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
| GET | `/api/v1/audit-logs/options` | `audit.view` |
| GET | `/api/v1/audit-logs/export` | `audit.view`, Enterprise |
| GET | `/api/v1/audit-logs/security` | `audit.view`, owner, Enterprise |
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
| HEAD | `/r/{code}` | Public; password form of a protected code |
| POST | `/r/{code}` | Public; password form of a protected code |
| GET | `/api/v1/auth/two-step` | Signed-in person |
| POST | `/api/v1/auth/two-step/setup` | Signed-in person |
| POST | `/api/v1/auth/two-step/confirm` | Signed-in person |
| POST | `/api/v1/auth/two-step/recovery-codes` | Signed-in person |
| POST | `/api/v1/auth/two-step/turn-off` | Signed-in person |
| PUT | `/api/v1/organization/two-step` | Owner |
| POST | `/api/v1/members/{userId}/reset-two-step` | `users.manage` |
| GET | `/api/v1/auth/providers` | Public |
| POST | `/api/v1/auth/google/start` | Public |
| GET | `/api/v1/auth/google/callback` | Public |
| POST | `/api/v1/auth/google/complete` | Public |
| GET | `/api/v1/auth/google/link` | Signed-in person |
| POST | `/api/v1/auth/google/link/start` | Signed-in person |
| POST | `/api/v1/auth/google/link/complete` | Signed-in person |
| POST | `/api/v1/auth/google/unlink` | Signed-in person |
| GET | `/api/v1/webhooks` | `webhooks.manage` |
| GET | `/api/v1/webhooks/events` | `webhooks.manage` |
| POST | `/api/v1/webhooks` | `webhooks.manage` |
| PUT | `/api/v1/webhooks/{id}` | `webhooks.manage` |
| DELETE | `/api/v1/webhooks/{id}` | `webhooks.manage` |
| POST | `/api/v1/webhooks/{id}/rotate-secret` | `webhooks.manage` |
| POST | `/api/v1/webhooks/{id}/test` | `webhooks.manage` |
| GET | `/api/v1/webhooks/{id}/deliveries` | `webhooks.manage` |
| POST | `/api/v1/webhooks/{id}/deliveries/{deliveryId}/send-again` | `webhooks.manage` |

The organization always comes from the signed-in identity, so no route carries it. API keys can use endpoints that need `qr.*`, `analytics.view` or `campaign.view`.
