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
`C:\ProgramData`). Only administrators can read or change that folder. (Preview builds 0.1.1040.0 to
0.1.1046.0 also let users of the PC read it. A folder such a build used keeps that entry
until an administrator deletes the folder.)

It holds, for each connection that was changed: the connection's name and hardware
description, its identifier in Windows, the DNS server addresses, the DNS-over-HTTPS
addresses and whether unencrypted fallback was allowed, the time, and the app version. It
holds no DNS lookups, websites, or anything else about what you do online. It never leaves
the PC.

The file is left behind when DNS Guardian is uninstalled. An administrator can delete the
folder.

## Files left by earlier preview builds

Preview builds before owner decision 80 let you add a DNS provider of your own. They kept
`user-dns-providers.json` in the app's own data folder and `confirmed-dns-providers.json`
in the `AppThrive DNS Guardian` folder under the computer-wide program data folder. Each
held provider names, server addresses and DNS-over-HTTPS addresses. DNS Guardian no longer
reads or writes either file. The first is removed when DNS Guardian is uninstalled; the
second stays until an administrator deletes the folder.

## Preferences

DNS Guardian keeps up to seven values in `preferences.json` in its own data folder inside your
user profile: whether to show notifications (`ShowNotifications`), whether the
introduction on Home has been shown (`HasSeenIntroduction`), whether the offer to
start with Windows has been shown (`HasOfferedStartWithWindows`), whether you have
been told once that the app keeps running when its window is closed
(`HasSaidAppKeepsRunning`), and the app's note of a change it made that was kept and can
still be undone (`KeptChange`, with `IsKeptChangeNoteStarted` saying that the note has been
started): the time of that change and the identifiers Windows gives the connections it
changed. The note holds no DNS server address and no name; the change history holds the
same identifiers. It only decides whether `Restore previous settings` is offered, the
elevated helper does not read it, and it is removed when you restore. The seventh value is
there only for the seconds in which a change you chose is being checked
(`ChangeAwaitingItsCheck`): the time the change was applied and which of DNS Guardian's
choices it was. If the app is ended during those seconds, the note is found at the next
start, History says that the change was not kept, and the note is removed. It holds no
DNS server address, and it never leads to a change. Nothing else. It never
leaves the PC and is removed when DNS Guardian is uninstalled.

Earlier builds also kept whether to keep your DNS settings when the app is closed and the
identifier of the provider you last set through the app. Both are no longer used: a file
that still has them is read, and they are left out the next time the file is written.

## DNS change history

So that it can notice a change of DNS settings, DNS Guardian remembers the settings it last
saw, and it keeps a short list of the changes it noticed. Both are in
`dns-change-history.json` in the app's own data folder inside your user profile, beside
`preferences.json`.

The file holds:

- for each network adapter seen: its identifier in Windows, its name, its DNS server
  addresses, the encryption setting and DNS-over-HTTPS address of each, whether the
  servers were set manually or supplied by the network, and whether Windows reported the
  adapter as a VPN or virtual network;
- whether DNS Guardian has looked at this PC's settings before;
- the state when Windows last reported Internet access (secured, partly secured, or not
  secured), who provided DNS then, as the app words it, and the DNS server addresses in
  use then;
- for each change noticed: the time it was seen, the adapter's settings before and after
  (the same details as above), why DNS Guardian looked at that moment (for example a
  network change or the app starting), and what is known about who made the change (DNS
  Guardian, the network, or not known).

It never holds DNS lookups, websites, or the names of Wi-Fi networks. To say once that a Wi-Fi network is new, it holds up to 200 one-way digests (SHA-256) of the saved names of the Wi-Fi networks seen with Internet access, and each Wi-Fi connection's last digest in the same file; the file of previous settings keeps the digest of the network a Wi-Fi setting was saved on: the name itself is not stored and nothing else about the network is kept. The one exception is a message: when Restore previous settings waits for another network, the helper looks the name up among the networks Windows saves and the app shows it once in that result; it is not written to any file. A digest is not a secret, though: Wi-Fi names are easy to guess, so someone who can read this file and guesses a name can check whether that network is on the list. A DNS server address
supplied by a network, such as a router's address, is a setting and is recorded.

The list is limited to the 100 most recent changes, and at most 32 adapters are remembered.
The file never leaves the PC and is removed when DNS Guardian is uninstalled. `Clear this
list` on the `History` page removes the list of changes. It keeps the settings last
seen, so that the next change is still noticed.

