# Domains and Branding Module

## Scope
Custom short-link domains (`custom_domain`) and white-label branding (`white_label`). Page `/branding`, permission `branding.manage` for
the whole organization.

## Rules
- Up to 5 domains per organization, subdomains only. A domain is connected when its TXT and CNAME records are found.
- The organization picks the domain for new dynamic codes. Existing codes never change; each also works on our own domain.
- New codes use our domain while the chosen one fails its check or the plan does not include custom domains.
- A domain that codes were made with, archived ones included, can only be retired.
- The customer must keep the DNS records as long as printed codes are in use. The page says so.
- A failed daily check warns the owner by email and never stops a redirect.
- A brand shows on the pages of paused, archived, unknown and protected codes, never on blocked ones.

## Code
| Part | Place |
|---|---|
| Short link of a code | `IShortLinks`. Use it everywhere; never build a link from `AppOptions` |
| Domain rules, checks | `DomainName`, `DomainService`, `DomainCheckTask` |
| Host to organization | `CustomHosts` (middleware), `IDomainDirectory` |
| Brand of a public page | `IBrandingService.FindForPageAsync`, `RedirectController.PageAsync` |

**Status:** Built. HTTPS certificates for customer domains need the hosting decision ([custom domains](../08-devops/custom-domains.md)).
