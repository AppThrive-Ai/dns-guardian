# Provider Profiles

Provider profiles are declarative where practical and independent of product identity.

Initial recommended provider: Quad9 Secure.

Every profile must be grounded in official provider documentation before release and should define addresses, DoH template, encryption/fallback policy, filtering characteristics, and any reliable provider verification method.

Do not imply a commercial relationship with a provider unless one exists.

From Milestone 5 the app can apply Quad9 and any provider the user added (owner decision, 2026-12-06). Quad9 is applied directly. A provider the user added gets its own `Use <name>` button under `Change DNS`. The first time its servers are used on a PC, the elevated helper shows the name, the server addresses and the DNS-over-HTTPS address in its own window, and sets them only when an administrator answers Yes there. The answer is remembered for exactly those servers, so the question is asked once. Changing an address asks again. A provider the user added is always set with encryption required.

## Well-known providers (Milestone 8)

DNS Guardian offers Quad9 only. It also names Cloudflare and Google Public DNS when it finds them in use, because Windows ships DNS-over-HTTPS details for them, but it gives them no button of their own.

A user can add either through `Add a provider`. Entering one of their DNS servers fills in the name, the remaining servers and the DNS-over-HTTPS address, for the user to check. Fields the user already filled are left alone. `DnsProfileValidator` accepts such an entry only when every server belongs to that one provider, the name is the provider's name, and the DNS-over-HTTPS address is the provider's. Their servers under another name, their name on other servers, a different DNS-over-HTTPS address, a mix of two providers, a second copy, and Quad9 itself are all refused. The elevated helper runs the same check and asks for confirmation the first time, as for any provider the user adds.

The details come from the fixed list in `DnsProvider.BuiltIn`. The list Windows holds on the PC is not read for this, because a program with administrator rights can add entries to it.
