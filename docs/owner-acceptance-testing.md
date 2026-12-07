# Owner Acceptance Testing

This document is for the first installable handoff and later release candidates.

## Required handoff information

The agent must provide build/version, artifact name, CI result, installation instructions, uninstall/recovery steps, known limitations, and untested scenarios.

## First manual pass

- Install on a noncritical Windows test machine.
- Verify launch and tray behavior.
- Confirm current DNS can be inspected without UAC.
- Confirm the primary state is understandable.
- Apply Quad9 Secure and confirm elevation occurs only for mutation.
- Confirm Internet connectivity remains available after the change.
- Confirm DNS Secured appears only after required verification.
- Manually change DNS through Windows and verify drift detection/history.
- Verify unknown attribution is not guessed.
- Disconnect and reconnect networking and verify state reevaluation.
- Switch Wi-Fi and verify debounced reevaluation.
- Test sleep/resume.
- Test a VPN if available.
- Test captive/guest Wi-Fi when a suitable real network is available.
- Restore prior DNS.
- Reboot and recheck state.
- Uninstall and confirm networking remains usable.

Record defects as GitHub issues with reproduction steps and assign them back to the coding workflow.

## Milestone 0 feasibility build

This build only observes. It has no "secured" verdict and cannot change DNS. Install it with
the scripts in the test package (see its `README.txt`), then check the items automated tests
cannot:

1. **Tray icon.** After starting DNS Guardian, its icon is in the notification area (possibly
   in the overflow). Left click and right click each open a menu with `Open DNS Guardian`
   and `Exit`. Double-click opens the window. Clicking elsewhere dismisses the menu.
2. **Close to tray.** Closing the window leaves the icon; `Open DNS Guardian` brings the
   window back. `Exit` removes the icon.
