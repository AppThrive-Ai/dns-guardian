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
`C:\ProgramData`). Only administrators can change that folder. Anyone with an account on
the PC can read it.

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
computer-wide program data folder. Only administrators can change it. Anyone with an
account on the PC can read it; the app itself reads it, to know whether a provider you
remove was confirmed.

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
Windows keeps a notification in its notification center, for up to three days or until you
clear it. Its text is the state and, where one is named, the DNS provider.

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

## Privacy review (Milestone 9)

Done by reading the source in `src` at the end of Milestone 8. It records what was found,
not what is intended.

### Every file DNS Guardian writes

| File | Where | Written by | What is in it | Leaves the PC | What removes it |
|---|---|---|---|---|---|
| `preferences.json` | The app's own data folder in your user profile | The app | Three choices: keep DNS settings when the app is closed, the identifier of the provider last set through the app, show notifications | Never | Uninstalling DNS Guardian |
| `user-dns-providers.json` | Same folder | The app | The providers you added: name, DNS server addresses, DNS-over-HTTPS address | Never | `Remove` beside a provider removes that entry; uninstalling removes the file |
| `dns-change-history.json` | Same folder | The app | The DNS settings last seen per adapter, the last state and provider, and up to 100 changes noticed (see "DNS change history" above) | Never | `Clear this list` removes the list of changes; uninstalling removes the file |
| `previous-dns-settings.json` | `AppThrive DNS Guardian` under the computer-wide program data folder (usually `C:\ProgramData`) | The elevated helper | The settings your connections had before the most recent change (see "Saved previous DNS settings" above) | Never | Nothing automatic. It stays after uninstall; an administrator can delete the folder |
| `confirmed-dns-providers.json` | Same administrator-only folder | The elevated helper | Providers whose servers an administrator confirmed: name, server addresses, DNS-over-HTTPS address | Never | Nothing automatic. It stays after uninstall; an administrator can delete the folder |

Each file is written to a temporary file beside it first and then moved into place, so a
temporary file with the same content can exist for a moment in the same folder.

Nothing else is written. There is no log file, no crash dump of the app's own making, no
entry in the Windows event log, and no registry value written by DNS Guardian's code. The
`Start with Windows` choice is kept by Windows as the state of the package's startup task,
and the Windows settings DNS Guardian changes on request are DNS settings, through the
documented Windows API.

### Every network contact DNS Guardian makes

The source was searched for HTTP clients, web requests, sockets, TCP and UDP clients, name
lookups (`Dns.GetHostEntry` and similar) and pings. The app and the helper open no network
connection of their own, with **one exception, added on the owner's decision of 2026-12-06
(decision 72):**

- **One test lookup after you set a provider.** Directly after `Use <provider>` changes your
  settings, DNS Guardian asks Windows to look up one name, to learn whether the new servers
  answer at all. If nothing answers, your previous settings are put back. The name is the
  provider's own, taken from its DNS over HTTPS address (for Quad9, `dns.quad9.net`).
  Windows makes the lookup through the servers just set, encrypted as configured, so only
  that provider sees it, and it learns nothing it would not learn from your first ordinary
  lookup. It happens once per change you ask for: never on a timer, never when the network
  changes, never for `Use automatic DNS` or `Restore previous settings`. Nothing is sent to
  AppThrive. Code: `WindowsDnsAnswerCheck`, called only from `DnsChangeCoordinator.ApplyProfileAsync`.

What was found that could look like one, and is not:

- The DNS-over-HTTPS addresses of Quad9, Cloudflare, Google Public DNS and AdGuard appear
  as text. They are compared with what Windows reports and, for a provider being set,
  handed to Windows as a setting. DNS Guardian does not connect to them.
- Quad9's documentation address is stored with the built-in profiles as text.
- The button that opens Windows' startup settings opens the Windows Settings page
  `ms-settings:startupapps` on this PC.
- The app starts one other program: its own elevated helper, installed beside it.
- The pipe between the app and the helper is local and denies access from the network.

Consequences worth stating plainly:

- Connectivity is what Windows reports. DNS Guardian sends no probe of its own.
- DNS Guardian does not test whether a DNS server answers, and does not check for updates.
- After you set a provider, Windows sends your lookups to that provider. That is the
  purpose of the setting, and it is Windows doing it, not DNS Guardian.

The packages the product is built with are the Windows App SDK, the Windows SDK build
tools, and CsWin32 (which generates the declarations for Windows functions). None is an
analytics, advertising or crash-reporting library.

### PRD section 23, checked against the code

| Requirement | Found |
|---|---|
| No account | Met. There is no sign-in, no account, and no identifier of the user or the PC made by the app. |
| No ads | Met. None in the app, and no advertising library. |
| No behavioral tracking | Met. Nothing about how the app is used is recorded. |
| No DNS query collection | Met. The app never sees lookups: it reads settings, not traffic. There is no proxy, filter driver or packet capture. |
| No browsing-history collection | Met, for the same reason. |
| No domain logging | Met. No file holds a domain you looked up. The files hold DNS server addresses and DNS-over-HTTPS addresses, which are settings. |
| No third-party analytics SDK | Met. See the list of packages above. |
| No AppThrive cloud dependency for normal operation | Met. The app contacts nothing of AppThrive's. Its one network contact is the test lookup of the provider's own name after you set a provider (see above). |
| No AppThrive connectivity probe | Met. Connectivity comes from Windows (`WindowsConnectivityMonitor`). |
| Logs hold configuration and application events only | Met. The only record is the DNS change history, which holds settings. |
| No telemetry by default (section 24) | Met. There is none at all. |

### Things a reader should know

- The DNS change history and the saved previous settings hold DNS server addresses. On a
  home network that is usually the router's address; at work it can be an organization's
  internal address. The files stay on the PC.
- Names of Wi-Fi networks are not recorded. Adapter names (for example "Wi-Fi") and
  hardware descriptions are.
- The two administrator-only files stay behind after uninstall, because a packaged app
  cannot run code when it is uninstalled (`docs/releasing.md`).
- There is no export of any of these files. If one is added later it needs its own review.
- A Microsoft Store listing needs a privacy policy address. This document is the basis for
  it; the published text is the owner's decision (`docs/store-release.md`).
