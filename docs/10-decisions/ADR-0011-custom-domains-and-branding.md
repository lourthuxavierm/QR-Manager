# ADR-0011: Custom short-link domains and branding

- **Status:** Accepted
- **Date:** 2026-12-24

## Context

Enterprise customers want `https://qr.theirshop.com/r/…` in their codes and their own look on public pages. A printed code can't
be corrected, a domain belongs to someone else's DNS, and a brand on our pages can be misused to win trust.

## Decision: domains

- A dynamic code stores the domain it was created with (`qr_codes.short_domain_id`, null for ours). It never changes. The link, the
  drawing and every download are built from it by `IShortLinks`, so a new default domain affects new codes only.
- Every code also works on `qr.antonysoft.com`. That is the fallback when a customer loses a domain.
- Ownership needs a TXT record with a random token at `_qrmanager.<domain>`. Routing needs a CNAME to our host. Both must be found in
  the same check. The token is public by nature, so it is stored as it is.
- Any number of organizations may claim a name. Only one can be the verified owner (partial unique index), so an unproven claim blocks
  nobody. A domain can change hands: the new owner must prove control, the old token must be gone from DNS, and the old owner's daily
  check must have failed for 7 days. The old codes then work only on our domain.
- A verified domain is checked daily. "DNS did not answer" changes nothing. A missing record flags the domain, sends the owner an email
  (again every week) and moves **new** codes to our domain. It never stops a redirect.
- A domain with codes can't be deleted, only retired. A lapsed plan keeps domains resolving.
- A custom host serves only its owner's codes. It answers `/r/…` and health checks and nothing else. Short links on a host nobody owns
  are 404. Our own hosts need no lookup; the verified domains are kept in memory for one minute.
- No code may point to a short link of any connected domain, because two customers could build a redirect loop.
- Only subdomains are accepted: a CNAME can't be placed on a main domain. Names under our own registered domains are refused.
- .NET has no TXT lookup, so we ask a public resolver over HTTPS in the JSON format that Cloudflare and Google share. The address is a
  setting (`CustomDomains__DnsUrl`).

## Decision: branding

- Name, logo (PNG, JPEG or WebP up to 150 KB, checked by its bytes), accent colour (white text needs a contrast of 4.5) and an https
  support link. Shown on public pages and in the sidebar while the plan includes it. Settings are kept when it lapses.
- "Report a problem with this link" is always on the page.
- A brand can't use our name, also not with look-alike letters. We can't know every other company's name, so two rules limit harm:
  a page with a form says that QR Manager provides it, and a blocked page or a blocked organization never shows a brand.
- Changes are audited, without the image.

## Alternatives

- Building links from today's default domain: rejected, it would redraw printed codes with another link.
- Turning a domain off after failed checks: rejected, it would turn a DNS mistake into dead codes.
- A DNS library: not needed for two record types.

## Consequences

- **A proxy that changes the Host header breaks short links** unless it sends `X-Forwarded-Host` from a trusted address, or its host is
  in `CustomDomains__OwnHosts`. Check this before the release; see [custom domains](../08-devops/custom-domains.md).
- HTTPS for customer domains depends on the hosting, which is not chosen yet.
- Another instance notices a new domain within a minute.
- A verified domain sends us visitors of its owner only. If the owner deletes the CNAME, codes printed with it fail there, and we can
  only warn.