3. **Elevated helper.** Press `Check elevated helper` (named `Check administrator helper`
   under Diagnostics from Milestone 1 on). Windows shows a UAC prompt naming
   DNS Guardian's helper. Approve it. Expected text: `HelperResponded: outcome Succeeded,
   helper elevated: yes`. Press it again and decline: expected `ElevationDeclinedByUser`.
   Nothing on the PC is changed either way. If the result is anything else, record the full
   text including any exit code.
4. **DNS change hint.** With the window open, change a DNS server in Windows Settings for a
   connection, then change it back. `DNS configuration change signals` should increase and
   the adapter list should show the new value without pressing `Read again`.
5. **Connectivity change.** Disconnect and reconnect the network. `Windows network status
   changes` should increase and the connectivity line should follow what Windows reports.
6. **Start with Windows.** Turn it on, sign out and in. DNS Guardian should be in the tray
   with no window. Turn it off again if not wanted.
7. **Uninstall.** Run the uninstall script and confirm networking still works.

If Administrator Protection is turned on in Windows Security, repeat step 3 and record the
result: that configuration could not be tested during development.

## Milestone 1 read-only build

This build shows what Windows reports about your connection and DNS. It still has no
"secured" or "not secured" verdict (that is Milestone 2), and it cannot change DNS. The
window is intentionally plain; visual polish is planned for Milestone 9.

All manual checks for this milestone are in the one list below. Run it once, in order, and
report the results together.

### Install

Follow the `README.txt` inside the test package. In short: extract the folder, open an
ordinary PowerShell window in it (not "Run as administrator"), and run the install script.
Do not double-click the `.msix` file: Windows shows its installer with the Install button
disabled, because the test build is signed with a temporary certificate.

Before you start, open Windows Settings > Network & internet, open your Wi-Fi or Ethernet
connection, and note the DNS servers shown there. If you have changed DNS by hand, note the
values so you can put them back after step 3.

### Checklist

1. **Status page matches Windows.** Open DNS Guardian. `Internet connection` says
   "Connected. Windows reports Internet access." `Active connection` names the Wi-Fi or
   Ethernet connection you are really using. Under `DNS servers and encryption settings`,
   the IPv4 and IPv6 server addresses are the same as in Windows Settings. Each server is
   followed by its encryption setting ("no encryption configured", "DNS over HTTPS,
   unencrypted fallback allowed", or "DNS over HTTPS required") and by where it came from
   ("Provided by the network." or "Set manually on this PC."). "none" for IPv6 is correct if
   your network has no IPv6 DNS.
2. **Adapter list is sensible.** Open `Diagnostics` and read `All network adapters`. An
   adapter is a network connection device; Windows also creates software ones. Your physical
   Wi-Fi or Ethernet adapter in use should say "Included". A physical one that is unplugged
   or switched off should say "Not in use". VPN, Hyper-V, WSL, Bluetooth, and loopback
   adapters should say "Left alone" with a reason. If any adapter looks wrong, select and
   copy its whole entry (all lines, including `Device` and `Adapter ID`) into your report.
   This matters: classification has been verified on one PC only.
3. **A DNS change shows up by itself.** Leave the DNS Guardian window open. In Windows
   Settings, change a DNS server for your connection (for example set IPv4 DNS to manual
   with `9.9.9.9`). Do not press anything in DNS Guardian. Within a few seconds the page
   should show the new server and "Set manually on this PC.", and `Last checked` should
   change. Then put your original setting back and confirm the page follows again.
4. **Disconnecting shows up.** Turn off Wi-Fi or unplug the cable. Within a few seconds
   `Internet connection` should start with "No Internet", and resting the mouse on the tray
   icon should show "DNS Guardian - No Internet (reported by Windows)". Reconnect. Both
   should return to Internet access.
5. **VPN indication (only if you have a VPN).** With no VPN connected, note what
   `VPN or virtual network` says. It may already say "Possibly in use" and name a Hyper-V or
   WSL adapter; that is expected, because it is an indication and not proof. Connect the
   VPN. The line should say "Possibly in use" and name the VPN's adapter. Some VPNs,
   Tailscale among them, direct DNS without putting DNS servers on their adapter; this
   version does not detect those and says so on the page. Either way, copy the VPN
   adapter's entry from the adapter list into your report. Disconnect the VPN.
6. **Verify now.** Press `Verify now`. The time after `Last checked` updates.
7. **Tray behaviour is unchanged.** Left click and right click on the tray icon each open a
   menu with `Open DNS Guardian` and `Exit`. Double-click opens the window. Closing the
   window leaves the icon in the tray. `Exit` removes it.
8. **Start with Windows.** Open `Settings` in the window and turn the `Start with Windows`
   switch on. The line under it should read "On. DNS Guardian will start in the notification
   area when you sign in." Sign out of Windows and sign in again. DNS Guardian should be in
   the tray with no window open. Turn the switch off again if not wanted; the line should
   then read "Off."
   Then disable DNS Guardian in Task Manager > Startup apps and click back on the DNS
   Guardian window. The switch should turn off and go grey, and the text under it (also
   shown when you rest the mouse on the switch) should explain that it can only be turned
   back on in Task Manager or Windows Settings. `Open Windows startup settings` should open
   that page. Enable it there, click back on DNS Guardian, and the switch should be usable
   again.
9. **Nothing changed your DNS.** At the end, open Windows Settings again. The DNS servers
   should be exactly what you noted before you started (after undoing your own change from
   step 3). DNS Guardian must never have changed them, and apart from the optional
   `Check administrator helper` button it must never have shown an administrator prompt.

For every item, report pass or fail. For a failure, copy the text the page shows; all of it
can be selected with the mouse.

### Known limitations of this build

- Adapter classification has been verified on one PC only.
- There is no secured/not-secured verdict yet (Milestone 2).
- This build has no notifications (added in Milestone 6) and no corporate or managed-DNS indication
  (added in Milestone 7).
- DNS changes are shown as they happen, but no history of them is recorded yet.
- A network that needs sign-in (hotel or guest Wi-Fi) is shown as "Limited" with a note that
  it may require you to sign in. If you happen to use such a network, record what the page
  showed; it is not a required check for this round.

## Milestone 2 state build

This build shows one of the four states and, where it can, who provides your DNS. It still
cannot change DNS, so to see the green and yellow states you set DNS up yourself in Windows
Settings, then put your settings back. Install as before, with the script from the test
package.

One round of checks:

1. **Starting state.** With your normal settings the window should say `DNS Not Secured`,
   with a `Why` list saying no encryption is set up for your DNS server. The tray icon
   should be a red disc with an exclamation mark, and its tooltip
   "DNS Guardian - DNS Not Secured".
2. **Secured (green).** In Windows Settings > Network & internet > your connection > DNS
   server assignment > Edit: choose Manual, turn on IPv4, set Preferred DNS `9.9.9.9` and
   Alternate DNS `149.112.112.112`, and for each set DNS over HTTPS to
   `On (automatic template)` with `Fallback to plaintext` off. Save. Within a few seconds
   the window should say `DNS Secured` and that DNS is provided by Quad9, the `Why` list
   should disappear, the tray icon should be a green disc with a check mark, and the
   tooltip should read "DNS Guardian - DNS Secured by Quad9".
3. **Partly Secured (yellow).** Edit again and turn `Fallback to plaintext` on for one
   server. The state should become `DNS Partly Secured`, described as potentially unsafe
   because Windows may fall back to unencrypted DNS. The tray icon should be a yellow disc
   with a ring. Turn fallback off again: back to green.
4. **Another provider is still secured.** Change both servers to `1.1.1.1` and `1.0.0.1`,
   DNS over HTTPS on, fallback off. The state should be `DNS Secured`, provided by
   Cloudflare.
5. **One unencrypted server is enough for red.** Set DNS over HTTPS to Off for one server.
   The state should be `DNS Not Secured`, naming that server.
6. **No Internet (gray).** With step 2's settings, disconnect the network. The state should
   be `No Internet`, the tray icon a gray disc with a bar, and the wording should treat it
   as a connection matter, not a security alarm. Reconnect: it should return to
   `DNS Secured` by itself.
7. **Restore.** Set DNS server assignment back to what it was before (usually Automatic).
   The state should return to what step 1 showed.

Nowhere should the app mention a "policy", except to explain a Windows policy set by an
organization. If any wording is confusing, copy it into your report: plain language is part
of what is being tested.

Known limitations: adding your own provider arrives in Milestone 4; no notifications in this build (added in Milestone 6); a
VPN that directs DNS without listing servers on its adapter is still not detected.

## Milestone 3 explanation build

This build adds the `Explain my DNS` button. It still cannot change DNS.

One round of checks:

1. **Open the explanation.** Choose `Explain my DNS`. A section should open under the
   buttons with "What this means", "Who answers your lookups", "Why", and "What you can
   do". With your normal settings it should say your DNS points to an address on your
   local network, usually your router.
2. **Read it as a non-technical person would.** Is anything unclear, alarming, or wrong?
   Copy any sentence you would change into your report.
3. **Technical details.** Expand `Technical details`. It should list the state, your
   connection, the DNS servers, and when it was checked.
4. **It follows changes.** Leave the explanation open and disconnect the network. The
   explanation should change to say there is no Internet and that this is a connection
   matter. Reconnect: it should change back by itself.
5. **Close it.** Choose `Explain my DNS` again. The section should close.

Optional, if you want to see the other wordings: set Quad9 with DNS over HTTPS as in the
Milestone 2 checks (green: "Nothing needs doing"), then turn fallback on (yellow: how to
turn it off). Restore your settings afterwards.

## Milestone 4 provider build

This build adds the `DNS providers` section. It still cannot change DNS: a provider is only
used to name who answers your lookups.

One round of checks:

1. **Quad9 is listed.** Open `DNS providers`. Quad9 should be listed as offered by DNS
   Guardian, with its servers and a short description.
2. **Mistakes are explained.** Choose `Add provider` with everything empty, then with a
   DNS over HTTPS address starting `http://`, then with the name `Quad9`. Each time a
   plain message should say what is wrong, and nothing should be added.
