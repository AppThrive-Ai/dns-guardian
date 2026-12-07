# Privacy Requirements

DNS Guardian is local-first and privacy-preserving by architecture.

V1 must have:

- no account;
- no advertising;
- no application telemetry by default;
- no DNS query collection;
- no browsing-history collection;
- no domain logging;
- no third-party analytics SDK;
- no AppThrive cloud dependency for normal operation;
- no AppThrive connectivity endpoint.

Connectivity status is obtained from native Windows connectivity facilities rather than replicated through a project-run probe service.

Diagnostic logs may contain application/configuration events required for troubleshooting but must not contain a user's DNS query history.

## DNS configuration history

DNS Guardian may keep a bounded local history of DNS configuration changes for transparency and troubleshooting. This history contains configuration metadata such as adapter identity, resolver addresses, encryption state, timestamp, reevaluation trigger, and attribution confidence when available.

It must not contain DNS queries, domains visited, URLs, or browsing history. Configuration history remains local unless a future explicit export action is designed.

## Saved previous DNS settings

Before DNS Guardian changes DNS settings it saves the settings your connections had, so
they can be put back. The file is `previous-dns-settings.json` in the folder
`AppThrive DNS Guardian` under the computer-wide program data folder (usually
`C:\ProgramData`). Only administrators can change that folder.

It holds, for each connection that was changed: the connection's name and hardware
description, its identifier in Windows, the DNS server addresses, the DNS-over-HTTPS
addresses and whether unencrypted fallback was allowed, the time, and the app version. It
holds no DNS lookups, websites, or anything else about what you do online. It never leaves
the PC.

The file is left behind when DNS Guardian is uninstalled. An administrator can delete the
folder.

## Confirmed DNS providers

When an administrator confirms the servers of a provider you added, DNS Guardian remembers
that, so it does not ask again for the same servers. The file is
`confirmed-dns-providers.json` in the same `AppThrive DNS Guardian` folder under the
computer-wide program data folder. Only administrators can change it.

It holds the provider's name, its server addresses, and its DNS-over-HTTPS address: what
was typed when the provider was added. It holds no DNS lookups or websites, and never
leaves the PC. Like the saved previous settings, it is left behind on uninstall and an
administrator can delete the folder. Deleting it only means the confirmation is asked again.

## Preferences

DNS Guardian keeps two choices in `preferences.json` in its own data folder inside your
user profile: whether to keep your DNS settings when the app is closed, and the identifier
of the provider you last set through the app. Nothing else. It never leaves the PC and is
removed when DNS Guardian is uninstalled. The providers you added are kept beside it in
`user-dns-providers.json`.
