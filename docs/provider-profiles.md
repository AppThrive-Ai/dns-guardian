# Provider Profiles

Provider profiles are declarative where practical and independent of product identity.

Initial recommended provider: Quad9 Secure.

Every profile must be grounded in official provider documentation before release and should define addresses, DoH template, encryption/fallback policy, filtering characteristics, and any reliable provider verification method.

Do not imply a commercial relationship with a provider unless one exists.

From Milestone 5 the app can apply Quad9 and any provider the user added (owner decision, 2026-12-06). Quad9 is applied directly. A provider the user added gets its own `Use <name>` button under `Change DNS`. The first time its servers are used on a PC, the elevated helper shows the name, the server addresses and the DNS-over-HTTPS address in its own window, and sets them only when an administrator answers Yes there. The answer is remembered for exactly those servers, so the question is asked once. Changing an address asks again. A provider the user added is always set with encryption required.