Notifications are shown by Windows on this PC. Nothing is sent anywhere to produce them.
Windows keeps a notification in its notification center, for up to three days or until you
clear it. Its text is the state and, where they apply, the DNS provider and the name of a
connection whose DNS settings changed or that is new. The first time DNS Guardian sees
a VPN or virtual network with its own DNS servers, and every time Windows starts or stops
preferring one (then also with the name of your connection and who answers there),
one notification says so (none is shown any more when one starts to be asked only for
some names by name-resolution rules): it holds that
adapter's name, the description of its device as Windows gives it (for example "WireGuard
Tunnel"), and whether Windows holds an encryption setting for its DNS servers. One further notification is shown once, the first
time you close the window while the app stays in the notification area: "DNS Guardian is
still running", with how to exit. It holds nothing about your DNS, and the setting for
notifications about DNS does not turn it off.

## Signs of an organization or VPN

Before it sets a DNS provider, DNS Guardian checks whether an organization or a VPN may
need this PC's DNS left as it is. For that it asks Windows whether the PC is joined to a
domain or to Microsoft Entra ID, whether a work or school account was added, whether the
PC is enrolled in device management, and whether policy or local rules set DNS servers,
DNS suffixes, or name-resolution rules.

Changed on 2026-12-10: the name-resolution rules are now read with their content. Until
then only their number was read. A rule holds names, such as `example.net`, and the DNS
servers Windows sends lookups for those names to; a VPN often sets such rules for its own
names. DNS Guardian reads them to say which connection is asked for which names, and asks
Windows which connection it would reach each rule's DNS server through. These are settings
of this PC, not a record of what you looked up. They are shown in the window (the names
on the Details page, behind a closed list) and are kept only in memory while the app runs.
They are not written to disk, not added to the change history, never put in a
notification, and not sent anywhere.

Changed on 2026-12-10, later the same day: one kind of rule is told and recorded. A rule
for every name sends every lookup to its DNS servers, whatever your connections are
set to. No new reading was added for this. When such a rule appears, when its DNS servers
change and when it is gone, a notification says so and the change history gets an entry.
Both hold the rule's DNS server addresses and nothing else of it; "every name" is not a
name of yours. Rules for particular names are still shown in the window only (changed on
2026-12-11 for rules that lead to no VPN, see below).

