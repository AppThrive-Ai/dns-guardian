# Provider Profiles

Provider profiles are declarative where practical.

Initial recommended provider: Quad9 Secure.

Every profile must be grounded in official provider documentation before release and should define addresses, DoH template, encryption/fallback policy, filtering characteristics, and any reliable provider verification method.

Do not imply a commercial relationship with a provider unless one exists.

DNS Guardian sets Quad9 and no other provider (owner decision 80, 2026-12-07). Quad9 is a non-profit that states it does not keep a record of the user's IP address. DNS Guardian cannot verify what any provider does with lookups. Where it names a provider it says only what that provider's own policy states about logging IP addresses, with the quote, the page and the day it was read (decision 178, `docs/dns-providers.md`).

From Milestone 4 until that decision a user could add a provider of their own, and from Milestone 5 apply it after confirming its servers in a second window. Both are removed, together with `Add a provider`, the `Use <name>` buttons, and the confirmation window. A user who wants another provider sets it in Windows Settings (Network & internet, the connection, DNS server assignment). DNS Guardian does not change such a setting unless the user chooses one of its own actions.

## Providers DNS Guardian sets

Two profiles, compiled into the product and into the elevated helper, which applies each by its fixed identifier:

- `quad9-secure`, shown as `Quad9`: the recommended one, with malware blocking.
- `quad9-unfiltered`, shown as `Quad9 (no malware blocking)` (`9.9.9.10`, `149.112.112.10`, `2620:fe::10`, `2620:fe::fe:10`, `https://dns10.quad9.net/dns-query`). On the page `DNS setting` it is reached from the Quad9 card once Quad9 is in use: the row `Malware blocking` with `Turn off`, and a dialog that says what is lost. Home, `Your previous settings` and History name it `Quad9 without malware blocking`. It is not in the list Windows carries, so a connection that relies on Windows' own list for these servers is not reported as encrypted.

Both are set with encryption required.

## Providers DNS Guardian names (Milestone 8)

Recognizing a provider is separate from setting one. When Windows is set to Cloudflare, Google Public DNS or AdGuard, DNS Guardian names the provider and reports `DNS Secured` when it is reached with required encryption, exactly as for Quad9. It gives them no button, and the status adds "<name> was not set by DNS Guardian, which sets only Quad9." Any other server is described as a provider DNS Guardian does not recognize, with its address, and never as unsafe.

The details come from the fixed list in `DnsProvider.BuiltIn`. The list Windows holds on the PC is not read for this, because a program with administrator rights can add entries to it.

AdGuard's default service (`94.140.14.14`, `94.140.15.15`, `2a10:50c0::ad1:ff`, `2a10:50c0::ad2:ff`, `https://dns.adguard-dns.com/dns-query`) is recognized in the same way as Cloudflare and Google Public DNS, with the details AdGuard publishes. It is not in the list Windows carries. AdGuard's family and non-filtering services are not recognized.
