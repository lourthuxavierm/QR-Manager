# Release Plan

## MVP release gates
- Authentication and tenant context are implemented and tested.
- Static QR generation and supported downloads work.
- Design customizations preserve scan readability.
- QR library enforces authorization.
- Database migrations and backup/restore procedures are tested.
- CI build and test checks pass.
- Privacy notice and support contact are available.
- Monitoring and incident ownership are defined.

## Dynamic QR release gates
- Redirect domain and HTTPS are operational.
- Redirect status and destination validation are tested.
- Destination history and audit logging work.
- Abuse reporting and disable procedures are staffed.
- Redirect monitoring, alerting and recovery are tested.
- Subscription cancellation/failure behavior is documented.

## Production release
Require release approval, deployment/rollback plan, smoke tests, monitoring dashboards and support readiness.

## Open before a public launch

- Backend CI green on GitHub: the first run compiles the EF Core code and applies the migration.
- DNS and HTTPS for `qr.antonysoft.com`, routed to the API. The address is printed in every dynamic code.
- Mail server for account emails.
- Printed scan tests on real phones ([QR scan tests](../10-testing/qr-scan-tests.md)).
- Privacy notice, terms for dynamic codes. Both must state the 366-day scan retention. The notice also names Razorpay, Google, the DNS service, and that the audit log keeps addresses permanently.
- Backups with a tested restore, monitoring and alerts for redirects.
- Validated prices and plan features. Razorpay tried with test keys, or a person who confirms payments.
- The proxy passes the original host name to the API. Without it every short link answers 404 ([custom domains](../08-devops/custom-domains.md)): scan a real code after each deployment.
- `Encryption__Key` set and backed up. Without it two-step verification and webhook secrets can't be read.
- One real sign-in with Google, and one authenticator app on a real phone.
- `create_app_role.sql` run again after the migrations.
- An independent security review.