3. **Add a provider.** Add one, for example: name `AdGuard`, IPv4 `94.140.14.14` and
   `94.140.15.15`, DNS over HTTPS address `https://dns.adguard-dns.com/dns-query`. It should
   appear in the list as added by you, and a message should say nothing was changed in
   Windows.
4. **It survives a restart.** Exit DNS Guardian from the tray icon and start it again. The
   provider should still be listed.
5. **Remove it.** Choose its `Remove` button. It should disappear from the list.

Optional: with the provider added, set Windows to use its servers with DNS over HTTPS and no
fallback (as in the Milestone 2 checks). The state should read `DNS Secured` and name your
provider. Restore your settings afterwards.

## Milestone 5 safe-change build

**On a build from the Milestone 9 branch or later, read these steps with the following
changes.** The steps below were written for the Milestone 5 package.

- `Use Quad9` is now `Use Quad9 (recommended)`.
- The helper's second window (steps h and j) has `OK` and `Cancel`, not Yes and No. `Cancel`
  is the default, and the name is labelled "typed by whoever added it".
- In step h, typing `94.140.14.14` fills in the rest of AdGuard's details, IPv6 servers
  included. Keep the name `AdGuard`: another name is refused for these servers.
- After a provider is set, the result says "a test lookup was answered".
- The exit question (steps l to n) has `Yes, go back`, `No, just exit` and `Don't exit`.
- In step n the offer bar is directly under the status bar.
- Removing a provider that was confirmed shows a Windows prompt, to remove the confirmation.
- `Check administrator helper` (step a) starts with "The helper is running with
  administrator rights." and ends with the technical detail.

This is the first build that changes a Windows setting. It adds the `Change DNS` section
with `Use Quad9`, a `Use <name>` button for each provider you added, `Restore previous
settings`, `Use automatic DNS`, and the checkbox `Keep my DNS settings when DNS Guardian
is closed`.