Changed on 2026-12-10, later again (owner's decision): the change history gets an entry
when a VPN or virtual network starts or stops being asked for some names by such rules.
The entry holds the adapter's identity and name, when it was seen, and how many names
the rules send to it, for example `"Tailscale" is now asked for 67 names by name-resolution rules.` It holds none of the names and no DNS server address. To tell a start from a
stop, the same three things (adapter, its name, the number of names) are also kept in
`dns-change-history.json` as last seen. No notification is shown for it; the notification
"A VPN is now asked for some names" was removed the same day. The names themselves are
still shown in the window only and kept only in memory.

Changed on 2026-12-11: of the name a rule is stored under, DNS Guardian now reads whether
it starts with `DNS_RESILIENCY_`, the label Windows gives rules it makes for its own use.
Only that yes or no is kept, in memory; the stored name itself is not kept, shown or
written anywhere. A rule under that label, for particular names, is described as such on
Details and is not counted as a sign of a VPN or an organization.

Changed on 2026-12-11, later the same day (owner's decision): the change history gets an
entry when a name-resolution rule for particular names appears or goes, if the rule's DNS
servers are not reached through a VPN or virtual network. This replaces "shown in the
window only" above for these rules. No new reading was added for it. The entry holds:

- every name the rule is for, and its DNS server addresses;
- whether Windows kept the rule with those set by policy or with those set on this PC, and
  the yes or no about the label `DNS_RESILIENCY_` (not the name the rule is stored under);
- when it was seen and why DNS Guardian looked at that moment.

It does not hold who made the rule, which is not known. The names are names a rule is
for: settings, like a DNS server address. They are not names that were looked up, and
they say nothing about what was looked up. They can still say something about you, for
example the name of an employer's internal network, and the history keeps them after the
rule itself is gone. That is the purpose of the entry and the reason it is described here.

To tell a rule that appears or goes from one that is still there, the rules last seen are
also kept in `dns-change-history.json`: a rule that leads to no VPN with the same details
as in an entry, and a rule that leads to a VPN or virtual network only as a one-way digest
(SHA-256) of its content, never a name. The names of rules that lead to a VPN are still
shown in the window only; the history holds how many there are, as before. `Clear this
list` removes the entries. The rules last seen stay, as the settings last seen do, and are
replaced at the next reading.

Nothing is cut to save room: an entry keeps all names of the rules it is about, up to
2,000 names for the rules of one reading, and then says how many were not kept. The whole
list keeps at most 20,000 names; past that the oldest entries go first, as they do past
100 entries. No notification is shown for these entries and no state follows from them.

Changed on 2026-12-11: these questions are asked of Windows every time DNS Guardian reads
the DNS settings (at start, at `Check again`, and after a network or DNS change). Until
then they were asked only at start, at `Check again` and before a provider is set, so
the window could show an answer that was no longer true. What is asked, what is kept and
where it goes are unchanged; nothing is asked on the network.

For everything else here, only yes, no, a count, or "unknown" is kept, and only in memory while the app runs. The
name of the domain, of the organization, and of the account are not kept or shown. Nothing
about this is written to disk, added to the change history, or sent anywhere. The result is
shown as a card on Home when signs were found and, in full, on the Technical details page.


## Connections, and where a VPN or virtual network comes from

For each connection DNS Guardian shows a card with its name, its DNS servers and their
encryption settings, and whether Windows reports Internet access for it. The last comes
from Windows' own connectivity report for that connection, the same report the app uses
for the PC as a whole. DNS Guardian does not test for it and contacts nothing to find out.

For a VPN or virtual network the card has a line `From`. It is the description of the
adapter's device as Windows reports it with the adapter, for example "WireGuard Tunnel" or
"Hyper-V Virtual Ethernet Adapter", or "Not identified" when Windows gives none. One
more thing is read for it (owner, 2026-12-10, request 16): whether Windows reports that
the adapter's device is run by WireGuard's own driver, as a yes or no. That driver
cannot carry anything unencrypted, so Home then draws the tunnel's line as encrypted.
The answer is not stored and not put in a notification. It is read without administrator
rights. Nothing else is read: no list
of running programs or services, no installed apps, no driver files, and nothing that
needs administrator rights. The adapter's name is never used to guess a product.

A third thing is read with a connection's DNS servers (owner, 2026-12-13): the address of
its default gateway, by IPv4 and IPv6, as Windows holds it. It tells the app whether a
DNS server is the router or another device on the network, and what to call the first
stop on the network where lookups go straight to a provider. The gateway only: no
address of this PC is read for it. It is shown on Details, in the row "IPv4 default
gateway" or "IPv6 default gateway" of the connection's card, and in the hover text of
Home's strip. It is not stored: no file the app writes has a place for it, which a test
checks. It is in History or a notification only where the same address is there already
as a DNS server, as a router's is on most home networks.

All of these are shown on this PC only, kept in memory while the app runs, and written nowhere:
not to the change history and not to the preferences. The one exception is the
notification above, which Windows keeps in its notification center. The change history
gained one yes-or-no value per adapter, whether it was a VPN or virtual network when it
was seen, so that History does not call a tunnel's DNS server "Your router".


## Copy on the Technical details page

The `Copy` buttons beside "DNS servers and encryption settings" and "All network
adapters" put that group's text, as shown there, on the Windows clipboard. Each does so
only when you choose it, and DNS Guardian sends the text nowhere; what you
paste it into is up to you.

## Privacy review (Milestone 9)

Done by reading the source in `src` at the end of Milestone 8. It records what was found,
not what is intended.

### Every file DNS Guardian writes

| File | Where | Written by | What is in it | Leaves the PC | What removes it |
|---|---|---|---|---|---|
| `preferences.json` | The app's own data folder in your user profile | The app | Up to seven values: show notifications; whether the introduction, the offer to start with Windows, and the notice that the app keeps running have been shown; the note of a kept change that can still be undone (its time and the connections' identifiers), with whether that note has been started; and, for the seconds a change is being checked, the note of that change (its time and which choice it was) | Never | Uninstalling DNS Guardian |
| `dns-change-history.json` | Same folder | The app | The DNS settings last seen per adapter, the last state and provider, which VPNs rules send some names to and how many (never the names), the name-resolution rules for particular names last seen (with names and DNS servers when they lead to no VPN, as a digest when they lead to one), and up to 100 changes noticed, among them rules that appeared or went, with their names and DNS servers (see "DNS change history" above) | Never | `Clear this list` removes the list of changes; uninstalling removes the file |
| `previous-dns-settings.json` | `AppThrive DNS Guardian` under the computer-wide program data folder (usually `C:\ProgramData`) | The elevated helper | The settings your connections had before the most recent change (see "Saved previous DNS settings" above) | Never | Nothing automatic. It stays after uninstall; an administrator can delete the folder |

Each file is written to a temporary file beside it first and then moved into place, so a
temporary file with the same content can exist for a moment in the same folder.

Nothing else is written. There is no log file, no crash dump of the app's own making, no
entry in the Windows event log, and no registry value written by DNS Guardian's code.

What is read from the registry, all of it without administrator rights and none of it
written:

- under the current user, `Software\Microsoft\Windows\CurrentVersion\Themes\Personalize`,
  the value `SystemUsesLightTheme`: whether the taskbar is light or dark, so that the
  notification-area icon is drawn in colors that show on it;
- under `HKEY_LOCAL_MACHINE`, `SOFTWARE\Policies\Microsoft\Windows NT\DNSClient`: the
  value `DoHPolicy` (whether a policy turns DNS over HTTPS off, on or required), and
  whether the values `NameServer`, `SearchList` and `PrimaryDnsSuffix` are set. What those
  three hold is not kept or shown;
- the entries under that key's `DnsPolicyConfig` and under
  `SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig`
  (name-resolution rules set by policy or on this PC): their number, and since 2026-12-10
  the values `Name` (the names a rule is for) and `GenericDNSServers` (the DNS servers it
  sends them to). Before that date nothing of their content was read.

Five keys under `HKEY_LOCAL_MACHINE` are watched for changes (three until 2026-12-10), so
that a change of DNS settings or of name-resolution rules is noticed without polling. No
value is read from them through the watch; Windows only signals that something under them
changed: `SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces`,
`SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces`,
`SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters`, and, added on
2026-12-10 for the rules, `SYSTEM\CurrentControlSet\Services\Dnscache\Parameters` and
`SOFTWARE\Policies\Microsoft\Windows NT\DNSClient` (when it does not exist, the nearest key
above it that does, no higher than `SOFTWARE\Policies`, so that a first DNS policy is
noticed when it appears). The DNS
settings themselves are read through Windows functions, not from the registry.

The `Start with Windows` choice is kept by Windows as the state of the package's startup task,
and the Windows settings DNS Guardian changes on request are DNS settings, through the
documented Windows API.

### Every network contact DNS Guardian makes

The source was searched for HTTP clients, web requests, sockets, TCP and UDP clients, name
lookups (`Dns.GetHostEntry` and similar) and pings. The app and the helper open no network
connection of their own. Windows makes a lookup for the app in the cases below, and in no
other. The first was added on the owner's decision of 2026-12-06 (decision 72); the others
on the owner's decisions of 2026-12-10 (decision 101). Before 2026-12-10 this section said
"one exception".

- **One test lookup after you set Quad9.** Directly after `Use Quad9` (either service) changes your
  settings, DNS Guardian asks Windows to look up one name, to learn whether the new servers
  answer at all. If nothing answers, your previous settings are put back. The name is
  Quad9's own, taken from its DNS over HTTPS address (`dns.quad9.net` or `dns10.quad9.net`).
  Windows makes the lookup as it makes any other. With the servers just set it goes to
  that provider, encrypted as configured, and the provider learns nothing it would not
  learn from your first ordinary lookup. On a PC where a VPN or another connection has DNS
  servers of its own, Windows may send it there instead, and DNS Guardian cannot tell. It happens once per change you ask for: never on a timer, never when the network
  changes, never for `Use Windows Defaults` or `Restore previous settings`. Nothing is sent to
  AppThrive. Code: `WindowsDnsAnswerCheck`, called only from `DnsChangeCoordinator.ApplyProfileAsync`.
- **One lookup of Quad9's test name (added 2026-12-10).** Quad9 documents a name that only
  Quad9 answers, `proto.on.quad9.net`, whose answer says how the lookup reached Quad9
  (encrypted over DNS over HTTPS, as plain DNS, and so on). DNS Guardian asks Windows to
  look it up at these moments and at no other (changed on 2026-12-10, later the same day:
  until then only after `Use Quad9` and when `Test` was pressed; changed again on
  2026-12-11: the `Test` button is gone, and `Check again` does the same): after `Use Quad9`
  (either service) changed your settings and the change was kept; and by itself at the first reading
  after the app starts, when you choose `Check again`, and after a network or DNS change
  when what the app observed has changed. By itself it is made only while Windows reports
  normal Internet access and only while DNS Guardian's window is open (changed on
  2026-12-13: a test that falls due while the window is not open is made when you open
  it, so nothing is looked up while the app only sits in the notification area), at most
  once in ten seconds (once a minute until that day; a change within those seconds is
  tested once, when they are over), and never on a timer: without one of those events
  nothing is looked up, however long the app runs. Windows makes the lookup through whichever
  DNS servers it uses for any lookup, with its cache bypassed. The receiver learns one
  lookup of that name, from your address as for any lookup. If Quad9 is your DNS service,
  that is Quad9. If another service is in use (your router's, your Internet provider's, a
  VPN's), that service sees the lookup of Quad9's test name, and passes it on to find that
  the name does not exist for it. The name is fixed in the program: nothing you type and
  nothing read from your PC goes into it. The answer is shown in the window and is not
  written to disk, to the history or to a notification. Nothing is sent to AppThrive.
  Where Windows has the function `DnsQueryRaw`, the same lookup is made with it, at the same
  times, so Windows can report whether the lookup left this PC unencrypted, over DNS over HTTPS
  or over DNS over TLS. The app shows that and keeps none of it; nothing else is looked up and no state, notification or history entry depends on it.
  Code: `WindowsDnsTestLookup`, called only from `Quad9ProtocolTest.RunAsync`.
- **One lookup that asks your DNS service to name itself (added 2026-12-10; it replaces,
  the same day, two lookups that involved Akamai, a third party, which are no longer
  made).** When Quad9 did not answer its test and the first stop for your lookups is on
  your local network, usually your router, DNS Guardian asks Windows to look up
  `_dns.resolver.arpa` with the record type SVCB. An Internet standard (RFC 9462, Discovery
  of Designated Resolvers) defines this question: a DNS service answers it with the name
  of its own encrypted service. It goes only to the DNS service you already use, by the
  same way as any lookup; no one else is involved, and nothing about you is in it. It is
  made with Quad9's test, at the same moments, and never otherwise. Many routers do not
  pass the question on, which is ordinary and is shown as "DNS Guardian cannot tell which
  from this PC". Of the answer DNS Guardian reads the host names and ignores everything
  else. A name on its list of providers (`docs/dns-providers.md`) gives the provider; any
  other name is shown as given. The app says the service "names itself" so, because an
  answer that arrived over an unencrypted stretch could be forged by someone on that
  stretch. The name is shown in the window and is not written to disk, to the history or
  to a notification.

What was found that could look like one, and is not:

- The DNS-over-HTTPS addresses of Quad9, Cloudflare, Google Public DNS and AdGuard appear
  as text. They are compared with what Windows reports and, for a provider being set,
  handed to Windows as a setting. DNS Guardian does not connect to them.
- Quad9's documentation address is stored with the built-in profiles as text.
- The page About names four documents: the privacy policy, the terms
  of use, the license agreement and the source code. Their addresses are fixed values
  compiled into the app (`PublishedAddresses`); none is read from a file, a setting or
  anything a user can type. Today all four have one. A document without one would show
  "(not published yet)" after its name. Once one is set, it is a link: Windows opens it in your default browser when you
  select it. DNS Guardian itself contacts none of them.
- **Links on the page Third-party licenses (added 2026-12-14).** The page, reached from
  About, shows the third-party notices, read from a file in the app's own folder. Each component has
  links to where it is published: its package on nuget.org, its licence, its project
  page (nuget.org, licenses.nuget.org, github.com, dot.net, aka.ms). Only a web address
  over https that the notices file names can be a link; Windows opens it in your default
  browser when you select it. DNS Guardian itself contacts none of them, and nothing is
  sent with the address.
- The button that opens Windows' startup settings opens the Windows Settings page
  `ms-settings:startupapps` on this PC. The link "Set it in Windows Settings" on the page
  DNS options opens `ms-settings:network` in the same way.
- **The link to Quad9's own check page (added 2026-12-11).** When DNS Guardian's own test
  says Quad9 answered, the card "Checked with Quad9" on the Details page shows a link, "See Quad9's own check page". Only when you press
  it, DNS Guardian hands the fixed address `https://on.quad9.net/` to Windows, which opens
  it in your browser. DNS Guardian makes no request to that page and never reads its
  answer. Your browser makes the request, so Quad9's web server sees it as it sees any
  visit: your address, and what your browser sends with every request. "Try another
  browser" on Details hands the same address to Windows with the request to show its own
  "Open with" chooser; Windows shows the chooser and starts what you pick there. If you
  choose "Always" in that chooser, Windows changes your default browser: that is Windows'
  own setting and your choice, not something DNS Guardian sets.
- **The links to a provider's own privacy policy (added 2026-12-21).** Where Home or Details
  names Quad9, Cloudflare, Google Public DNS or AdGuard, a line says what that provider's own
  policy states about logging IP addresses. Pressing "What the policy says" opens the quote
  from `docs/dns-providers.md`, which is inside the app, with the page's address and the day
  it was read. The quote is not fetched: the app contacts no server for it. Only when you press
  "Read the policy" does DNS Guardian hand that page's fixed address to Windows, which opens it
  in your default browser; your browser makes the request, and the provider's web server sees
  it as it sees any visit. The app cannot verify a policy and says "states".
- **The name of your default browser (added 2026-12-11).** To say where that link opens
  ("Opens on.quad9.net in Microsoft Edge."), DNS Guardian asks Windows which app opens web
  addresses, through Windows' documented default-app lookup, and shows the name it gets.
  The name is not written to disk, to the history or to a notification, and is sent
  nowhere. Nothing else is learned of any browser: DNS Guardian reads no file in a
  browser's profile or installation, no browser setting or policy, does not list the
  browsers you have, and never starts a browser by the path of its program.
  Code: `DefaultBrowserName`.
- **The names in the hosts file (added 2026-12-27).** While the page `How a lookup travels`
  is open, DNS Guardian reads the hosts file in the folder Windows' own setting names
  (`drivers\etc` by default), only to say whether it lists the example name and how many
  names it lists, and to show up to twenty of them when you point at the stop. It needs no
  administrator rights. The names are kept in memory while the page is open and are not
  written to disk, to the history or to a notification, and are sent nowhere; a file over
  8 MiB is not read. Code: `WindowsHostsFileReader`.
- The app starts one other program: its own elevated helper, installed beside it.
- The pipe between the app and the helper is local and denies access from the network.

Consequences worth stating plainly:

- Connectivity is what Windows reports. DNS Guardian sends no probe of its own.
- Its only tests of a DNS server are the lookups described above. It does not check for
  updates.
- A web page is opened only when you press a link, and then by Windows in your browser.
- After you set a provider, Windows sends your lookups to that provider. That is the
  purpose of the setting, and it is Windows doing it, not DNS Guardian.
- Quad9 is the one provider DNS Guardian sets. DNS Guardian is not connected with Quad9.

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
| No AppThrive cloud dependency for normal operation | Met. The app contacts nothing of AppThrive's. Its network contacts are the test lookup of the provider's own name after you set a provider, the lookup of Quad9's test name at the moments named there, and with it, when Quad9 did not answer behind your router, one lookup that asks your DNS service to name itself (see above). |
| No AppThrive connectivity probe | Met. Connectivity comes from Windows (`WindowsConnectivityMonitor`). |
| Logs hold configuration and application events only | Met. The only record is the DNS change history, which holds settings. |
| No telemetry by default (section 24) | Met. There is none at all. |

### Things a reader should know

- The DNS change history and the saved previous settings hold DNS server addresses. On a
  home network that is usually the router's address; at work it can be an organization's
  internal address. The files stay on the PC.
- Names of Wi-Fi networks are not recorded. Adapter names (for example "Wi-Fi") and
  hardware descriptions are.
- The administrator-only file stays behind after uninstall, because a packaged app
  cannot run code when it is uninstalled (`docs/releasing.md`).
- There is no export of any of these files. If one is added later it needs its own review.
- A Microsoft Store listing needs a privacy policy address. This document is the basis for
  it; the published text is the owner's decision (`docs/store-release.md`).
