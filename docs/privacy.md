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