Before you start:

- **Install the package built by CI**, not one built on the development PC. A locally built
  package contains a helper that refuses to change DNS.
- Be on your normal home Wi-Fi or Ethernet, with **no VPN connected**.
- The manual way back always exists: `Use automatic DNS` in the app, or Windows Settings >
  Network & internet > your connection > DNS server assignment > Edit > Automatic.
- If anything is unexpected, copy the exact text shown after "Technical detail:" into your
  report, with the step letter.

One round of checks:

a. **The helper is the right one.** Open `Diagnostics` and choose `Check administrator
   helper`. Approve the Windows prompt. The result should say this build of the helper is
   able to change DNS settings. If it says it will refuse, stop and report the text.
b. **Declining changes nothing.** Open `Change DNS`, choose `Use Quad9`, and answer No to
   the Windows prompt. The message should say nothing was changed, and the state should be
   as before.
c. **Use Quad9.** Choose `Use Quad9` and approve. After roughly 10 seconds the message
   should say Quad9 is now set and Windows still reports Internet access. The state should
   become `DNS Secured`, provided by Quad9, unless a VPN or another adapter is listed as a
   reason. Browsing should work. Windows Settings should show `9.9.9.9` for your connection
   with DNS over HTTPS on.
d. **Use Quad9 again.** Approve. The message should say your connections were already set
   to Quad9 and nothing was changed.
e. **Restore previous settings.** Approve. The message should say your previous settings
   were put back. The state and Windows Settings should be as they were before step c.
f. **Restore again.** Approve. The message should say there are no previous settings to put
   back.
g. **Automatic DNS and back.** Choose `Use Quad9` and approve. Then choose `Use automatic
   DNS`: a dialog should ask you to confirm; confirm and approve. The state should become
   `DNS Not Secured`. Then choose `Restore previous settings` and approve: you should be
   back on Quad9, `DNS Secured`.
h. **Add a provider and use it.** Open `DNS providers` and add AdGuard DNS: name
   `AdGuard`, IPv4 servers `94.140.14.14` and `94.140.15.15`, DNS over HTTPS address
   `https://dns.adguard-dns.com/dns-query`. Check these against what AdGuard itself
   publishes before you type them. Under `Change DNS` a `Use AdGuard` button should now
   exist. Choose it and approve the Windows prompt. A second window titled "DNS Guardian:
   confirm DNS provider" should list exactly the name and addresses you typed, with No as
   the default button. Answer Yes. After roughly 10 seconds the state should become
   `DNS Secured`, provided by AdGuard, and browsing should work.
i. **The question is asked once.** Choose `Use automatic DNS` (confirm, approve), then
   `Use AdGuard` again and approve. This time there should be no second window, and
   AdGuard should be set.
j. **Answering No changes nothing.** Add a second provider with different servers (any
   secure DNS provider you know; check its published details). Choose its `Use` button,
   approve the Windows prompt, and answer No in the second window. The message should say
   the servers were not confirmed and nothing was changed. The state should be as before.
k. **Exit with the checkbox on.** With a provider set and `Keep my DNS settings when DNS
   Guardian is closed` ticked (the default), right-click the tray icon and choose Exit.
   The app should end without a question, and Windows Settings should still show the
   provider's servers. Start the app again: no offer should appear.
l. **Exit with the checkbox off: "Don't exit".** Untick the checkbox. Choose Exit from the
   tray. A dialog should ask "Go back to automatic DNS before exiting?" with three choices.
   Choose `Don't exit`. The app should keep running and nothing should change.
m. **"No, just exit".** Choose Exit again and then `No, just exit`. The app
   should end, with the provider still set. Start the app: no offer should appear, because
   the provider is still in use.
n. **"Yes, go back", then the offer at start.** Choose Exit and then
   `Yes, go back`. Approve the Windows prompt. After roughly 10 seconds the app
   should end. Windows Settings should show automatic DNS. Start the app again: the state
   should be `DNS Not Secured`, nothing should have been changed, and a bar near the top
   should offer `Use <provider>`. Choose it and approve: the provider should be set again,
   without the second window.
o. **Closing the offer.** Repeat the exit of step n, start the app, and close the offer
   bar with its X. It should not come back until the app is started again.
p. **Back to the default.** Tick the checkbox again and choose Exit: no question.
q. **Finish where you want to stay.** Leave a provider on, or use `Use automatic DNS` to
   return to your router's DNS. Either is fine. With the checkbox ticked, the setting
   stays when the app is closed and if you uninstall DNS Guardian.

Also worth a look while you do this: is every message understandable without knowing what
DNS is? Copy any sentence you would change.

