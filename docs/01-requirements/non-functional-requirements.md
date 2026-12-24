# Non-Functional Requirements

| Area | Requirement | Verification direction |
|---|---|---|
| Performance | Fast QR generation and redirect response; define measurable targets. | Load and latency tests |
| Availability | Reliable redirect service with monitoring and recovery. | Availability monitoring and recovery exercises |
| Security | Secure authentication, authorization, secrets and tenant isolation. | Security tests and review |
| Privacy | Data minimization, notice, retention and deletion controls. | Data inventory and privacy review |
| Compatibility | Modern mobile/desktop browsers and common scanner apps. | Browser/device test matrix |
| Accessibility | Keyboard access, readable contrast and accessible controls. | Accessibility review |
| Scalability | Handle growth in scans, organizations and batch generation. | Load tests and capacity review |
| Reliability | Avoid broken redirects; maintain backups and recovery procedures. | Backup restore and redirect tests |
| Maintainability | Modular services, automated tests and documented APIs. | Code review and CI |

Numeric SLOs, RPO and RTO are not specified in the case study. Define and approve them before production launch rather than inventing targets here.
