# Troubleshooting Design

Troubleshooting is state-driven and must not require understanding DNS terminology.

Primary conditions:

- DNS Secured
- DNS Partly Secured
- DNS Not Secured
- No Internet

Detailed diagnostics should explain Windows connectivity state, active adapter, configured resolver, encryption state, VPN/managed signals, last change transaction, and rollback outcome.

Never advise the user that a problem was fixed unless the relevant state was actually re-observed and verified.

## Captive portal guidance

When Windows reports constrained/local-only connectivity after joining guest Wi-Fi, explain that sign-in or acceptance of network terms may be required. Do not label the condition as a DNS attack. If DNS Guardian is configured with a public resolver and the network cannot complete access, offer an explicit safe option to temporarily return the active adapter to automatic/network-provided DNS.

## Network-change diagnostics

Diagnostics should record non-sensitive state transitions needed to explain behavior: Windows connectivity category, previous and new DNS Guardian primary state, reevaluation reason, and whether a user notification was emitted or suppressed. Do not log DNS queries or browsing domains.

## DNS change history

When DNS settings change, diagnostics should show the previous and current DNS configuration, time, adapter, protection-state impact, whether DNS Guardian initiated the change, and attribution confidence if evidence exists. Prefer `Source unknown` over unsupported causal claims.

## If the Internet stops working after a DNS change

DNS Guardian puts your previous settings back by itself when Windows stops reporting
Internet access after a change. If browsing still does not work, try these in order:

1. In DNS Guardian, open `Change DNS` and choose `Restore previous settings`.
2. If that does not help, choose `Use automatic DNS`. Your connections then take their DNS
   servers from the network, as a new PC does.
3. Without DNS Guardian: Windows Settings > Network & internet > your connection (Wi-Fi or
   Ethernet) > DNS server assignment > Edit > Automatic (DHCP) > Save.
4. Last resort, for administrators, in an elevated terminal (replace `Wi-Fi` with the name
   of your connection):

       netsh interface ip set dns name="Wi-Fi" source=dhcp
       netsh interface ipv6 set dnsservers name="Wi-Fi" source=dhcp

DNS settings applied through DNS Guardian are ordinary Windows settings. Uninstalling the
app does not remove them; use step 2 or 3 first if you want them gone.

## I want a provider other than Quad9

DNS Guardian sets Quad9 and no other provider. To use another one, set it in Windows:
Settings > Network & internet > your connection > `DNS server assignment` > `Edit` >
`Manual`, enter the provider's servers, and choose `On (manual template)` for DNS over
HTTPS with the address the provider publishes. DNS Guardian then reports on it as on any
other: `DNS Secured` when lookups are encrypted with no unencrypted fallback, and the
provider's name when it recognizes the servers. For a recognized provider the status adds
that it was not set by DNS Guardian.

Earlier preview builds had `Add a provider` and a second window that asked to confirm a
provider's servers. Both were removed.

The app waits five minutes for your answer. If you answer later, the app reports that it
could not confirm what happened, and any change is put back.

## DNS Guardian asks a question when I exit, or offers a provider when it starts

This happens only when `Keep my DNS settings when DNS Guardian is closed`, under `Change
DNS`, is turned off. On exit the app asks whether to go back to automatic DNS. After the
next start it offers to set your provider again. Nothing changes unless you accept, and
Windows asks for approval each time. Turn the checkbox back on to keep your settings in
place and not be asked.

If the app was closed by a crash, by Windows, or by shutting down the PC, it could not
ask, and your DNS settings are as they were.

## DNS Guardian asks me to confirm every time I set a provider

Before it sets a provider, DNS Guardian looks for signs that an organization or a VPN may
need your DNS left as it is. When it finds one, it asks first, every time. `Organization or
VPN` on the main page lists what it found. Common causes on a personal PC:

- a VPN is connected and uses its own DNS servers;
- a virtual network adapter with its own DNS servers is active, as Hyper-V, WSL or a
  virtual machine product can create;
- a work or school account was added to the PC (Windows Settings > Accounts > Access work
  or school);
- a VPN product left name-resolution rules on the PC.

On a personal PC these are usually harmless and you can choose `Change anyway`.
Lookups that go through the VPN keep using the VPN's DNS. On a PC your employer or school
runs, ask your IT support first. `Restore previous settings` and `Use automatic DNS` are
never questioned this way.

## Work websites or file shares stopped working after changing DNS

An organization often uses its own DNS servers so that internal names resolve. A public
provider does not know those names. Open DNS Guardian, then `Change DNS`, and choose
`Restore previous settings`. If that is not available, choose `Use automatic DNS`. If the
PC is run by your organization, tell your IT support what was changed.

## No notification appeared

Check these in order:

1. Open `Settings` in DNS Guardian and choose `Show a test notification`. If the test
   appears, notifications work on this PC and the rest of this list explains why a
   particular change was not announced.
2. If the test does not appear, look in Windows: Settings > System > Notifications. Do Not
   Disturb must be off, and notifications must be allowed for DNS Guardian.
   A notification you missed is kept in the Windows notification center (Win+N).
3. `Notify me when DNS protection changes` must be ticked under `Settings` in DNS Guardian.
4. DNS Guardian must be running, in its window or in the notification area. A change made
   while it was not running is announced when it next starts.
5. Some changes are not announced on purpose: a change you made through DNS Guardian;
   losing the Internet connection; the very first check on a PC; and a check that finds the
   same state as before, such as moving between networks that all supply ordinary DNS.

The tray icon and the window always show the current state, with or without a notification.
`Recent DNS changes` lists what was noticed.

The window and the tray icon follow a change within a moment. A notification is shown
about one to four seconds after it, because DNS Guardian waits for Windows to finish
writing the change before it tells you about it.

## The history says the origin of a change is not known

That is the normal answer. Windows does not tell apps which program changes DNS settings,
so DNS Guardian cannot name one and does not guess. It says more only in two cases: the
change was its own, made at your request, or the network supplied different servers, as
happens when you join another network. A VPN, security software, Windows Settings, or you
yourself changing DNS all appear as "not known".

## "This build of the helper will refuse to change DNS settings"

Shown by `Check administrator helper`, or as the technical detail of a change that could not
be made. The part of DNS Guardian that changes settings only does so when it was built the
protected way (compiled to native code) and is running from the installed app's folder. The
message says which of the two is missing. The usual cause is a package built on a PC
without the C++ build tools. Install the package built by CI instead.

## Every DNS change is refused, and the message names the folder under ProgramData

DNS Guardian keeps your saved previous settings in `C:\ProgramData\AppThrive DNS Guardian`
and uses that folder only when it belongs to administrators and nobody else can change it.
If another program or user created the folder first, DNS Guardian refuses to change DNS
rather than trust it. To recover: as an administrator, look at what is in the folder,
delete the folder, and try again. DNS Guardian then creates it correctly.

## "The servers of ... did not answer a test lookup"

After you set a provider, DNS Guardian has Windows look up one name through the new servers.
When nothing answers within a few seconds, it puts your previous settings back, so that you
are not left without working lookups. Try again later. A network that blocks encrypted DNS
to Quad9 has the same effect; on such a network `Use automatic DNS` keeps working.

## Registry entries for a provider stay after going back to automatic DNS

After `Use automatic DNS` or `Restore previous settings`, Windows keeps the DNS over HTTPS
entry for each server address the provider had, under
`HKLM\SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters\{adapter}\DohInterfaceSettings`.
They are not in use, because those servers are no longer set, and Windows Settings does not
show them. DNS Guardian leaves them (decision 73). An entry would only matter if the same
server address were set again, and it would then turn encryption on for it.