Optional and more involved. These two have not been tested on any machine, and must be
before a public release, but they are not needed to accept this milestone:

- **Windows Administrator Protection.** Turn it on (Windows Security > Account protection,
  on Windows versions that have it; it needs a restart), then repeat steps a, c and e.
- **Standard account.** Sign in to a Windows account that is not an administrator, install
  the package there, and repeat steps a, c and e, entering an administrator's name and
  password at the prompt.

Not possible to check by hand without special equipment: the automatic rollback when
Windows loses Internet access after a change. It is covered by automated tests against a
simulated system only.

Known limitations: the second window for a provider you added protects you only if you
read it, so answer No whenever it appears without your having pressed a `Use` button; with
the checkbox off, nothing is asked and nothing changes when the app is ended by a crash,
by Windows, or by shutting down the PC; a DNS server set for one Wi-Fi network in Windows Settings may override
what the app sets, which the app then reports; no notifications in this build (added in Milestone 6); no
organization or VPN checks before a change in this build (added in Milestone 7), so do not
use `Use Quad9` on a work PC that needs its company DNS.

## Milestone 6 monitoring build

This build notices changes of DNS settings while it runs and between runs. It adds
notifications, the `Recent DNS changes` list, and under `Settings` the checkbox `Notify me
when DNS protection changes` with a `Show a test notification` button. It never puts a
setting back by itself: it reports.

Before you start:

- **Install the package built by CI.** Run the Milestone 5 round first if you have not yet;
  this round uses `Use Quad9`.
- Be on your normal home Wi-Fi or Ethernet, with **no VPN connected**, and with Windows Do
  Not Disturb off.
- "Windows Settings" below means Settings > Network & internet > your connection > DNS
  server assignment > Edit. Choosing `Automatic (DHCP)` there and saving is the change
  "made outside DNS Guardian" these steps use.
- Keep DNS Guardian running in the notification area unless a step says to exit.
- Start with DNS on automatic: if a provider is set, choose `Use automatic DNS` first.

One round of checks:

a. **Test notification.** Open `Settings` and choose `Show a test notification`. A
   notification titled "DNS Guardian test notification" should appear. Close the DNS
   Guardian window, choose the button again first if the notification has gone, and select
   the notification: the window should open.
b. **Your own change is not announced.** Open `Change DNS`, choose `Use Quad9` and approve.
   The state should become `DNS Secured`. No notification should appear. Open `Recent DNS
   changes`: the newest entry should describe your connection changing to Quad9 and end
   with "Changed by DNS Guardian, at your request."
c. **A change made outside DNS Guardian is announced once.** In Windows Settings set DNS
   back to `Automatic (DHCP)` and save. Within about ten seconds one notification titled
   "DNS Not Secured" should appear, naming your connection. The tray icon and the window
   should show `DNS Not Secured`. `Recent DNS changes` should have a new entry that ends
   with "What made this change is not known. Windows does not tell apps which program
   changes DNS settings." and names no program.
d. **Nothing is put back.** Wait a minute, and choose `Verify now` a few times. Windows
   Settings should still show automatic DNS, the state should still be `DNS Not Secured`,
   and no second notification should appear.
e. **Secured again.** Choose `Use Quad9` and approve. No notification (it is your own
   change). The state should be `DNS Secured`.
f. **Losing the connection is not a security event.** Turn Wi-Fi off, or unplug the cable,
   wait until the state shows `No Internet`, and reconnect. The state should return to `DNS
   Secured`. No notification should appear at any point. (If you have both Wi-Fi and
   Ethernet and the other one takes over with ordinary DNS, a "DNS Not Secured"
   notification is correct.)
g. **A change made while DNS Guardian is closed.** Choose Exit from the tray icon. In
   Windows Settings set DNS to `Automatic (DHCP)` and save. Start DNS Guardian. Shortly
   after it starts, one "DNS Not Secured" notification should appear, and `Recent DNS
   changes` should have a new entry of unknown origin. Nothing should have been changed
   back.
h. **Notifications off.** Choose `Use Quad9` and approve. Under `Settings` untick `Notify me
   when DNS protection changes`. In Windows Settings set DNS to `Automatic (DHCP)` again.
   No notification should appear, but the tray icon should change to `DNS Not Secured`
   within about ten seconds and `Recent DNS changes` should have a new entry. `Show a test
   notification` should still show one. Tick the checkbox again.
i. **Clear the list.** Under `Recent DNS changes` choose `Clear this list`. The list should
   say no changes have been seen yet, and the button should be disabled. Make one more
   change (for example `Use Quad9`): it should appear as the only entry.
