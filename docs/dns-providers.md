# The DNS providers DNS Guardian recognizes, and where each entry was read

DNS Guardian names a provider in two cases: when Windows holds one of the provider's
server addresses for a connection, and when a DNS service that is asked to name itself
answers with one of the provider's host names (`docs/privacy.md`, "Every network contact
DNS Guardian makes"). The list is in `src/DnsGuardian.Core/Evaluation/DnsProvider.cs`.

Rules for this list (request 15 of the design session, 2026-12-10):

- Every address and name is taken from the operator's own published page, named below with
  the date it was read. A provider whose entries could not be read from its operator is not
  added.
- Only the addresses and names people configure, which change rarely. Not the address
  ranges a service uses to fetch answers: those change, and a stale copy would name the
  wrong provider.
- Recognizing a provider only gives it a name. It is not an endorsement, and DNS Guardian
  sets only Quad9.

| Provider, as named in the app | Server addresses | Host names of its encrypted DNS | Read from | Read on |
|---|---|---|---|---|
| Quad9 | 9.9.9.9, 149.112.112.112, 2620:fe::fe, 2620:fe::9 | dns.quad9.net | https://docs.quad9.net/services/ ("9.9.9.9 (Secure)") | 2026-12-10 |
| Quad9 (no malware blocking) | 9.9.9.10, 149.112.112.10, 2620:fe::10, 2620:fe::fe:10 | dns10.quad9.net | the same page ("9.9.9.10 (No Threat Blocking)") | 2026-12-10 |
| Quad9 (with ECS) | 9.9.9.11, 149.112.112.11, 2620:fe::11, 2620:fe::fe:11 | dns11.quad9.net | the same page ("9.9.9.11 (Secure + ECS)") | 2026-12-10 |
| Quad9 (no malware blocking, with ECS) | 9.9.9.12, 149.112.112.12, 2620:fe::12, 2620:fe::fe:12 | dns12.quad9.net | the same page ("9.9.9.12 (No Threat Blocking + ECS)") | 2026-12-10 |
| Cloudflare | 1.1.1.1, 1.0.0.1, 2606:4700:4700::1111, 2606:4700:4700::1001 | cloudflare-dns.com, one.one.one.one | addresses: https://developers.cloudflare.com/1.1.1.1/ip-addresses/ ; cloudflare-dns.com: https://developers.cloudflare.com/1.1.1.1/encryption/dns-over-https/make-api-requests/ ; one.one.one.one: https://developers.cloudflare.com/1.1.1.1/encryption/dns-over-tls/ | 2026-12-10 |
| Cloudflare (malware blocking) | 1.1.1.2, 1.0.0.2, 2606:4700:4700::1112, 2606:4700:4700::1002 | security.cloudflare-dns.com | https://developers.cloudflare.com/1.1.1.1/setup/ ("1.1.1.1 for Families") | 2026-12-10 |
| Cloudflare (malware and adult content blocking) | 1.1.1.3, 1.0.0.3, 2606:4700:4700::1113, 2606:4700:4700::1003 | family.cloudflare-dns.com | the same page | 2026-12-10 |
| Google Public DNS | 8.8.8.8, 8.8.4.4, 2001:4860:4860::8888, 2001:4860:4860::8844 | dns.google | addresses and dns.google: https://developers.google.com/speed/public-dns/docs/using ; DNS over HTTPS address: https://developers.google.com/speed/public-dns/docs/doh | 2026-12-10 |
| AdGuard | 94.140.14.14, 94.140.15.15, 2a10:50c0::ad1:ff, 2a10:50c0::ad2:ff | dns.adguard-dns.com | https://adguard-dns.io/kb/general/dns-providers/ ("AdGuard DNS", Default) | 2026-12-10 |
| AdGuard (family protection) | 94.140.14.15, 94.140.15.16, 2a10:50c0::bad1:ff, 2a10:50c0::bad2:ff | family.adguard-dns.com | the same page (Family protection) | 2026-12-10 |
| AdGuard (no filtering) | 94.140.14.140, 94.140.14.141, 2a10:50c0::1:ff, 2a10:50c0::2:ff | unfiltered.adguard-dns.com | the same page (Non-filtering) | 2026-12-10 |

Looked at and not added:

- **OpenDNS (Cisco).** Its support page for DNS over HTTPS now redirects to a community
  forum; the entries could not be read from the operator on 2026-12-10.
- **Mullvad.** Its page says the public encrypted DNS service was to be discontinued on
  2 November 2026.
