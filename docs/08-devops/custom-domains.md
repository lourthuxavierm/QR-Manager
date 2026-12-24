# Custom Domains and Hosting

Customers point a CNAME such as `qr.theirshop.com` at our short-link host. The API then has to receive the original host name, and
something in front of it needs a certificate for that name.

## Settings
| Name | Default | Use |
|---|---|---|
| `CustomDomains__DnsUrl` | `https://cloudflare-dns.com/dns-query` | DNS over HTTPS service. Google: `https://dns.google/resolve` |
| `CustomDomains__CnameTarget` | Host of `App__ShortLinkBaseUrl` | What customers enter as CNAME value. Changing it makes every customer's check fail until they update |
| `CustomDomains__OwnHosts` | empty | Other host names of this API, comma-separated |
| `CustomDomains__InternalKey` | empty | **Secret.** Lets a proxy use the certificate check. Empty: only the same machine may |
| `ForwardedHeaders__KnownNetworks` | empty | Proxies whose `X-Forwarded-For`, `-Proto` and `-Host` are believed |

## Before the first release behind a proxy
Short links on an unknown host answer 404. If the proxy sends its own host name to the API, every printed code fails. Do one of these:
1. pass the visitor's Host header through, or
2. send `X-Forwarded-Host` and list the proxy in `ForwardedHeaders__KnownNetworks`, or
3. if there are no custom domains, list the internal host in `CustomDomains__OwnHosts`.

Then scan a code through the public address. The API logs a warning with the host name when it refuses one.

## Certificate check
`GET /internal/domains/allowed?domain=qr.theirshop.com` answers 200 for a connected domain and 404 for anything else, also for a wrong
key. It reads a list in memory and is limited to 3,000 requests a minute per address. Send the key in `X-Internal-Key`, or as `key` in the
query for a proxy that can't send headers; then keep the address out of access logs. Don't publish `/internal` through the proxy.

### Caddy-style proxy
Caddy can request a certificate at the first visit and asks this address first. It adds `domain` to the query itself.

```
{
    on_demand_tls {
        ask http://api:8080/internal/domains/allowed?key=<key>
    }
}
https:// {
    tls {
        on_demand
    }
    reverse_proxy api:8080
}
```

Caddy passes the Host header on. A domain is ready within seconds after it is verified. Run it with storage that survives a restart.

### Azure Front Door
Front Door does not ask: every customer domain must be added to the profile, by hand or by a job that calls the Azure API. That job is
not built. For each connected domain:
1. Add it as a custom domain with a managed certificate. Azure gives a second TXT value for `_dnsauth.<domain>`; the customer must add it.
2. Add it to the route of the API.
3. Leave the origin host header as the origin needs it, and trust `X-Forwarded-Host`, which Front Door overwrites. Accept traffic from
   Front Door only (service tag `AzureFrontDoor.Backend` and the `X-Azure-FDID` value of our profile).

Managed certificates renew by themselves only while the customer's CNAME points directly at the Front Door endpoint. Set
`CustomDomains__CnameTarget` to that endpoint **before** the first customer connects a domain. Check the limit of domains per profile.

Sources: [Caddy options](https://caddyserver.com/docs/caddyfile/options),
[Front Door domains](https://learn.microsoft.com/azure/frontdoor/domain),
[Front Door headers](https://learn.microsoft.com/en-us/azure/frontdoor/front-door-http-headers-protocol),
[origin security](https://learn.microsoft.com/en-us/azure/frontdoor/origin-security).