j. **Finish where you want to stay.** Leave Quad9 on, or use `Use automatic DNS`.

Also worth a look: is each notification and each history entry understandable without
knowing what DNS is? Copy any sentence you would change.

Optional:

- **Sleep and wake.** Put the PC to sleep for a minute and wake it. A few seconds later
  `Last checked` in the window should show a new time, and under `Diagnostics` the last
  check should read "made because the PC woke from sleep" or "made because Windows reported
  a network change" (whichever signal arrived first). No notification should appear if the
  state is the same as before.
- **Recovery is announced.** With DNS on `Automatic (DHCP)`, set Quad9 with DNS over HTTPS
  on in Windows Settings by hand. A brief notification should say DNS is now secured.

Could not be tested automatically, so these steps are the first time they run: the
notification as Windows shows it; selecting it; a real change of DNS settings being
noticed while the app runs and at the next start; waking from sleep; the `Recent DNS
changes` list and the new settings in the window.

Known limitations: DNS Guardian must be running to notice a change as it happens, so turn
on `Start with Windows` if you want that after every sign-in; a notification appears two to
ten seconds after a change, not instantly; in builds before Milestone 9 a notification is
gone after a few seconds and is not kept in the Windows notification center (changed in
Milestone 9, step g5 there); Windows does not say which
program changed DNS, so changes DNS Guardian did not make are "not known" unless the
network supplied the servers; the first check ever made on a PC is not announced; no
organization or VPN checks before a change in this build (added in Milestone 7), so do not
use `Use Quad9` on a work PC that needs its company DNS.

## Milestone 7 organization and VPN build

This build looks for signs that an organization or a VPN may need your DNS left as it is,
shows them, and asks you to confirm before it sets a provider when it finds any. It never
blocks you and never changes anything by itself.

Install as for Milestone 1. All checks are in the one list below.

a. **The page matches the PC.** Under `Organization or VPN` on the main page, read the
   text. On a personal PC with no VPN it should say no sign was found. Open `Diagnostics`,
   `Signs of an organization`: domain, Microsoft Entra ID and device management should
   match what you know about this PC. Report any line that is wrong.
b. **No signs, no extra question.** If step a showed no sign: open `Change DNS` and choose
   `Use Quad9`. The Windows approval prompt should appear straight away, with no DNS
   Guardian question before it. (You may decline the Windows prompt.)
c. **A sign, a question.** Connect a VPN, or use a PC that shows a sign in step a. Choose
   `Verify now`; `Organization or VPN` should now list the sign. Choose `Use Quad9`. A
   dialog titled `Change DNS to Quad9 on this PC?` should explain the risk and list what
   was found, with `Cancel` highlighted as the default.
d. **Cancel changes nothing.** Choose `Cancel`. No Windows prompt should appear, the result
   text should say `Nothing was changed.`, and the DNS servers shown should be as before.
e. **Change anyway proceeds.** Choose `Use Quad9` again, then `Change anyway`. The
   Windows approval prompt should appear, and the change should then go as in Milestone 5.
f. **Going back is never questioned.** With the sign still present, choose `Restore
   previous settings`, and later `Use automatic DNS`. Neither should show the organization
   or VPN dialog. (`Use automatic DNS` still shows its own short confirmation.)
g. **A provider you added.** If you added one, its `Use <name>` button should show the same
   dialog, with its name, while a sign is present.
h. **Wording.** Does the text read as advice, without calling your VPN or its DNS unsafe?
   Copy any sentence you would change.

Could not be tested automatically or on real hardware: a domain-joined, Entra-joined or
Intune-enrolled PC; DNS settings made by Group Policy; the dialog itself. If you have
access to a work PC, step a there is the most useful check, but do not change its DNS
without your IT support's agreement.

Known limitations: the question is advice, and you can always choose to go on; a VPN or
virtual adapter with its own DNS servers (Hyper-V and WSL can create one) causes the
question every time; a VPN that directs DNS without its own adapter or rules is not found;
DNS suffixes and private DNS server addresses are deliberately not treated as signs; split
DNS is outside this version.

## Milestone 8 well-known providers build

One short round. Nothing here changes DNS until step d.

