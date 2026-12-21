# DNS Behavior

## Four user-facing states

### DNS Secured
Native Windows state reports normal Internet access and every DNS server in use is set up for encrypted lookups with no unencrypted fallback, whoever the provider is.

### DNS Partly Secured
Every DNS server in use is set up for encrypted lookups, but Windows may fall back to unencrypted DNS. Shown as potentially unsafe.

### DNS Not Secured
Native Windows state reports normal Internet access, but some DNS lookups are not set up to be encrypted, or this cannot be verified sufficiently.

### No Internet
Windows does not report normal Internet access. Detailed diagnostics may distinguish disconnected, local-only, or constrained connectivity.

## Important separation

Internet connectivity, DNS functionality, and DNS security are different concepts.

DNS Guardian lets Windows own connectivity detection. DNS Guardian owns interpretation of DNS configuration and policy verification.

## Provider switching

A provider switch is transactional: baseline, snapshot, apply, observe, verify, commit or rollback.

As built in Milestone 5: the user chooses `Use Quad9`; the app requires that Windows reports normal Internet access; the previous settings are saved; Quad9 is set with encryption required on the Wi-Fi network the PC is connected to (its own setting, not every Wi-Fi network; decision 177) and on the active Ethernet connections; Windows must report Internet access after at least 1 second (8 until owner decision 127 of 2026-12-12, 3 until decision 132 of 2026-12-13, and still 8 for `Use automatic DNS`, which has no test lookup), and the previous settings are put back if it has not by 30 seconds; then Windows is asked to look up one name, Quad9's own, and the change is kept when a DNS server answers within 8 seconds and put back when none does. A change that goes well is decided about 1 to 2 seconds after it was applied. The decision comes no later than 36 seconds after the change. `Restore previous settings` and `Use automatic DNS` are separate actions.

Quad9 without malware blocking works the same way, after a confirmation in the app. It is offered only while Quad9 is in use, as `Turn off` in the row `Malware blocking` of the Quad9 card on the page `DNS setting`; `Turn on` there sets Quad9 again, as `Use Quad9` does. DNS Guardian sets no other provider (owner decision 80). A provider set in Windows by other means is reported on, never changed.

## Between runs

Settings applied through DNS Guardian are Windows settings: they stay in place when the app is closed, across restarts, and after uninstalling. The app does not ask about them at exit and offers nothing at start (owner's revision of 2026-12-08; before it, a user could choose to be asked on exit whether to go back to automatic DNS). Starting or exiting the app never changes DNS. If the app crashes or the PC shuts down, nothing changes.

The window does not offer a change that would change nothing: on the DNS setting page a choice that is already set on every connection DNS Guardian changes says "In use", and `Restore previous settings` is offered exactly while the app's own note says that DNS Guardian made a change that was kept, has not put those settings back since, and nothing else has changed the DNS settings of the same connections since. On a fresh PC, after a declined prompt, after a change that was put back with no kept change before it, there is no such offer. A change on another adapter, or a new adapter such as a VPN, does not take it away. The note does not depend on the History page's list, which can be cleared. This only decides what is offered. The helper reads the settings itself and decides for itself.

## Automatic behavior

Observe automatically. Do not automatically rewrite DNS merely because state drift or a network change is detected.

## Captive portals and guest Wi-Fi

Treat Windows constrained/local-only connectivity as `No Internet` in the primary UI. Windows owns captive-portal detection and presentation. DNS Guardian must not continuously enforce a public DNS resolver while the network is constrained.

Some guest-network designs may depend on network-provided DNS behavior during access/authentication. DNS Guardian therefore provides a safe path back to automatic/network DNS when needed. Once Windows reports normal Internet access, a network-change event triggers a debounced DNS-security reevaluation. If DNS is no longer secure, notify once and require explicit user action to reapply the secure profile.

## State-change announcements

Network changes trigger a fresh DNS-security evaluation after debouncing. If protection remains unchanged, update silently. If the effective state changes materially, announce the change without creating a notification storm. In particular, loss of secure DNS while Internet remains available should be surfaced; ordinary loss of Internet should not be misrepresented as a DNS security incident.

## DNS configuration drift

A change from the last observed DNS configuration triggers comparison and protection reevaluation. If Internet remains available but the new state no longer meets the selected secure-DNS policy, transition to `DNS Not Secured` and notify once. Do not automatically restore the previous secure resolver solely because drift occurred.

Where attribution cannot be proven, display `Source unknown` rather than guessing.

## Notifications and the change history, as built in Milestone 6

DNS Guardian must be running, in its window or in the notification area, to notice a change
as it happens. A change made while it was not running is noticed the next time it starts.

A notification is shown when, with Internet access:

- DNS was secured or partly secured and is now not secured;
- DNS was secured and Windows is now allowed to fall back to unencrypted DNS;
- DNS becomes secured, or partly secured, after being less than that;
- DNS is still secured or partly secured, but something other than DNS Guardian changed the
  settings and a different provider now answers.

No notification is shown:

- when a check finds the same state as before, however many network changes caused checks;
- when the Internet connection is lost. That is a connection matter, not a security event.
  When the connection returns, the state is compared with the one before it was lost;
- for the first check DNS Guardian ever makes on a PC;
- for a change you made through DNS Guardian. You asked for it and its result is in the window;
- when DNS was not secured before and still is not, for example while moving between
  networks that all supply ordinary DNS;
- when `Notify me when DNS protection changes` is turned off under `Settings`. The tray icon
  and the window still show every change.

Selecting a notification opens DNS Guardian. A notification never changes DNS, and neither
does a change that was noticed: DNS Guardian does not put settings back by itself.

The History page in the window lists the changes of DNS settings that were seen,
newest first: the connection, the servers and encryption settings before and after, the
time, and what is known about who made the change. There are three answers to that:

- **Changed by DNS Guardian, at your request.** The change was seen at the end of a change
  DNS Guardian itself made on one of your Wi-Fi or Ethernet connections.
- **The network supplied different DNS servers.** The servers came from the network before
  and after, as happens when you join another network.
- **Not known.** Everything else. Windows does not tell apps which program changes DNS
  settings, so DNS Guardian never names a program and never guesses from what happened to be
  running at the time (`docs/feasibility-report.md`, "Process attribution").
