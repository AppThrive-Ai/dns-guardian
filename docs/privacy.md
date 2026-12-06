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

DNS Guardian keeps three choices in `preferences.json` in its own data folder inside your
user profile: whether to keep your DNS settings when the app is closed, the identifier
of the provider you last set through the app, and whether to show notifications
(`ShowNotifications`). Nothing else. It never leaves the PC and is
removed when DNS Guardian is uninstalled. The providers you added are kept beside it in
`user-dns-providers.json`.

## DNS change history

So that it can notice a change of DNS settings, DNS Guardian remembers the settings it last
saw, and it keeps a short list of the changes it noticed. Both are in
`dns-change-history.json` in the app's own data folder inside your user profile, beside
`preferences.json`.

The file holds:

- for each network adapter seen: its identifier in Windows, its name, its DNS server
  addresses, the encryption setting and DNS-over-HTTPS address of each, and whether the
  servers were set manually or supplied by the network;
- the state when Windows last reported Internet access (secured, partly secured, or not
  secured) and who provided DNS then, as the app words it;
- for each change noticed: the time it was seen, the adapter's settings before and after
  (the same details as above), why DNS Guardian looked at that moment (for example a
  network change or the app starting), and what is known about who made the change (DNS
  Guardian, the network, or not known).

It never holds DNS lookups, websites, or the names of Wi-Fi networks. A DNS server address
supplied by a network, such as a router's address, is a setting and is recorded.

The list is limited to the 100 most recent changes, and at most 32 adapters are remembered.
The file never leaves the PC and is removed when DNS Guardian is uninstalled. `Clear this
list` under `Recent DNS changes` removes the list of changes. It keeps the settings last
seen, so that the next change is still noticed.

Notifications are shown by Windows on this PC. Nothing is sent anywhere to produce them.

## Signs of an organization or VPN

Before it sets a DNS provider, DNS Guardian checks whether an organization or a VPN may
need this PC's DNS left as it is. For that it asks Windows whether the PC is joined to a
domain or to Microsoft Entra ID, whether a work or school account was added, whether the
PC is enrolled in device management, and whether policy or local rules set DNS servers,
DNS suffixes, or name-resolution rules.

Only yes, no, a count, or "unknown" is kept, and only in memory while the app runs. The
name of the domain, of the organization, and of the account are not kept or shown. Nothing
about this is written to disk, added to the change history, or sent anywhere. The result is
shown under `Organization or VPN` and, in raw form, under `Diagnostics`.