a. Open `DNS providers`. In `IPv4 DNS server` type `1.1.1.1` and press Tab. Expected: the name `Cloudflare`, the second IPv4 server, both IPv6 servers and the DNS over HTTPS address are filled in, and a note says where they came from.
b. Clear the form fields, type a name of your own first, then `8.8.8.8`, and press Tab. Expected: your name is kept, the rest is filled in, and `Add provider` then refuses with "Use the name Google Public DNS".
c. Type `9.9.9.9` and press Tab. Expected: a note that Quad9 is already offered; nothing is filled in.
d. Fill the form for Cloudflare as in step a and choose `Add provider`. Expected: Cloudflare is listed as added by you, and `Use Cloudflare` appears under `Change DNS`. Using it behaves like any provider you added (Windows prompt, then the confirmation window the first time).
e. Remove Cloudflare again if you do not want it listed.
f. Before typing anything, read the `Add a provider` form. Expected: no provider other than Quad9 is named anywhere in it.
g. In `DNS over HTTPS address` type `https://dns.google/dns-query` and press Tab. Expected: the name and all four servers are filled in.
h. Type `9.9.9.10` in `IPv4 DNS server` and press Tab. Expected: a note that Quad9 is already offered, with and without malware blocking; nothing is filled in.
i. Under `Change DNS`, read the text beside `Use Quad9 (recommended)` and `Use Quad9 without malware blocking`. Expected: it is clear that the second gives up the blocking of malicious sites and nothing else.
j. Choose `Use Quad9 without malware blocking`. Expected: a dialog that says what you lose, with `Cancel` as the default (since Milestone 9); after `Use without blocking`, the Windows prompt, then the status names `Quad9 (no malware blocking)` and stays green. `Use Quad9 (recommended)` or `Restore previous settings` takes you back.
k. Type `94.140.14.14` in `IPv4 DNS server` and press Tab. Expected: the name `AdGuard`, the second IPv4 server, both IPv6 servers and its DNS over HTTPS address are filled in.

Not tested by hand before this round: the form fill and the buttons above.

## Milestone 9 release-hardening build

One round. Steps a to h change nothing on the PC. Steps i to m show a Windows prompt.

Keyboard and layout

a. Start DNS Guardian and look at the taskbar button and Alt+Tab. Expected: the title names the state, for example `DNS Guardian - DNS Secured`.
b. Without the mouse, press Tab through the whole window and open each section with Space or Enter. Expected: every button and field can be reached, the focus rectangle is always visible, and nothing traps the focus.
c. Make the window as narrow and as short as it goes. Expected: it stops at about 420 by 400, the `Add a provider` form shrinks with it, and nothing is cut off sideways.
d. In Windows Settings, Accessibility, Text size, set 200% or more and look at the window and at one dialog (`Use automatic DNS`, then `Cancel`). Expected: text wraps, and the dialog's buttons are readable. Set the text size back.
e. Turn on a contrast theme (Settings, Accessibility, Contrast themes). Expected: all text, the state bar and the focus rectangle remain visible. Turn it off again.
f. Right-click the tray icon. Expected: `Open DNS Guardian` in bold and `Exit`; with the menu open, the O and X keys choose them. The icon is sharp.
g. Under `Settings`, choose `Exit DNS Guardian`, then `Don't exit`. Expected: the same question as Exit in the tray menu, and the app keeps running.

Who answers your lookups (status line)

g2. With Windows on automatic DNS (choose `Use automatic DNS` if it is not), read the status. Expected: `DNS Not Secured`, and after the first sentence: "Your DNS settings point to <address> on your local network. That is usually your router, which passes your lookups on to a DNS service chosen by your Internet provider or by whoever set up the network." No provider is named that DNS Guardian cannot know.
g3. In Windows Settings, set the connection's DNS by hand to `8.8.8.8` with DNS over HTTPS off, and choose `Verify now`. Expected: `DNS Not Secured`, and "Your DNS settings point to Google Public DNS." Then set `208.67.222.222` the same way. Expected: "Your DNS settings point to 208.67.222.222, which DNS Guardian does not recognize. That does not mean it is unsafe: DNS Guardian only knows a few providers by name."
g4. In Windows Settings, set DNS by hand to `1.1.1.1` and `1.0.0.1` with DNS over HTTPS on (automatic template), and choose `Verify now`, with Cloudflare not in the app's list. Expected: `DNS Secured`, "provided by Cloudflare", followed by "Cloudflare is not in DNS Guardian's list of providers. It was set outside DNS Guardian, or removed from the list afterwards." Add Cloudflare in `DNS providers`: the extra sentence goes away. Set DNS back to automatic in Windows Settings when done.

Notifications that stay

g5. Under `Settings`, choose `Show a test notification`. Expected: a notification with the button `Open DNS Guardian`. Let it leave the screen without touching it, then open the Windows notification center (Win+N). Expected: the notification is listed there under DNS Guardian. Close the DNS Guardian window (the app stays in the tray) and select the notification in the list. Expected: the window opens. Show another test notification, exit DNS Guardian from the tray menu, and select that notification in the list. Expected: DNS Guardian starts and shows its window, with no Windows approval prompt and no change to DNS.

Screen reader

h. Start Narrator (Ctrl+Win+Enter) and choose `Verify now`. Expected: Narrator says the state when it changes, not on every check. Move by heading (H): `Signs of an organization`, `Add a provider` and the other sub-headings are found. In `Add a provider`, type `9.9.9.9` and press Tab: the note is spoken. Stop Narrator.

Changes (Windows prompt)

i. Choose `Use Quad9 without malware blocking`. Expected: a dialog that says what you lose, `Cancel` as the default. Choose `Cancel`: nothing happens and no Windows prompt appears.
j. Under `DNS providers`, choose `Forget confirmed providers` and approve the Windows prompt. Expected: "Confirmed providers were forgotten ... No DNS setting was changed", and the status at the top does not change.
k. Add a provider of your own (for example Cloudflare, by typing `1.1.1.1`) and choose `Use Cloudflare`. Expected: after the Windows prompt, a window from the helper with `OK` and `Cancel`, the name labelled "typed by whoever added it", and the servers. Press the Y key: nothing happens. Choose `Cancel`: nothing is changed.
k2. Choose `OK` in that window this time and keep the change. Then choose `Use Quad9 (recommended)` to go back, and choose `Remove Cloudflare`. Expected: a Windows prompt, then "Its confirmation was removed too". Add Cloudflare again and use it: the helper's window with `OK` and `Cancel` appears again. Choose `Cancel`, and remove Cloudflare: this time no Windows prompt, and the message is only "Cloudflare was removed from this list. No DNS setting was changed." (On a PC that ran a build before 0.1.1044, the first removal after the update can still show the prompt once.)
k2b. Add Cloudflare again, use it (choose `OK`), and while it is set choose `Remove Cloudflare`. Expected: a dialog "Windows is using Cloudflare now" that says DNS will be switched to Quad9, with `Cancel` as the default. `Cancel`: Cloudflare stays listed and set. Again, with `Switch and remove`: after the Windows prompts the status names Quad9 and Cloudflare is gone from the list. The same question appears for `Forget confirmed providers` while a provider you added is set.
k3. Add a provider whose servers do not answer (name `No Answer Test`, DNS servers `203.0.113.55, 203.0.113.56`, DNS over HTTPS address `https://dns.example.com/dns-query`) and use it, choosing `OK` in the helper's window. Expected: within about 20 seconds, "The servers of No Answer Test did not answer a test lookup, so DNS Guardian put your previous settings back", and the status is as before. Remove the provider.
k4. In `Add a provider`, enter the DNS over HTTPS address `https://203.0.113.53/dns-query`. Expected: refused, with a sentence that a numeric address is not accepted there.
l. In `Add a provider`, try the name `Quad9 Secure` with servers and a DNS over HTTPS address that are not Quad9's. Expected: refused, with a sentence that says a name with Quad9 in it needs an address ending in `quad9.net`. Try a name with an accented letter. Expected: refused, with the list of allowed characters.
l2. Type the name `My Home DNS` and the DNS server `8.8.8.8`, press Tab so that the rest is filled in, click back into the DNS server field, and then click `Add provider` with the mouse. Expected: "These DNS servers belong to Google Public DNS. Use the name Google Public DNS." Nothing is added. Clear the form.
l3. With `Keep my DNS settings when DNS Guardian is closed` unticked: choose `Use Quad9 (recommended)`, then `Use automatic DNS`, then `Restore previous settings` (Quad9 is back). Choose Exit. Expected: the question "Go back to automatic DNS before exiting?", as after `Use Quad9 (recommended)`. Choose `Don't exit`.
l4. Exit DNS Guardian (tray menu, `Exit`; answer `No, just exit` if asked). Open Event Viewer, `Windows Logs`, `Application`. Expected: no `Application Error` entry for `DnsGuardian.App.exe` at the time of the exit. Start DNS Guardian again.
l5. Tab through the whole window once more. Expected: after the last control the focus goes back to the first; there is no stop at which nothing shows the focus.
m. Start a change with the keyboard (Tab to `Use Quad9 (recommended)`, Enter) and complete it. Expected: progress is shown under `Change DNS`, and afterwards the focus is back on the button you pressed.

Not tested by hand before this round: everything above. Tested only by reading the running window through Windows' accessibility interface: that build 0.1.1031.0 starts and shows the state.

Not built in this milestone, and why: visual polish beyond the plain layout; `Support this project` (needs the owner's link); the confirmation window on a separate desktop (deferred by the owner, decision 69); testing with Windows Administrator Protection and a standard user account (needs a second account and a person at the prompts).
