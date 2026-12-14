# Owner Acceptance Testing

This document is for the first installable handoff and later release candidates. The window was redesigned after Milestone 9: for the current window use the last section, "Redesign build", which also says where the things named in the older sections are now.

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
   (As this build was. What the icon does now is in step j of the redesign build.)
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
   window leaves the icon in the tray. `Exit` removes it. (As this build was. What the
   icon does now is in step j of the redesign build.)
8. **Start with Windows.** Open `Settings` in the window and turn the `Start with Windows`
   switch on. The line under it should read "DNS Guardian will start in the notification
   area when you sign in." (Builds before the redesign start the line with "On." or
   "Off.") Sign out of Windows and sign in again. DNS Guardian should be in the tray with
   no window open. Turn the switch off again if not wanted; the line should then read
   "DNS Guardian starts only when you open it."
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
   server. The state should become `DNS Partly Secured`, described as not fully private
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

Known limitations: no notifications in this build (added in Milestone 6); a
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

**Since owner decision 80 (2026-12-07) DNS Guardian sets Quad9 only.** Adding a provider
of your own, which this build introduced, was removed. Only step 1 is left.

This build adds the `DNS providers` section. It still cannot change DNS.

One round of checks:

1. **Quad9 is listed.** Open `DNS providers`. Quad9 should be listed, with its servers and
   a short description. (Since Milestone 8, `Quad9 (no malware blocking)` is listed too.)

Step 2: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step 3: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step 4: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step 5: removed with owner decision 80 (DNS Guardian sets Quad9 only).

Optional: set Windows to use another secure provider's servers with DNS over HTTPS and no
fallback (as in the Milestone 2 checks, step 4). The state should read `DNS Secured` and
name the provider when DNS Guardian recognizes it. Restore your settings afterwards.

## Milestone 5 safe-change build

**On a build from the Milestone 9 branch or later, read these steps with the following
changes.** The steps below were written for the Milestone 5 package.

- `Use Quad9` is now `Use Quad9 (recommended)`.
- Steps h, i and j are gone: DNS Guardian sets Quad9 only (owner decision 80), so there is
  no provider to add, no `Use <name>` button and no second window from the helper.
- After Quad9 is set, the result says "a test lookup was answered".
- The exit question (steps l to n) has `Yes, go back`, `No, just exit` and `Don't exit`.
- In step n the offer bar is directly under the status bar.
- `Check administrator helper` (step a) starts with "The helper is running with
  administrator rights." and ends with the technical detail.

This is the first build that changes a Windows setting. It adds the `Change DNS` section
with `Use Quad9`, `Restore previous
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
   should say Quad9 is now set and that Windows reported Internet access after the change. The state should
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
Step h: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step i: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step j: removed with owner decision 80 (DNS Guardian sets Quad9 only).
k. **Exit with the checkbox on.** With Quad9 set and `Keep my DNS settings when DNS
   Guardian is closed` ticked (the default), right-click the tray icon and choose Exit.
   The app should end without a question, and Windows Settings should still show
   Quad9's servers. Start the app again: no offer should appear.
l. **Exit with the checkbox off: "Don't exit".** Untick the checkbox. Choose Exit from the
   tray. A dialog should ask "Go back to automatic DNS before exiting?" with three choices.
   Choose `Don't exit`. The app should keep running and nothing should change.
m. **"No, just exit".** Choose Exit again and then `No, just exit`. The app
   should end, with Quad9 still set. Start the app: no offer should appear, because
   Quad9 is still in use.
n. **"Yes, go back", then the offer at start.** Choose Exit and then
   `Yes, go back`. Approve the Windows prompt. After roughly 10 seconds the app
   should end. Windows Settings should show automatic DNS. Start the app again: the state
   should be `DNS Not Secured`, nothing should have been changed, and a bar near the top
   should offer to set Quad9 again. Choose it and approve: Quad9 should be set again.
o. **Closing the offer.** Repeat the exit of step n, start the app, and close the offer
   bar with its X. It should not come back until the app is started again.
p. **Back to the default.** Tick the checkbox again and choose Exit: no question.
q. **Finish where you want to stay.** Leave Quad9 on, or use `Use automatic DNS` to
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

Known limitations: with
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
   back to `Automatic (DHCP)` and save. Within about four seconds one notification titled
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
   within about four seconds and `Recent DNS changes` should have a new entry. `Show a test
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
on `Start with Windows` if you want that after every sign-in; a notification appears one to
four seconds after a change (two to ten in builds before 0.1.1049.0); in builds before Milestone 9 a notification is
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
Step g: removed with owner decision 80 (DNS Guardian sets Quad9 only).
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

**Since owner decision 80 (2026-12-07) DNS Guardian sets Quad9 only.** The `Add a
provider` form, which this build filled in for well-known providers, was removed. Steps i
and j are left. Well-known providers are still named in the status when Windows is set to
them (Milestone 9, steps g3, g4 and o).

One short round. Step j changes DNS.

Step a: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step b: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step c: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step d: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step e: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step f: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step g: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step h: removed with owner decision 80 (DNS Guardian sets Quad9 only).
i. Under `Change DNS`, read the text beside `Use Quad9 (recommended)` and `Use Quad9 without malware blocking`. Expected: it is clear that the second gives up the blocking of malicious sites and nothing else.
j. Choose `Use Quad9 without malware blocking`. Expected: a dialog that says what you lose, with `Cancel` as the default (since Milestone 9); after `Use without blocking`, the Windows prompt, then the status names `Quad9 (no malware blocking)` and stays green. `Use Quad9 (recommended)` or `Restore previous settings` takes you back.
Step k: removed with owner decision 80 (DNS Guardian sets Quad9 only).

Not tested by hand before this round: the buttons above.

## Milestone 9 release-hardening build

One round. Steps a to h change nothing on the PC, except that g3 and g4 ask you to change DNS in Windows Settings yourself. Steps i to m show a Windows prompt. Steps n to p check that DNS Guardian sets Quad9 only (owner decision 80).

Keyboard and layout

a. Start DNS Guardian and look at the taskbar button and Alt+Tab. Expected: the title names the state, for example `DNS Guardian - DNS Secured`.
b. Without the mouse, press Tab through the whole window and open each section with Space or Enter. Expected: every button and field can be reached, the focus rectangle is always visible, and nothing traps the focus.
c. Make the window as narrow and as short as it goes. Expected: it stops at about 420 by 400, and nothing is cut off sideways.
d. In Windows Settings, Accessibility, Text size, set 200% or more and look at the window and at one dialog (`Use automatic DNS`, then `Cancel`). Expected: text wraps, and the dialog's buttons are readable. Set the text size back.
e. Turn on a contrast theme (Settings, Accessibility, Contrast themes). Expected: all text, the state bar and the focus rectangle remain visible. Turn it off again.
f. Right-click the tray icon. Expected: `Open DNS Guardian` in bold and `Exit`; with the menu open, the O and X keys choose them. The icon is sharp. (As this build was. What the icon does now is in step j of the redesign build.)
g. Under `Settings`, choose `Exit DNS Guardian`, then `Don't exit`. Expected: the same question as Exit in the tray menu, and the app keeps running.

Who answers your lookups (status line)

g2. With Windows on automatic DNS (choose `Use automatic DNS` if it is not), read the status. Expected: `DNS Not Secured`, and in the status text: "Your DNS settings point to <address> on your local network. That is usually your router, which passes your lookups on to a DNS service chosen by your Internet provider or by whoever set up the network." No provider is named that DNS Guardian cannot know.
g3. In Windows Settings, set the connection's DNS by hand to `8.8.8.8` with DNS over HTTPS off, and choose `Verify now`. Expected: `DNS Not Secured`, and "Your DNS settings point to Google Public DNS." Then set `208.67.222.222` the same way. Expected: "Your DNS settings point to 208.67.222.222, which DNS Guardian does not recognize. That does not mean it is unsafe: DNS Guardian only knows a few providers by name."
g4. In Windows Settings, set DNS by hand to `1.1.1.1` and `1.0.0.1` with DNS over HTTPS on (automatic template), and choose `Verify now`. Expected: `DNS Secured`, "provided by Cloudflare", followed by "Cloudflare was not set by DNS Guardian, which sets only Quad9." Set DNS back to automatic in Windows Settings when done. (Step o repeats this with fallback switched off explicitly.)

Notifications that stay

g5. Under `Settings`, choose `Show a test notification`. Expected: a notification with the button `Open DNS Guardian`. Let it leave the screen without touching it, then open the Windows notification center (Win+N). Expected: the notification is listed there under DNS Guardian. Close the DNS Guardian window (the app stays in the tray) and select the notification in the list. Expected: the window opens. Show another test notification, exit DNS Guardian from the tray menu, and select that notification in the list. Expected: DNS Guardian starts and shows its window, with no Windows approval prompt and no change to DNS.

Screen reader

h. Start Narrator (Ctrl+Win+Enter) and choose `Verify now`. Expected: Narrator says the state when it changes, not on every check. Move by heading (H): `Signs of an organization`, the two Quad9 services under `DNS providers` and the other sub-headings are found. Stop Narrator.

Changes (Windows prompt)

i. Choose `Use Quad9 without malware blocking`. Expected: a dialog that says what you lose, `Cancel` as the default. Choose `Cancel`: nothing happens and no Windows prompt appears.
Step j: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step k: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step k2: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step k2b: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step k3: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step k4: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step l: removed with owner decision 80 (DNS Guardian sets Quad9 only).
Step l2: removed with owner decision 80 (DNS Guardian sets Quad9 only).
l3. With `Keep my DNS settings when DNS Guardian is closed` unticked: choose `Use Quad9 (recommended)`, then `Use automatic DNS`, then `Restore previous settings` (Quad9 is back). Choose Exit. Expected: the question "Go back to automatic DNS before exiting?", as after `Use Quad9 (recommended)`. Choose `Don't exit`.
l4. Exit DNS Guardian (tray menu, `Exit`; answer `No, just exit` if asked). Open Event Viewer, `Windows Logs`, `Application`. Expected: no `Application Error` entry for `DnsGuardian.App.exe` at the time of the exit. Start DNS Guardian again.
l5. Tab through the whole window once more. Expected: after the last control the focus goes back to the first; there is no stop at which nothing shows the focus.
m. Start a change with the keyboard (Tab to `Use Quad9 (recommended)`, Enter) and complete it. Expected: progress is shown under `Change DNS`, starting with "Waiting for your approval in the Windows prompt. After a change, DNS Guardian watches your connection for up to half a minute before it reports the result.", and afterwards the focus is back on the button you pressed.

Quad9 only (owner decision 80)

n. Open `DNS providers`. Expected: the text "DNS Guardian sets Quad9 and no other provider. Quad9 is a non-profit that states it does not keep a record of your IP address; DNS Guardian cannot check what any provider does with your lookups. If you prefer another provider, set it in Windows Settings (Network & internet, your connection, DNS server assignment). DNS Guardian still tells you whether your DNS is secured and names the provider when it recognizes it." Below it, exactly two entries: `Quad9` and `Quad9 (no malware blocking)`, each with its description, DNS servers and DNS over HTTPS address. There is no form, no `Add provider` button, no `Remove` button and no `Forget confirmed providers` button. Open `Change DNS`. Expected: the only buttons that set a provider are `Use Quad9 (recommended)` and `Use Quad9 without malware blocking`; there is no `Use <other name>` button.
o. In Windows Settings, set the connection's DNS by hand to `1.1.1.1` and `1.0.0.1` with DNS over HTTPS on and fallback to plaintext off, and choose `Verify now`. Expected: `DNS Secured`, "provided by Cloudflare", and the status includes exactly "Cloudflare was not set by DNS Guardian, which sets only Quad9." The state bar is green, as for Quad9: another provider is not reported as less safe. Set DNS back to what it was in Windows Settings when done.
q. **Faster reaction (decision 81).** With `Use Quad9` in effect, keep the DNS Guardian window visible and in Windows Settings set DNS to `Automatic (DHCP)` and save. Expected: the window and the tray icon change to `DNS Not Secured` within about a second; exactly one notification follows within about four seconds; `Recent DNS changes` gets exactly one new entry. Then set Quad9 by hand in Windows Settings with DNS over HTTPS on (manual template `https://dns.quad9.net/dns-query`, fallback off) and save. Expected: exactly one notification, "DNS Secured", and no "DNS Not Secured" notification in between, even if the window shows `DNS Not Secured` for a moment; one new history entry. Repeat by switching between two networks if you can: at most one notification per switch.
p. Only on a PC where an earlier build was used to add a provider of your own: install this build over it and start DNS Guardian. Expected: it starts normally, `DNS providers` lists only the two Quad9 services, and Windows Settings shows the same DNS servers as before the update. The files left by the earlier build are ignored. If the provider you last set with the earlier build was one you added, and `Keep my DNS settings when DNS Guardian is closed` is unticked: go back to automatic DNS, exit and start again. Expected: no bar offers to set that provider again.

Not tested by hand before this round: everything above. Tested only by reading the running window through Windows' accessibility interface: that build 0.1.1031.0 starts and shows the state.

Not built in this milestone, and why: visual polish beyond the plain layout; `Support this project` (needs the owner's link); testing with Windows Administrator Protection and a standard user account (needs a second account and a person at the prompts).

## Redesign build (after Milestone 9)

The window was redesigned (owner decision 83, `docs/ux-brief.md`). This section is the
checklist for the window as it is now. The sections above describe the window as it was
when each milestone was accepted; what they check about DNS still holds, but the places
have new names:

| Before | Now |
|---|---|
| The status bar at the top | Home: the line with the state's lock, the state, and one sentence |
| `Why this status`, `Internet connection`, `Active connection`, IPv4, IPv6, `VPN or virtual network`, `Organization or VPN` on the first screen | The Details page (why, one card per connection); the full text is on the Technical details page |
| The `Explain my DNS` button and section | Three closed sections on Details: "What this means", "What you can do", "When settings change" |
| The `Change DNS` section, `Use Quad9 (recommended)` | The Change DNS page (More menu on Home), `Use Quad9`; also `Use Quad9` on Home when it would change the state |
| The result text under `Change DNS` | The card on Home after a change |
| `Recent DNS changes` | The History page (a row on Details) |
| `Settings`, `Diagnostics` sections | The Settings page (More menu) and the Technical details page (a row on Details) |
| `Check again` button | The refresh button at the lower left of Home, named `Check again` (access key Alt+C). The tray menu has no such item since request 7: the window checks again when it comes back from the tray |
| `Exit DNS Guardian` under Settings | Gone: exit from the notification-area menu |
| `Keep my DNS settings when DNS Guardian is closed`, the question on exit, the card "Set your DNS provider again?" | Gone (owner's revision of 2026-12-08). Settings stay; Exit exits |
| Tray menu `Open DNS Guardian` | The first item of the tray menu, which is the state in words |
| Tooltip and title "DNS Guardian - ..." | Tooltip "DNS Guardian: DNS Secured by Quad9"; the window title is unchanged |

Home was reduced after the first round of this section (owner decision 89), and ten fixes
from a review followed (owner decisions 91 and 92). The steps below are for the window as
it is now. Every button that leads to the Windows prompt has a shield before its label. Inside the window the accent is the brand teal whatever accent color is set in Windows (check with a grey and an orange accent): `Use Quad9` is the only filled button, links are teal and underlined, the `Start with Windows` switch and the progress ring are teal, and in each dialog neither button is filled and `Cancel`, at the right, has the keyboard focus. With signs of an organization or a VPN, `Use Quad9` is an ordinary button on Home and on Change DNS. In a contrast theme Windows' own colors apply.

Steps a to j change nothing on the PC, except that d asks you to change DNS in Windows
Settings yourself. Steps k to p show a Windows prompt. Use a test PC or the acceptance
virtual machine.

First run and Home

**Changed on 2026-12-09 by request 8 (pages built as Windows Settings builds them).** Steps a to x were written for the centred Home with its line and footer. Read them with this table; steps y1 to y9 after step x check the new layout itself.

| Steps a to x say | Now |
|---|---|
| The line from "This PC" through the lock to the provider, its end icons and captions (steps a, d, h, l) | Gone. The lock is at the upper left, 64 units. Who answers is the first part of the caption under the state's sentence ("Your router · Checked today at 3:44 PM") and the description of the connection's card |
| "In the middle, one column", the lock's fixed place, the empty band above the lock (steps a, c, v) | Gone. Home starts at the top left and is one column that scrolls |
| The footer with `Check again`, "Checked today at <time>", `Details` and More (steps a, c, g, p) | Gone. `Check again` (Alt+C) is the icon button after the caption under the state. `Details` is opened by a connection's card. `Change DNS` and `Settings` are cards on Home |
| `Use Quad9` centred with its two lines under it | At the right end of the status row, or under the words at the right in a narrow window; its two lines under the row, at the left |
| The progress of a change, centred | Under the status row, at the left: the ring, the bold line and its caption |
| Back as the first control of a page (step f) | Back is in the title bar. The page starts with its title |
| Settings: the check box `Notify me when DNS protection changes`, "More", the button `Show a test notification` (steps j, s) | The switch on the card `Notifications`; that card's arrow; the row "Show a test notification" with the button `Show` |
| Details: the line "Last change: …" (steps u and others) | The description of the `History` card on Details; on Home the line under the caption, before the link `History` (step y1) |
| Change DNS: "Why DNS Guardian sets only Quad9" as a link | An ordinary expander |
| The window title "DNS Guardian - <state>" in the title bar | The title bar shows "DNS Guardian"; the taskbar and Alt+Tab still show "DNS Guardian - <state>" |

a. Install on a PC where DNS Guardian was never run, with Windows on automatic DNS, and start it. Expected: the window is about 460 by 640. In the middle, one column: a round PC icon with "This PC" under it, a dotted orange line, the orange open lock, the line again, and a round icon with "Your router" under it; then `DNS Not Secured`; then "Lookups leave this PC without encryption"; then `Use Quad9` in the accent color, with a shield, and under it two lines: "Sets encrypted DNS from Quad9, a non-profit." and "Windows asks you first, and you can undo it." Above the footer a card reads "DNS Guardian checks how Windows is set up to look up website names. It changes nothing unless you ask." The footer has a refresh button, "Checked today at <time>", `Details` and a button with three dots. Keyboard focus is on the refresh button (`Check again`), without a focus rectangle until you press a key such as Tab. Nothing was changed and no Windows prompt appeared.
b. Close the introduction with its X. Expected: in its place a card "Start with Windows?", "DNS Guardian then watches from the notification area and tells you when your DNS protection changes. It only observes.", with `Turn on` at the right and an X. (This card is offered only when Home has no action to offer: in `DNS Secured`, or where `Use Quad9` is not offered. On a PC that starts in `DNS Not Secured` it appears after Quad9 is set and its result card is closed; it never sits beside `Use Quad9` or `Use automatic DNS`, and it is not shown while a change is running, so not under "Checking that the Internet still works".) Close it with the X. Exit DNS Guardian from the tray menu and start it again. Expected: neither card returns. (On a second test PC choose `Turn on` instead. Expected: the card stays and reads "Start with Windows is on. You can turn it off in Settings." with a `Dismiss` button, and under Settings `Start with Windows` is On. The card is not shown where the switch is already on or cannot be changed. Where Windows does not turn the switch on, for example after `DNS Guardian` was turned off under Task Manager, Startup apps, the card says so in the words Settings uses, with `Dismiss`.)
c. Make the window as narrow and as short as it goes. Expected: it stops at 360 by 480, counted in the units a person sees: 360 by 480 pixels at display scale 100%, 450 by 600 at 125%, 540 by 720 at 150%. It stops there too when the display scale was changed while DNS Guardian was running. It is never larger than the screen's work area. With Text size raised (Settings, Accessibility) it stops wider and no taller: 410 wide at 150%, 460 at 200%, 485 at 225%; a window narrower than that when Text size is raised is widened at once. At that size the state wraps onto more lines, Home starts at the top left and scrolls, the caption wraps with `Check again` in view beside it, and nothing is cut off sideways. The title bar shows "DNS Guardian" whole; "Preview" after it is shown only where both fit whole, so it may be missing in a narrow window or on a page with Back, and no text reaches the window buttons.
d. In Windows Settings set the connection's DNS by hand and choose `Check again` after each: (1) `9.9.9.9` and `149.112.112.112` with DNS over HTTPS on and fallback off. Expected: teal closed lock, a solid teal line, a cloud icon with "Quad9" under it, `DNS Secured`, "Encrypted Internet DNS lookups are sent to <provider>" (step z4), no `Use Quad9`. (2) The same with fallback to plaintext on. Expected: amber lock with "!", a dashed line, `DNS Partly Secured`, "Encrypted, but Windows may fall back", `Use Quad9` with "Sets Quad9 again with encryption required, which turns the unencrypted fallback off." as the first line under it. (3) `8.8.8.8` with DNS over HTTPS off. Expected: orange open lock, a dotted line, a cloud icon with "Google Public DNS" under it, `DNS Not Secured`, "Lookups leave this PC without encryption", `Use Quad9` with "Replaces Google Public DNS with Quad9, with encryption required." as the first line under it. (4) `1.1.1.1` with DNS over HTTPS on and fallback off. Expected: `DNS Secured`, "Cloudflare" under the cloud icon, no `Use Quad9`. In all four the lock is at the same height in the window. Rest the pointer on the right-hand icon each time. Expected: a tooltip with the caption and the DNS server addresses. Set DNS back to automatic.
e. Connect the PC to a network that has no Internet access, or needs a sign-in, with the adapter still connected (for a virtual machine: a private virtual switch). Do not unplug the cable: an unplugged adapter is no connection, and Home then offers nothing. Expected: grey lock with a cross, a thin grey line, a globe icon with "Not reached" under it, `No Internet`, "DNS cannot be checked without a connection". `Use automatic DNS`, with a sentence about the sign-in page under it, is on Home only if DNS servers are set by hand on the connection. Reconnect.

Pages, keyboard, screen reader, themes

f. On Home choose a connection's card (the card `Details` when there is no connection). Expected: Back in the title bar and the large title "Details"; one sentence of why; one card per connection with its name, who answers at the right, its encryption setting with a small icon, and its DNS server addresses; "These are the settings Windows holds, not proof of how each lookup travels."; then three closed sections, "What this means", "What you can do" and "When settings change"; then two cards with an arrow, `History`, whose description is "Last change: ..." or "No changes seen yet.", and `Technical details`; and last "This explanation is written on this PC from your current settings. DNS Guardian does not send it anywhere." Open each section. Expected: the first two are about the state shown; the third has three sentences, and its last says why most origins are unknown. Open each of the two cards and return with Back, and once with Alt+Left. Expected: Back returns to Details, and Back there returns to Home with focus on `Check again`; opening a page changes nothing. History starts with "Changes to DNS settings seen on this PC. Settings only, never your lookups or the websites you visit." and lists the changes under "Today", "Yesterday", then the date: one row per change with an icon (teal lock, amber lock or orange eye, for the setting the change led to), who answered before and after, such as "Your router → Quad9", then the connection and "by DNS Guardian, at your request", "from the network" or "origin unknown", and the time at the right. Open a row. Expected: "From" and "To", each with the DNS server addresses and, under them, the encryption setting and how it was set, and for an encrypted entry its DNS over HTTPS address on a further line. The second line of a closed row is on one line at the default window size. `Clear this list` is under the list. Technical details holds what Details used to: Internet connection, active connection, IPv4 and IPv6 DNS servers, VPN or virtual network, organization or VPN, all network adapters, the build, and the administrator helper check. Then on Home choose the cards `Change DNS` and `Settings`. Expected: each opens its page. On Settings, the line under `Start with Windows` does not start with "On." or "Off.", and there is no Exit button: the last sentence says to exit from the notification-area icon.
g. Without the mouse, press Tab through Home and through each page. Expected: on Home the order is `Check again`, then the link `History` (step y1), then `Use Quad9` or `Use automatic DNS` when shown, then the controls of the card under the status row when one is shown (its button or link, then its X; also on the card "Start with Windows?", where `Turn on` comes before "Close this offer", issue 31), then one card per connection, then `Change DNS` and `Settings` (Home has no `History` card since step y1); on a page, Back in the title bar comes first. The focus rectangle is always visible. Alt+C chooses `Check again`; Alt+U `Use Quad9` when shown (cancel the Windows prompt). Enter or Space on a card with an arrow opens its page, with the focus on Back. No tooltip opens when the focus arrives on Back, on `Check again` or on a card's X: those tooltips are shown under the pointer only (issue 30), so nothing is drawn over the page's title or the state's sentence. A card's X means every one: "Close this introduction", "Close this offer", and `Close` on each result card ("Quad9 is set on ...", "Nothing was changed", "Your previous settings were put back", and the card of a change that failed). Under the pointer each still shows its tooltip.
h. Start Narrator (Ctrl+Win+Enter). Expected: on Home the state is a heading and is spoken with its sentence when it changes, not on every check; the line is read as one sentence, for example "This PC to Quad9, Wi-Fi, encryption required. 9.9.9.9 and 149.112.112.112."; the icons and the lock are not read; the refresh button is "Check again", the three dots "More"; `Use Quad9` is read with the two lines under it. On History a row is read as one sentence with the day, the time, who answered before and after, the connection, the origin, and the addresses and settings, whether the row is open or not. On Change DNS each button under "Other options" is read with its full name ("Use Quad9 without malware blocking", "Restore previous settings", "Use automatic DNS") and its row's sentence; the close button of the introduction is "Close this introduction"; Back is "Back to Home" or "Back to Details".
i. Look at Home, Details and Change DNS in Windows light mode, dark mode, and a contrast theme (Settings, Accessibility, Contrast themes), at display scale 100% and 150%. Expected: the lock is sharp at both scales; in a contrast theme the lock, the line and the icons take one color, the footer buttons have outlines, and everything stays readable. With Accessibility, Text size at 200%: text wraps, a long caption under the right-hand icon wraps and never runs under the lock, the column scrolls when it does not fit, and the footer stays in place. Set everything back.
j. Tray icon. Rest the pointer on the icon. Expected: "DNS Guardian: <state>", with "by Quad9" when Quad9 is set. With Windows in light mode the icon is the darker set. Under Settings choose `Show a test notification`. Expected: a notification with the state's lock as its image and the button `Open DNS Guardian`. No step from j1 to j8 may change a DNS setting: compare `Get-DnsClientServerAddress` before and after.
j1. Left click. Close the window with its X, then click the icon once with the left button. Expected: the window is there at once, with no wait and no menu, on Home, with "Checked today at <the time now>". It stands in the corner of the screen where the notification area is: with the taskbar at the bottom, its right and lower edges are 12 units inside the right edge of the screen and the top of the taskbar by the rectangle Windows holds for the window (what a measuring tool reads); to the eye the gap is 18 to 19 units, because that rectangle includes the unseen border a window is resized by, and no part is under the taskbar or off the screen. It has its title bar, can be moved and resized, and stays open when another window is clicked. Repeat at 150%, and on a second monitor that shows the taskbar with the icon: the window opens on the monitor whose icon was clicked.
j2. A short screen. Set a display resolution whose height is less than the window's (or enlarge the window first, close it and click the icon). Expected: the window is lower than before and ends above the taskbar; nothing is cut off at the top.
j3. Already open. Move the window to the middle of the screen, put another window over it so that it is fully or partly covered, and click the icon. Expected: it comes to the front where it is, and takes the keyboard. It is not moved and not hidden. Repeat with the window minimized. Expected: it is restored. Afterwards click another window. Expected: that window comes in front of DNS Guardian as usual (DNS Guardian does not stay on top). On build 0.1.1106.0 the first of these did nothing.
j4. Double-click. Close the window with its X and double-click the icon. Expected: the window opens once and stays open, on Home; nothing in it was pressed. Repeat with the icon in the overflow (drag it there), where the window opens under the pointer. Expected: the same: no page opens, no button is pressed, the window is not closed, hidden or moved.
j5. Other ways in. Close the window, move it first to the middle of the screen, and open it from the Start menu, then from a notification. Expected: it opens where it was, not at the corner.
j6. Keyboard. Press Win+B, move to the icon with the arrow keys (open the overflow with Enter when it is there). Press Enter; close the window; press Space. Expected: each opens the window. Press the context-menu key, then Shift+F10. Expected: each shows the menu at the icon, the arrow keys move through it, Escape closes it.
j7. The menu. Right-click the icon in each case and read the items. Expected, always: first the state in words, in bold; last, after a separator, `Exit`; no `Check again`. Between them:
    - `DNS Not Secured` or `DNS Partly Secured` on an ordinary PC: `Use Quad9…`. Choosing it opens the window on Home with `Use Quad9` and its two lines; the focus is on `Check again`, and nothing was pressed.
    - `DNS Secured` by a provider set on this PC: `Use automatic DNS…`. Choosing it opens the window with the question "Use automatic DNS?" and the focus on `Cancel`. `Cancel` changes nothing. (Approving goes on as from Change DNS: steps m to o.)
    - `No Internet` with DNS servers set by hand: `Use automatic DNS…`, as above.
    - `No Internet` on automatic DNS; `DNS Not Secured` with signs of an organization or with a VPN connected; while a change is running; while the card "DNS now comes from the network" or "The change was undone" stands in for the action on Home: no item between the state and `Exit`, and no greyed-out item.
    - With the question "Use automatic DNS?" already open, right-click again. Expected: no `Use automatic DNS…` in the menu.
j8. Tooltips. With the menu open, rest the pointer on each item, then move through the items with the arrow keys. Expected: beside the menu, in the look of a Windows tooltip, one line per item, which goes when the menu closes: the state line "Opens DNS Guardian."; `Use Quad9…` "Opens DNS Guardian to set encrypted DNS from Quad9. Nothing changes until you confirm."; `Use automatic DNS…` "Opens DNS Guardian to go back to the network's DNS, usually not encrypted. Nothing changes until you confirm."; `Exit` "Closes DNS Guardian. Your DNS settings stay as they are." The separator has none. Look at it once in dark mode and once in a contrast theme and note what it looks like (in dark mode the menu and the tooltip are both light). With Narrator on, note what is read for each item: the names are expected, the tooltips are not: a known limit, accepted by the owner on 2026-12-09 (decision 38).

Changes (Windows prompt)

k. With Windows on automatic DNS, choose `Use Quad9` on Home and answer No at the Windows prompt. Expected: while the prompt is open the window stays on Home, and in the place of `Use Quad9` it reads "Waiting for your approval", "Windows is asking whether DNS Guardian may change DNS settings. Nothing changes until you approve."; afterwards `Use Quad9` is back and a card above the footer reads "Nothing was changed", "You declined the Windows prompt." The card has no button but its X.
l. Choose `Use Quad9` again and answer Yes. Expected: no dialog from DNS Guardian before the Windows prompt. After approval the window is still on Home: it shows `DNS Secured` with "Quad9" under the cloud icon, and in the place of the button "Checking that the Internet still works", "Less than a minute. If it stops, your previous settings are put back." After about ten seconds a card above the footer reads "Quad9 is set on <connection>", "Windows reported Internet access after the change. Your previous settings are saved. This is a Windows setting, so it stays if DNS Guardian is closed or removed.", with `Restore previous settings` (with a shield) at the right. The card has no green check, no sign and no "Technical detail" line. On Details the last-change line ends "made by DNS Guardian." No notification appears. Start the same change from Change DNS on another run. Expected: the window moves to Home at once and shows the same steps.
m. Open Change DNS from its card on Home. Expected: the sentence about approval; one card "Quad9" with a "Recommended" tag, its sentence, and at the right "In use" where `Use Quad9` would be, because Quad9 is set; "Other options", closed; "Why DNS Guardian sets only Quad9" at the bottom. No Windows prompt can be raised for Quad9 here. (With Quad9 set by hand in Windows Settings for IPv4 only, the button is shown instead: the helper would still add the IPv6 servers.)
n. On Change DNS open "Other options". Expected: three rows, `Quad9 without malware blocking` with `Use`, `Previous settings` with `Restore`, `Automatic DNS` with `Use`, each button with a shield. Choose `Restore previous settings` on the result card of step l if it is still open, or `Restore` here, and approve. Expected: a card on Home "Your previous settings were put back", without a restore button, and the state from before step l. Open "Other options" again. Expected: the row `Previous settings` is gone (it is shown only after a change DNS Guardian made and kept, so also not on a PC where nothing was changed yet, nor after only a declined prompt), and `Automatic DNS` reads "In use" when Windows is back on automatic DNS. (Windows keeps an unused DNS over HTTPS entry for each Quad9 address after going back; Technical details says so under "What stays on this PC". They do not count as settings of the connection.) In Windows Settings change the connection's DNS by hand and choose `Check again`. Expected: `Previous settings` stays hidden, because DNS Guardian did not make the last change. Then, with Quad9 set by `Use Quad9`: connect a VPN or another adapter, or change DNS on an adapter DNS Guardian does not change. Expected: the row stays. Change the DNS of the Wi-Fi or Ethernet connection in Windows Settings. Expected: the row goes. Clearing the History list does not change whether the row is shown.
o. Under "Other options" choose `Use` beside `Quad9 without malware blocking`. Expected: a dialog, "Your lookups are still set to be encrypted, but Quad9 no longer blocks websites known to spread malware or steal passwords. Choose this only when Quad9 blocks a website you are sure is safe.", `Cancel` as the default; `Cancel` changes nothing and shows no card. With Quad9 set, choose `Use` beside `Automatic DNS`. Expected: a dialog, "Your Wi-Fi and Ethernet connections will take their DNS servers from the network. Lookups are then usually not encrypted. Your current settings are saved first."; after confirming and approving, the steps of l on Home, then a card "DNS now comes from the network" with `Restore previous settings`.
p. Only on a PC an organization appears to run: joined to a domain or to Microsoft Entra ID, enrolled in device management, or with DNS settings made by policy. On a test PC the last is the easiest to make and to take back: in the Local Group Policy Editor, Computer Configuration, Administrative Templates, Network, DNS Client, enable "DNS suffix search list" with a made-up suffix such as `example.test` (it writes the value `SearchList` under `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient`), then `Check again`; set the policy back to "Not configured" afterwards. Expected: on Home, in every state, a card "An organization appears to run this PC", "It may need this PC's DNS left as it is. Ask your IT administrator before changing it.", with the link "See what was found", which opens Technical details, where the signs are listed; `Use Quad9` is not in the accent color, and choosing it asks for confirmation before the Windows prompt. With only a VPN, a work account or rules set on this PC there is no card on Home (step aa7); the same confirmation is still asked. With Narrator, a click on the link from Home says "Technical details", then "Back to Home, button". (Until build 0.1.1170.0 this step described a card "A VPN, a work account or DNS rules were found", which was removed with request 17, part C.)
p1. A VPN is told from your own connection (request 9). This step is for a VPN that Windows does not ask first: its interface metric is higher than your connection's, or equal to it (`Get-NetIPInterface | Sort-Object InterfaceMetric`). The WireGuard tunnel of the earlier runs has the lower metric and is asked first, so with it the state is `DNS via VPN` and p9 applies in place of this step's first sentence; the cards are as described here, with the tag `Asked first` beside the tunnel's name. Set Quad9 on Ethernet or Wi-Fi, then connect a VPN that has its own DNS servers. Expected on Home: the state stays `DNS Secured`, with the sentence "Encrypted Internet DNS lookups are sent to <provider>. A VPN or virtual network also uses its own DNS."; the caption under it names the provider ("Quad9 · Checked today at ..."), never the tunnel; the tray icon and its tooltip stay "DNS Secured by Quad9". The connection cards stand under two headings. Under `Wi-Fi and Ethernet`: your connection, with the Ethernet or Wi-Fi icon Windows uses, "Internet access · Quad9 · encryption required", and the teal lock at the right before the arrow. Under `VPN or virtual network`: the tunnel, with the VPN shield icon, "<what Windows calls its device, for example WireGuard Tunnel>", with nothing about Internet access, then on the next line "Its own DNS · no encryption set in Windows. A VPN usually uses its own DNS. Not managed by DNS Guardian.", and a gray information mark, not the orange eye. The marks of all connection cards stand in one column: each is level with its card's arrow, whatever the number of lines in the card, and the information mark is as large as the lock (16 units). `Change DNS`, `History` and `Settings` follow after a gap, without a heading. Without a VPN there are no headings.
p2. Open Details with the VPN connected. Expected: the page opens with "Every DNS server on your Wi-Fi and Ethernet connections is set up for encrypted lookups, with no unencrypted fallback." (not "Every DNS server in use ...", which is said only without such a VPN), and "What this means" begins with the general paragraph ("Every time you open a website or an app connects, ..."), its second paragraph begins "On your own connections, Windows is set up to send them encrypted", and its third is about the VPN; the same two headings; each card has rows with the label on the left. Your connection: `Internet`, `IPv4 DNS servers` and `IPv6 DNS servers` (step z1: each kind's addresses, the provider in parentheses when recognized, and "Set manually on this PC." or "Provided by the network."; a kind without servers has no row), `Encryption`. The tunnel: `From`, `Kind`, `Internet` ("None of its own, as Windows reports" when Windows reports no Internet access for the tunnel itself), `DNS servers`, `Encryption` ("No encryption set in Windows"), a row `Device` only when it says something `From` does not, and under them "A VPN usually uses its own DNS servers for the names it protects, and may protect those lookups in its own way, which DNS Guardian cannot see. Not managed by DNS Guardian." On Technical details: "Possibly in use: the VPN or virtual network "<name>". ...", with the name in quotation marks, and the tunnel's entry under "All network adapters" has a `From` row.
p3. The notification. Use a VPN whose DNS servers do not come first in Windows' order (p8 covers one whose do). With DNS Guardian running and notifications on, connect the VPN. Expected: one notification, "VPN or virtual network connected", ""<name>" (<its device>) uses its own DNS · no encryption set in Windows. Not managed by DNS Guardian.", with `Open DNS Guardian`. No "DNS Not Secured" notification on connect and no "DNS Secured" on disconnect; nothing at all on disconnect. Leave it connected, choose `Check again` twice: no second notification. The notification is sent the first time DNS Guardian sees that VPN, and not at later connects of the same one: disconnect and connect it again with DNS Guardian running: none. Exit DNS Guardian, start it with the VPN already connected: none; disconnect and connect: none. The first time is the one at which History gets the VPN's row "First seen"; a VPN that DNS Guardian saw with an earlier build is known already and is not announced. To see the notification again, use a VPN that DNS Guardian has not seen (another tunnel, or a fresh guest). With notifications turned off in Settings: none. On Settings, the paragraph under `Notifications` says "... when a VPN or virtual network starts or stops being asked first, when one starts to be asked for some names, and when one with its own DNS connects for the first time."
p4. History after connecting the VPN for the first time. Expected: its row reads "First seen → Its own DNS", not "Your router", and carries the gray information mark that its card has on Home, not the orange eye. A row recorded by a build before 0.1.1110.0 keeps "Your router" and the eye.
p5. Two of your own connections at once, for example Ethernet with Quad9 and Wi-Fi on automatic DNS. Expected: the state is the weaker one (`DNS Not Secured`), both have a card under the same group (no headings without a VPN), each with its own mark, the one Windows prefers for the Internet first. On a network that asks you to sign in, that connection's card begins "Limited Internet access". With a cellular connection beside Wi-Fi or Ethernet and a VPN, the first heading is `Wi-Fi, Ethernet and Cellular`; with a connection of a kind that has no word (Bluetooth, or one Windows does not classify), `Your connections`.
p6. One name. Set Windows back to automatic DNS with the VPN connected. Expected: Home and Details say "A VPN or virtual network also uses its own DNS. Setting Quad9 does not change that." under `Use Quad9`'s two lines, and under "Who answers" Details says "A VPN or virtual network on this PC has its own DNS (...)". Nowhere does the app say "VPN or other connection". A connection of another kind that DNS Guardian leaves alone, beside your own, is called "another connection".
p7. A connection that is new is not said to have changed. With Quad9 set on Ethernet and DNS Guardian running, connect a second connection of your own that DNS Guardian has never seen and that is on automatic DNS (on a guest: add a second network adapter). Expected: one notification, `DNS Not Secured`, "<its name> is a new connection. DNS was secured before.", not "The DNS settings of <its name> changed."; History has its row "First seen → Your router". Then change the DNS servers of a connection DNS Guardian knows, in Windows Settings: that notification still reads "The DNS settings of <its name> changed. ...".
p8. A VPN whose DNS servers come first. Before connecting, note the order Windows holds: `Get-NetIPInterface | Sort-Object InterfaceMetric` (the WireGuard tunnel of the earlier runs had metric 5, Ethernet 25, so the tunnel comes first once connected). With DNS Guardian running and notifications on, connect the VPN. Expected: one notification, titled `DNS via VPN` (the state's name; it was "A VPN's DNS now comes first" in build 0.1.1112.0), ""<name>" (<its device>) connected, and Windows now puts its DNS servers first, before <Quad9, or "your router"> on <your connection>. Your settings are unchanged and come first again when it disconnects.", with `Open DNS Guardian`, and no notification "VPN or virtual network connected" beside it. Disconnect: one notification (p9 gives its words; build 0.1.1112.0 was silent here). Wait ten minutes and connect again: the same notification again, also for a VPN DNS Guardian has seen before (within ten minutes a second pair is held back: p14). `Check again` while it stays connected: none. Exit DNS Guardian and start it with the VPN connected: none. With a VPN whose interface metric is higher than your connection's, or equal to it: no such notification, and p3 holds as written. With notifications off: none. Compare `Get-DnsClientServerAddress` before and after: DNS Guardian changed nothing.
p9. The state `DNS via VPN` (request 10). With Quad9 set on Ethernet or Wi-Fi, connect a VPN that has its own DNS servers and a lower interface metric than your connection (the WireGuard tunnel named "Quad9": 5 against 25). Expected on Home: the state `DNS via VPN`, with a mark that is not a lock (two angle brackets with three dots between them, in the color of text, not teal, amber, orange or gray); "Windows asks a VPN first for your lookups" (that DNS Guardian cannot see into the VPN is said by the strip's sentence); the caption `VPN "<name>" · Checked today at ...`. Your connection's card is unchanged, with its teal lock. The tunnel's card has the tag `Asked first` beside its name, drawn like `Recommended` on Change DNS; in the smallest window the tag stands under the name and nothing is cut off. The window's title in the taskbar and Alt+Tab is "DNS Guardian - DNS via VPN". The notification-area icon is the same mark, white on a dark taskbar and near-black on a light one, and its tooltip is `DNS Guardian: DNS via VPN "<name>"`; the tray menu's first line reads `DNS via VPN "<name>"`. Narrator on Home says "DNS via VPN. Windows asks a VPN first for your lookups" Disconnect the VPN: the state is `DNS Secured` again at once, with its lock, and one notification says so: `DNS Secured`, ""<name>" (<its device>) disconnected. Quad9 on <your connection> comes first again." With a VPN whose metric equals your connection's, or is higher: never `DNS via VPN`.
p10. Details in the state `DNS via VPN`. Expected: it opens with "Windows asks a VPN or virtual network first for your lookups, so its DNS servers see them. DNS Guardian cannot see how it protects them."; "What this means" ends with "Windows asks the connection it prefers first. While "<name>" is connected that is its DNS server, and your other connections are asked when it does not answer in time."; the tunnel's card has the tag and a row `Lookups`: "Asked first: Windows prefers this connection. Its interface metric is <its metric>, against <the other> for <your connection>; the lowest comes first." Compare the two numbers with `Get-NetIPInterface`.
p11. `DNS via VPN` with your own connection not secured. Set Windows back to automatic DNS, VPN connected and asked first. Expected: the state is still `DNS via VPN`; your connection's card shows "not encrypted" with the orange eye; `Use Quad9` is offered, not in the accent color, and asks for confirmation first, as whenever a VPN is present. Disconnect the VPN. Expected: the state is `DNS Not Secured`, and one notification says so: `DNS Not Secured`, ""<name>" (<its device>) disconnected. Your router on <your connection> comes first again, not encrypted." No step here may change a DNS setting by itself: compare `Get-DnsClientServerAddress` before and after.
p12. A VPN that is asked for some names (request 10). On a PC where a program has set name-resolution rules for its own names (Tailscale does; `Get-DnsClientNrptPolicy -Effective` lists them), with that program connected. Expected on Home: under `VPN or virtual network` a card for it, also when its adapter has no DNS servers of its own, with the tag `Asked for some names`, "<its device> · <a name> and <n> more. Not managed by DNS Guardian.", where the name is an ordinary one (for Tailscale `ts.net`), not a reverse-lookup zone, and n + 1 is the number of names `Get-DnsClientNrptPolicy -Effective` lists for it; the gray information mark. The state is not changed by it, and the sentence under the state does not add "A VPN or virtual network also uses its own DNS." for it. On Details its card has `From`, `Kind`, `Internet`, `IPv4 DNS servers` or `IPv6 DNS servers` by the kind of the rules' servers ("… Named by the rules; the connection has none of its own."), no `Encryption` row, `Lookups` ("Asked for <count> names, by name-resolution rules on this PC."), and a closed list "The <count> names" that opens to show them, ordinary names first. With the WireGuard tunnel connected as well, the tunnel's card (`Asked first`) stands above it. Connect that program while DNS Guardian runs: one notification, "A VPN is now asked for some names", ""<name>" (<its device>). Your other lookups are unchanged. Not managed by DNS Guardian.", with none of the names in it. Open History: no row holds any of the names. Disconnect that program: no notification (a VPN that stops being asked for some names raises none). A VPN that brings neither DNS servers nor rules has no card and no notification.
p14. A tunnel that reconnects again and again. With DNS Guardian running and notifications on, connect the VPN of p9, disconnect it, and within the next few minutes connect and disconnect it twice more. Expected: the first connect and the first disconnect each raise their notification; the later ones within ten minutes of the first raise none. Then connect it once more inside those ten minutes and leave it connected. Expected: nothing at once; about ten minutes after the first notification of the pair, one notification `DNS via VPN` says that it is connected and asked first, without anything being clicked. Had it been left disconnected, nothing more would come. Home and the notification-area icon are right at every moment, whatever is held back. After ten quiet minutes a connect and a disconnect raise their pair again.
r1. A rule for every name (request 12). ON A GUEST ONLY, never on a PC in use: the rule sends every lookup of the PC to the address given. With Quad9 set on Ethernet and DNS Guardian running with notifications on, in an elevated PowerShell: `Add-DnsClientNrptRule -Namespace "." -NameServers "9.9.9.10"` (a public server, so that the guest keeps resolving names). Expected without `Check again`: within a few seconds one notification, `DNS via Rule`, "A rule on this PC now sends every lookup to 9.9.9.10 first. DNS Guardian did not set it." Home: the state `DNS via Rule` with the mark of `DNS via VPN` (no lock, in the color of text); "A rule sends every lookup elsewhere first" (Details opens with the longer sentence that names 9.9.9.10); caption `Rule for every name · Checked today at ...`; above the connections a card `Rule for every name` with the tag `Asked first` and "Sends every lookup to 9.9.9.10. Set on this PC. Not managed by DNS Guardian."; the Ethernet card unchanged with its teal lock. Tray tooltip `DNS Guardian: DNS via Rule`; window title "DNS Guardian - DNS via Rule". The card "A VPN, a work account or DNS rules were found" is on Home when `Use Quad9` is offered (r3).
r2. Details with that rule. Expected: it opens with the sentence of Home and "Windows looks at such rules before your connections' own DNS servers, and this one is for every name."; first a card `Rule for every name`, `Asked first`, with the rows `Names` "Every name", `DNS servers` "9.9.9.10", `Set` "On this PC", `Set by` "Not identified", and under it "Ask Quad9, below, shows whether Quad9 answers behind this rule." Press `Test` on `Ask Quad9`: with 9.9.9.10 as the rule's server Quad9 answers, "received the lookup as plain DNS, without DNS encryption." History: a row with the gray information mark, the notification's sentence in bold, "Rule for every name · how it changed is not known" (it read "origin unknown" before request 14); opened, it shows "To 9.9.9.10" and the row `Which program`.
r3. The rule with your own connection not secured. Set Windows back to automatic DNS. Expected: the state stays `DNS via Rule`; the Ethernet card shows "not encrypted" with the orange eye; `Use Quad9` is an ordinary button, not in the accent color, and asks for confirmation first.
r4. The rule's servers change, and the rule goes. `Set-DnsClientNrptRule` cannot change the servers of a rule made this way on every build; remove it and add one with another server in one command line: `Get-DnsClientNrptRule | Where-Object Namespace -eq "." | Remove-DnsClientNrptRule -Force; Add-DnsClientNrptRule -Namespace "." -NameServers "149.112.112.10"`. Expected: one notification `DNS via Rule`, "The rule for every name now sends lookups to 149.112.112.10." Then remove the rule (the first half of that line). Expected: this third notification within ten minutes is held back (p14): nothing at once, Home is back to the state of your connection at once, and about ten minutes after the first notification one says, titled with that state, "The rule that sent every lookup to 149.112.112.10 is gone. <Quad9, or Your router> on <your connection> comes first again." History has three rows, one for each, at the times they happened, whatever was held back. Leave the guest without the rule: `Get-DnsClientNrptRule` lists none for ".".
r5. A rule to a program on the PC, and one for particular names. `Add-DnsClientNrptRule -Namespace "." -NameServers "127.0.0.1"` on a guest where nothing listens there stops the guest resolving names, so only look at the texts and remove it at once: the sentence reads "... sends every lookup to a program on this PC (127.0.0.1) first." Then `Add-DnsClientNrptRule -Namespace ".corp.example" -NameServers "9.9.9.10"`. Expected: the state is not changed by it, Home has no card for it, and Details lists it under the heading `Name-resolution rules` as "Rule for 1 name" with the same four rows. No notification and no History row for it. Remove it.
r6. A rule found at the start. With a rule for every name in place, exit DNS Guardian and start it. Expected: the state `DNS via Rule`, no notification. Exit DNS Guardian, remove the rule, start it. Expected: no notification (nothing found at the start is told), and History has a row "The rule that sent every lookup to ... is gone." for the change made while it was not running.
r7. Not exercised on a real PC by the developer: all of r1 to r6 (no such rule was created on the developer's PC; tests and a simulated rule cover the texts). Also not exercised anywhere: a rule set by Group Policy (expected: "Set by policy." and `Set` "By policy"; it is noticed at the next network change, `Check again` or start when the PC had no DNS policy key before).
s1. Use automatic DNS on a connection set by hand (owner, 2026-12-10; a possible fault on the owner's PC that was not reproduced). In Windows Settings set Quad9 by hand on the connection, IPv4 (9.9.9.9 and 149.112.112.112) and IPv6 (2620:fe::fe and 2620:fe::9), each with DNS over HTTPS on; DNS Guardian then shows `DNS Secured`. In DNS Guardian choose `Change DNS`, `Other options`, `Use automatic DNS`, confirm the app's question (Cancel is its default button) and approve the Windows prompt. Expected: the result card "DNS now comes from the network"; Windows holds no hand-set server for IPv4 or IPv6 on that connection (`Get-DnsClientServerAddress`); the state is `DNS Not Secured`; and History's newest row for that connection says the change was made by DNS Guardian ("by DNS Guardian, at your request"). Repeat with a VPN connected that is asked first (the WireGuard tunnel): the same, under the state `DNS via VPN`. Seen by the developer on guests with package 0.1.1116.0 on 2026-12-10 in three variants (IPv4 only; IPv4 and IPv6, the IPv6 part set by command; both with the tunnel connected); not seen with IPv6 entered through Windows Settings.
q1. Ask Quad9 (requests 11 and 15). Open Details. Expected, above `History`: a card `Ask Quad9`, "Sends one lookup that only Quad9 answers, to see whether Quad9 answers yours and how it arrived. If Quad9 does not answer and your router is asked first, one more lookup asks the DNS service behind it to name itself.", and the button `Test`. With a capture of DNS traffic running in the guest: at no time does the app cause a lookup of `whoami.ds.akahelp.net` or a reverse lookup (both removed by request 15); the only names it causes lookups of are `proto.on.quad9.net` (TXT), `_dns.resolver.arpa` (type 64, SVCB) and, after `Use Quad9`, Quad9's own name.
q2. `Test` with Quad9 set on your connection and no VPN. Expected: "Asking…" with the button unavailable, then within a few seconds "Quad9 answered, and received the lookup over DNS over HTTPS.", and under it "Tested today at <time>. One lookup, just now. It shows this lookup, not every lookup." Leave the page and come back: the result is still there (it stands for as long as the settings it was made for; changed by request 13). Change a DNS setting in Windows Settings: the card goes back to its description, then shows the result of the test made by itself for the new settings. The state at the top is not changed by a test, whatever it says.
q3. `Test` with the WireGuard tunnel connected and asked first (state `DNS via VPN`). Expected on the owner's PC: "Quad9 answered, and received the lookup as plain DNS. It went through "<the tunnel's name>", which may protect it in its own way." With a VPN whose DNS server is not Quad9's, q4 applies.
q4. `Test` on a PC that uses its router's DNS (Windows on automatic DNS), where the DNS service behind the router is not Quad9. Expected: "Quad9 did not answer this lookup. The DNS service behind your router names itself <a host name> (<a provider>)." when the router passes the question on and the name is on the list (`docs/dns-providers.md`); without the bracket for a name not on it; and "Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC." when nothing answers, which is ordinary: many routers do not pass the question on (on a Hyper-V guest the first stop is the host's `Default Switch`; record which of the three it gives). Compare with what the service answers when asked directly from a tool that can ask for SVCB records. Under every result the caption reads "Tested today at <time>. One lookup, just now. It shows this lookup, not every lookup. An answer that arrived over an unencrypted stretch could be forged by someone on that stretch." History and the notification center hold nothing of the test. The state stays `DNS Not Secured`. With Quad9 set on the connection and Quad9 answering, `_dns.resolver.arpa` is not looked up.
q4a. `Test` on a PC whose router passes lookups on to Quad9 encrypted (the owner's PC with Ethernet on automatic DNS; amendment of 2026-12-10). Expected: "Quad9 answered, and received the lookup over DNS over HTTPS. It left this PC without DNS encryption, so a device on the way, usually your router, passed it on." The state stays `DNS Not Secured`. With Quad9 set on the connection (q2) the second sentence is not there.
q5. Without a network (cable pulled or Wi-Fi off), `Test`. Expected: after at most about 8 seconds, "The test lookup got no reply." No crash, the button is available again.
q6. After `Use Quad9`. Choose `Use Quad9` and approve. Expected: the result card "Quad9 is set on <connection>" gains, a moment after it appears, a last sentence such as "Quad9 answered, and received the lookup over DNS over HTTPS." The change is kept or put back exactly as before this build (steps d to f): the new lookup takes no part in that. `Use automatic DNS` and `Restore previous settings` add no such sentence and make no such lookup.
q7. The test made by itself (request 13, part A). With a capture of DNS traffic running in the guest (`Get-DnsClientCache` does not show it: the cache is bypassed), and normal Internet access. Start DNS Guardian. Expected: one lookup of `proto.on.quad9.net` (TXT) within a few seconds, and the card "Ask Quad9" on Details shows its result with "Tested today at <time>" without `Test` having been pressed. Wait five minutes without touching anything: no further lookup (there is no timer). Choose `Check again` twice within a minute: one lookup at once, and one more when the minute since it is over, not two at once. Change the DNS servers in Windows Settings: one lookup for the new settings (after the rest of the minute, if one was made within it), and the card's result follows. Pull the network (or sign in to a network that still needs sign-in): no lookup while Windows does not report normal Internet access. No notification is ever raised by a test, History gets no row, and the state at the top is the same before and after.
t1. The strip on Home (request 13, part B). On a PC that uses its router's DNS (automatic DNS). Expected, under the state row and any card of the card slot: one card with a drawing and a sentence, and no connection cards or headings on Home (they are on Details, which the card's arrow opens). The drawing: "This PC", an eye on a dotted orange line, "Your router", then a question mark on a dashed line to "Not known" with a dashed outline; or, when the router passes lookups to Quad9 and the test has answered, a lock on a solid teal line to "Quad9". The sentence: "Readable on your network as far as the router. Beyond it, not known." or "... Encrypted from there to Quad9, as Quad9 reported at <time>." While the test runs: "Asking Quad9…". The state is `DNS Not Secured` in both.
t2. With Quad9 set on the connection: "This PC", a lock on a solid line, "Quad9", and "Encrypted from this PC all the way to Quad9." With fallback allowed (set by hand): the Partly Secured lock on a long-dashed line and "Encrypted from this PC to Quad9, unless Windows falls back to unencrypted DNS."
t3. With the WireGuard tunnel connected and asked first: a line per path under headings, "This PC" once at the left: `Asked first · VPN "<name>"` with "VPN" in a pill, then `Asked next · <your connection>` with its lock or eye, and with Tailscale `Asked for some names · Tailscale` with "VPN" in a pill ending at "Its own DNS". The sentence begins "Inside the VPN first, which DNS Guardian cannot see into. If it does not answer, lookups ...". With a rule for every name (r1): `Asked first · Rule for every name` with "Rule" in a pill, your connection headed `Your connection · <name>` without an order word, and "Sent by a rule to <where> first, which DNS Guardian cannot see into."
t4. `Use Quad9` when Quad9 already answers through the router (t1, second case). Expected: the button is offered as before, and under it "Quad9 already answers through your router. Set here too, it stays if the router changes, and lookups leave this PC encrypted." and "Windows asks you first, and you can undo it." Without a test result that says Quad9 answered, the first line is the ordinary one.
t5. The strip for the keyboard and Narrator. Tab reaches the strip once, as one card; Enter opens Details. Narrator reads "The path a lookup takes" and the sentence with each line in words; no part of the drawing is a stop of its own. In a contrast theme the lines and marks use Windows' colors and still differ by shape and line style (solid, dotted, dashed, pill).
t6. The strip in the smallest window and at Text size 200%, at 100%, 125% and 150%. Expected: nothing is cut off or covers another; the names under the stops wrap; when the card is too narrow for the drawing the drawing is not shown and the sentence is.
u1. How a change came about (request 14). With Quad9 set by hand on the connection and DNS Guardian running, switch the connection to `Automatic (DHCP)` in Windows Settings. Expected: History's newest row reads "<Quad9> → <Your router>" and under it "<connection> · switched to automatic on this PC, outside DNS Guardian", not "origin unknown"; opened, it has a row `Which program` with "Not known. DNS Guardian cannot tell which program changes DNS settings."; Home's line under the caption (step y1) and the `History` card on Details read "Last change: today <time>, <connection>, switched to automatic on this PC, outside DNS Guardian."; the notification reads `DNS Not Secured`, "The DNS settings of <connection> were switched to automatic on this PC, outside DNS Guardian. DNS was secured before."
u2. The other kinds, each made in Windows Settings: from automatic to servers set by hand: "set on this PC, outside DNS Guardian"; from one hand-set provider to another: "changed on this PC, outside DNS Guardian"; the same servers with DNS over HTTPS turned on or off, or fallback changed: "encryption setting changed on this PC, outside DNS Guardian"; joining another network on automatic DNS: "changed by the network"; a connection DNS Guardian has not seen: "first seen". A change made with `Use Quad9`, `Use automatic DNS` or `Restore previous settings`: "by DNS Guardian, at your request", and no row `Which program`. No row names a program.
u3. A change made while DNS Guardian was not running. Exit DNS Guardian, switch the connection to automatic in Windows Settings, start DNS Guardian. Expected: the row reads "... · switched to automatic on this PC, outside DNS Guardian, while DNS Guardian was not running".
u4. Rows recorded by earlier builds read in the new words too (the kind follows from the settings each row already holds); none still says "origin unknown".
v1. The strip as rows (request 16). This replaces, in steps t1 to t3, "This PC" and the headings above the lines (`Asked first · ...`, `Asked next · ...`, `Asked for some names · ...`, `Your connection · ...`), and the sentence under the strip where v3 and v4 give another. On a PC that uses its router's DNS. Expected: one row and no "This PC": the Wi-Fi or Ethernet icon with the connection's name under it, the eye on a dotted orange line, a router icon with "Your router", then a question mark on a dashed line to a dashed plate with the letters DNS and "Not known"; or, when the router passes lookups to Quad9 and the test has answered, a lock on a solid teal line to the teal closed DNS lock with "Quad9", while the state at the top stays `DNS Not Secured`. Nothing is drawn in a circle. Under a hairline, centered: "Readable on your network as far as the router." and under it "Beyond it, not known." or "Encrypted from there to Quad9, as Quad9 reported at <time>."
v2. With Quad9 set on the connection: the connection's icon and name, a lock on a solid line, the teal closed DNS lock with "Quad9"; "Encrypted from this PC all the way to Quad9." With fallback allowed: the amber DNS lock with "!" at the end. With another provider set by hand without encryption: the orange open DNS lock at the end, with that provider's name.
v3. With the WireGuard tunnel connected and asked first. Expected: two rows divided by a hairline. Row 1: "1" in a filled circle, the VPN icon with "WireGuard Tunnel" under it (the device, not the adapter's name), "VPN" in a pill on a teal line, the pill teal too (the tunnel is made by WireGuard's own driver), a filled neutral plate with the letters DNS and "Quad9" or "Its own DNS" under it. Row 2: "2", your connection's icon and name, its marks, its DNS lock. Centered at the bottom: "Windows asks 1 first, then 2." and "WireGuard encrypts what goes through it. Beyond it, DNS Guardian cannot see." With any other VPN asked first (not made by WireGuard's own driver; Tailscale as exit node is one, being on Wintun): the line and pill are neutral and the second sentence is "DNS Guardian cannot see inside this VPN." The caption under the state reads "WireGuard Tunnel · Checked today at <time>". With two tunnels of one product connected: `WireGuard Tunnel "<adapter name>"` on each.
v4. With a rule for every name (r1, on a guest only): row 1 has "1", a filter icon with "Rule for every name", "Rule" in a pill, a filled DNS plate with where the rule sends lookups; your connection's row has no number; "1 comes before your connections' own DNS servers."
v5. A VPN asked only for some names (Tailscale connected, not as exit node). Expected: no row for it on Home, so Home shows one row for your connection, without a number; on Details its card with the tag `Asked for some names` as before (p12, whose card is on Details). Connecting it raises no notification; "A VPN is now asked for some names" is gone.
v6. Narrator on the strip, two-row case: "Details: the path a lookup takes", then, for a VPN the app cannot vouch for, "Asked first, <VPN>: inside the VPN to its own DNS. Asked next, Ethernet 2: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9. DNS Guardian cannot see inside this VPN."; for the WireGuard tunnel, "Asked first, WireGuard Tunnel: encrypted inside the VPN to its own DNS. … Beyond the VPN, DNS Guardian cannot see." (reworded by decision 139: the order and the tunnel's encryption are each said once; what is drawn still has "Windows asks 1 first, then 2." and "WireGuard encrypts what goes through it."). One element; Enter opens Details.
v7. The rows in the smallest window, at Text size 200%, and in a contrast theme: the labels wrap; when the card is too narrow the drawing and its hairline are hidden and the explainer stays; in a contrast theme the locks, plates and numbers use Windows' colors and still differ by shape.
v8. History's row for a VPN asked for some names (owner, 2026-12-10). With DNS Guardian running, connect Tailscale (not as exit node), then disconnect it. Expected: no notification either time. History gets a row each time, with the gray mark: in bold `"Tailscale" is now asked for <n> names by name-resolution rules.`, where n is the number `Get-DnsClientNrptPolicy -Effective` lists for it, and later `"Tailscale" is no longer asked for some names by name-resolution rules.`; under each "Tailscale · how it changed is not known"; opened, `To` reads "<n> names" or "No names" with "Sent to it by name-resolution rules. Which names is shown on Details, not kept here." No name of a rule and no DNS server address is in the row or in `dns-change-history.json`. Connected already when the app starts for the first time after this build: no row.
v9. "Your router" in the strip (v1) is drawn as a box on the network, not with the Ethernet icon the row starts with.
v10. The tunnel's driver is read without administrator rights. Start DNS Guardian from the Start menu as an ordinary user, with the WireGuard tunnel connected and asked first. Expected: the tunnel's line and `VPN` pill are teal and the explainer says "WireGuard encrypts what goes through it. Beyond it, DNS Guardian cannot see." (seen on the development PC with build 0.1.1124.0, not elevated). With Tailscale as exit node, or any other VPN: neutral, "DNS Guardian cannot see inside this VPN."
v11. Beyond the tunnel (owner, 2026-12-10). With the WireGuard tunnel connected and asked first, and its DNS server passing lookups to Quad9 as plain DNS. Expected on Home, after the test has answered: "Windows asks 1 first, then 2.", "WireGuard encrypts what goes through it." and "Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at <time>." On Details, `Ask Quad9` reads `Quad9 answered, and received the lookup as plain DNS. It went through WireGuard Tunnel "<adapter name>", which encrypts what goes through it.` With another VPN asked first: "DNS Guardian cannot see inside this VPN." followed by the same "Beyond the tunnel ..." sentence, and on Details "..., which may protect it in its own way." With any other answer from the test, or none: no "Beyond the tunnel" sentence.
v12. A router that forwards plain DNS to Quad9 (owner, 2026-12-10). On a network whose router has Quad9's addresses (`9.9.9.9`, `149.112.112.112`) set as ordinary DNS servers, without DNS over HTTPS or DNS over TLS, with this PC on automatic DNS and no VPN connected. Expected after the test has answered: the state is `DNS Not Secured`; the row is the connection's icon and name, an eye on a dotted orange line, "Your router", an eye on a dotted orange line, and at the end the orange OPEN DNS lock with "Quad9" under it, not the teal closed lock; the explainer reads "Readable on your network as far as the router." and "Readable from there to Quad9, as Quad9 reported at <time>." On Details, `Ask Quad9` reads "Quad9 answered, and received the lookup as plain DNS, without DNS encryption." The mark says how the lookup travelled, not who answered: Quad9 answering does not earn the closed lock. For comparison, with the router set to Quad9 over DNS over HTTPS or TLS the same row ends in the teal closed lock (v1), and with a VPN asked first its row ends in the neutral DNS plate whatever the test answered (v3, v11).
w1. The DNS square (owner, 2026-12-10). This replaces, wherever steps p9, r1 and others name it, the mark of two angle brackets with three dots. With a VPN asked first (or, on a guest, a rule for every name). Expected: Home's top mark is a square tile with rounded corners and the letters DNS cut out of it, white in the dark theme and near-black in the light theme, with no lock shape; the end of the VPN's (or the rule's) row in the strip is the same square, smaller; the notification-area icon is the same square, white on a dark taskbar and near-black on a light one, and the letters, which are scaled and soft at the smallest size, can be made out at display scale 100% (16 pixels) and read at 125% (20) and 150% (24); the notification "DNS via VPN" carries the same image. The dashed plate for "Not known" at the end of a row is as before.
w2. The top mark is not the row's end mark. On a network whose router forwards lookups to Quad9 encrypted (v1, second case): the top mark is the orange open lock of `DNS Not Secured`, while the row ends in the teal closed lock. Only in `DNS via VPN` and `DNS via Rule` are the two the same mark.
w3. The DNS square in a contrast theme: the top mark and the row's end are painted in Windows' text color, and the letters are still cut out.
x1. The window's size (owner, 2026-12-10). This replaces "the window is about 460 by 640" in step a. Start DNS Guardian. Expected: the window is 640 units wide (640 pixels at display scale 100%, 800 at 125%, 960 at 150%), and exactly as tall as Home's content: the last card (`Settings`) ends one margin above the bottom edge, nothing scrolls, and no empty space is left under it. The width grows with Windows' Text size: 960 units at 150% and 1280 at 200%, or the work area's width less a small margin at each side where that is less, so that Home's lines break in the same places as at 100%.
x2. The height follows Home. With the window open on Home: close the first-run card; let the state change (connect or disconnect a VPN, set or remove Quad9); change Windows' Text size. Expected each time: the window becomes shorter or taller at once so that Home again fits exactly; after a change of Text size it also becomes wider or narrower, as x1 says. Opened from the tray icon, the bottom edge stays where it is and the top moves; opened from the Start menu and not moved, the top left corner stays.
x3. Your own size is kept. Drag an edge of the window to another size, then repeat x2. Expected: the window keeps your size through every change, until DNS Guardian exits; started again, it fits Home again. A maximized window stays maximized and is not resized; restored, it fits Home again if you did not resize it by hand.
x4. Other pages do not resize the window. From Home open Details, Change DNS, History, Settings and Technical details. Expected: the window keeps the size it had on Home, and each page scrolls inside it. Back on Home the window fits Home again (not after x3).
x5. A work area too short for Home. At Text size 200% on a small screen, or with display scale 150% on a screen 768 pixels high. Expected: the window is no taller than the work area less a small margin above and below, Home scrolls inside it, and nothing is cut off; never shorter than the smallest height. On a work area narrower than the width x1 names (for example Text size 200% on a screen 1280 pixels wide at display scale 100%) the window is as wide as the work area less a small margin at each side, and Home's lines wrap sooner.
z1. DNS servers by kind on Details (owner, 2026-12-10). Open Details. Expected on each connection's card, where there was one row `DNS servers`: a row `IPv4 DNS servers` and a row `IPv6 DNS servers`, as Windows Settings lists them, each with its own addresses, the provider's name in parentheses when the addresses are a provider's DNS Guardian knows, and how they were set. Check three settings made in Windows Settings: (a) Quad9 on both kinds: "9.9.9.9 and 149.112.112.112 (Quad9). Set manually on this PC." and "2620:fe::fe and 2620:fe::9 (Quad9). Set manually on this PC."; (b) Cloudflare on IPv4 and Quad9 on IPv6: "1.1.1.1 and 1.0.0.1 (Cloudflare). …" and "2620:fe::fe and 2620:fe::9 (Quad9). …"; (c) IPv4 only: one row `IPv4 DNS servers` and no row `IPv6 DNS servers`. With IPv4 set by hand and IPv6 left automatic, each row says how its own kind was set; the sentence "IPv4: … IPv6: …" no longer appears. A connection with no DNS server at all keeps one row `DNS servers` "No DNS server reported". A rule's card keeps its single row `DNS servers` (one address that stands alone), and Home shows no addresses.
z2. DNS servers by kind in History. Open a row about a change of a connection's servers. Expected: under `From` and under `To`, a small label `IPv4 DNS servers` with that kind's addresses under it, the provider in parentheses when recognized, then "· set on this PC" or "· provided by the network", and the same for `IPv6 DNS servers` when that kind has servers; under them the encryption setting alone ("DNS over HTTPS required", "No encryption"), and the DNS over HTTPS address when one is set. Rows about a rule or about a VPN asked for some names are unchanged.
z3. For a screen reader the same split is heard: a connection's card on Details says "IPv4 DNS servers: …" and "IPv6 DNS servers: …" in place of one list of every address, and a History row says "From IPv4 DNS servers: …; IPv6 DNS servers: …". Technical details is unchanged (it already lists `IPv4 DNS` and `IPv6 DNS`).
z4. The sentence under `DNS Secured` names the provider (owner, 2026-12-10). With Quad9 set: "Encrypted Internet DNS lookups are sent to Quad9". With an encrypted DNS server DNS Guardian does not know by name: "… are sent to Unknown". The caption under it is then only "Checked today at <time>" with `Check again`; it no longer begins with the provider. With a VPN that also uses its own DNS: "Encrypted Internet DNS lookups are sent to Quad9. A VPN or virtual network also uses its own DNS." The other states keep their sentences, and their captions still begin with who answers ("Your router · Checked today at …").
z5. The line "Last change" does not say "changed on this PC" (owner, 2026-12-10). After one hand-set provider was replaced by another in Windows Settings, Home's line and the `History` card on Details read "Last change: today <time>, <connection>, outside DNS Guardian." The other kinds keep their words ("switched to automatic on this PC, outside DNS Guardian", "set on this PC, outside DNS Guardian", "encryption setting changed on this PC, outside DNS Guardian", "changed by the network", "first seen"). History's own rows and the notification still say "changed on this PC, outside DNS Guardian".
z6. Hover text in Home's strip (owner, 2026-12-10). Rest the pointer on each picture of the strip. Expected in `DNS Not Secured` behind a router: on the icon at the start, the connection's name, the adapter's description as Windows gives it, and "DNS servers: Provided by the network."; on the router's icon, "IPv4: <the router's address>" (and "IPv6: …" when Windows holds one) and "Provided by the network."; on the mark at the end, "Which DNS service answers behind this stop is not known from this PC.", or after Quad9's test answered "Quad9 answered a test lookup at <time>. Its addresses are not known from this PC.", or "The DNS service named itself <name> when asked at <time>. Its addresses are not known from this PC.", never an address. Expected in `DNS via VPN`: on the tunnel's icon, the device as Windows names it ("WireGuard Tunnel"), "Named "<adapter>" in Windows" and "IPv4: <the tunnel's DNS server>"; on its end mark, "Its own DNS" with the same addresses, or the sentence about Quad9's test; on your own connection's row as above, and on an end set on this PC the provider's name with "IPv4: …" and "IPv6: …". A rule's row has no hover text. Every address shown is also on Details. The hover text is larger at Text size 200% and in Windows' colors in a contrast theme.
z7. The hover text changes nothing else. Press Tab through Home. Expected: the strip is still one stop, Enter still opens Details, and no picture of the strip takes the focus. A screen reader reads the strip's card as before (step t5); the hover texts are not part of it. Clicking a picture opens Details as clicking anywhere on the card does.

**Changed on 2026-12-11 by request 17 ("Home reviewed").** Read the steps above with this table; steps aa1 to aa16 are new.

| Where a step above says | It is now |
|---|---|
| `Use Quad9` or `Use automatic DNS` at the right of Home's header, with one or two lines of reason under the header (steps c, g, l, y3 and others) | One card under the header (after the strip in `DNS via VPN` and `DNS via Rule`): title, the tag `Recommended` when it is, the reason, and the button at the right (aa3 to aa6) |
| The caption "<who answers> · Checked today at <time>" and under it the line "Last change: …" with the link `History` (steps y1 to y3, z4, z5) | One small line: "Checked today at <time>", `Check again`, " · ", the last change in short form, " · ", the link `History` (aa1) |
| "Encrypted Internet DNS lookups are sent to Quad9" (z4) | "Lookups go to Quad9, encrypted." Every sentence under a state now ends with a full stop (aa2) |
| The card "A VPN, a work account or DNS rules were found" on Home (step k and others) | Gone from Home. The dialog after `Use Quad9` is unchanged (aa7) |
| The strip's sentence "Encrypted from this PC all the way to Quad9." | Not shown, except in a window too narrow for the drawing (aa8) |
| "Readable on your network as far as the router. Beyond it, …" with "as Quad9 reported at <time>" or "names itself" (steps t, v12 and others) | One short line without the time or the name (aa8); both stay in the hover text and on Details |
| The card and page `Change DNS`; its `Other options` section (steps i, m, n, x, x4, y1, y8) | The card and page `DNS setting`; a flat list with no section to open (aa9 to aa12) |
| The row `Previous settings`, "From before DNS Guardian's last change" (step n) | The row `Your previous settings`, with what they were and when they were saved (aa11) |
| The row `Automatic DNS`, "From the network. Usually not encrypted" (step n) | The row `Automatic`, "From your network. Usually not encrypted" |
| The card `Ask Quad9` with the button `Test` (steps q1 to q5) | The card `Checked with Quad9`, no button: use `Check again` on Home where a step says `Test` (aa13) |
| "One lookup, just now. It shows this lookup, not every lookup." (q2) | "One lookup, not every lookup." |
| "Ask Quad9, below, shows whether Quad9 answers behind this rule." (r2) | "Checked with Quad9, below, shows whether Quad9 answers behind this rule." |
| "open Change DNS and choose Use automatic DNS" in What you can do | "open DNS setting and choose Automatic" |

ac. When Windows ends the app (decision 123). On guests. After each step read the Application log for records that name DnsGuardian: "Application Hang" (1002), "Application Error" (1000) and Windows Error Reporting (1001).

ac1. An update while the app runs, the window open and in front. Install a newer package the README's way. Expected: the app ends within a few seconds; the installer is not held up for half a minute; no record. Windows does not start the app again by itself (not built).

ac2. The same with the window closed to the notification area, and once more with a page other than Home open. Expected: as ac1.

ac3. Uninstalling while the app runs (Settings > Apps > Installed apps). Expected: the app ends; no record. NOT SEEN by the developer: whether Windows tells the app first, as it does for an update.

ac4. Signing out, and restarting Windows, while the app runs. Expected: no record, and Windows is not held up by the app.

ac5. Closing by a person still sends the app to the notification area: the window's Close button with the pointer, Alt+F4, the system menu's `Close`, and `Close window` on the taskbar button. Expected for each: the window goes, the icon stays, the app keeps running; the notice that it keeps running comes the first time only.

ac6. Task Manager's `End task` on the app's row. Known and not a fault: Task Manager sends the same "close" a person does, the app goes to the notification area, and Task Manager ends it by force some seconds later with an "Application Hang" record. Say whether it is still so.

ac7. Exit from the notification area's menu with the window open and in front (keyboard: focus the icon, open the menu, choose `Exit`). Expected: the app ends; no record.

ac8. Windows ends the app while a DNS change waits for its check (start `Use Quad9`, approve, and install a newer package within the next seconds). Expected: the app ends; the helper, not hearing from the app, puts the settings from before the change back; after the update the app shows what Windows holds. NOT SEEN by the developer. (Since decision 125 the app waits for the check at an update: steps af1 to af6 replace this step.)

ad. Why the last check was made (from the run on 0.1.1153.0, its draft 21). On Technical details, the card with "Windows network status changes: …" ends with "Last check: <reason>." Read it after each step, without choosing `Check again` unless the step says so.

ad1. Start the app from the Start menu and open Technical details. Expected: "Last check: made when DNS Guardian started."

ad2. On `DNS setting` choose `Use Quad9`, approve, close the result card, open Technical details. Expected: "Last check: made for a DNS change you chose in DNS Guardian." The same after `Use automatic DNS`, after `Restore previous settings`, and after a declined prompt. A change signal from Windows can follow a change within seconds; "made because DNS settings may have changed." is then also right. "requested with Check again." is a fault.

ad3. Close the window with its X, open it again from the notification area, open Technical details. Expected: "Last check: made when the window was opened again."

ad4. Choose `Check again` on Home, open Technical details. Expected: "Last check: requested with Check again."

ah. A breadcrumb in place of the page title (owner, 2026-12-12; `docs/ux-brief.md`, section 6, entry 75). It replaces "the page's title" wherever earlier steps name one. Seen by the developer at Text size 100% only.

ah1. The steps. Open each page each way. Expected, where the title stood, in the title's size: from Home's card `DNS setting`, "Home > DNS setting"; from the strip and then `Technical details`, "Home > Details > Technical details"; from Home's link `History`, "Home > History"; from Details' card `History`, "Home > Details > History"; `Settings`, "Home > Settings". The earlier steps are quieter than the last and are links; the last is the page's name and is not a link. Home has no breadcrumb.

ah2. The breadcrumb and Back agree. On "Home > Details > Technical details" choose `Details` in the breadcrumb. Expected: Details, with "Home > Details"; Back now leads to Home and is named "Back to Home". From "Home > Details > History" choose `Home`: Home, and no page is left behind it.

ah3. Where it does not fit. In the smallest window, and at Text size 200% (Settings, Accessibility), at display scale 100%, 125% and 150%. Expected: the earlier steps fold into "..." ("... > Technical details"); choosing "..." opens a short list of them, and choosing one goes to that page; the page's name is never cut off and nothing covers anything.

ah4. Going back. The Back arrow, Alt+Left and the mouse's back button go back one page as before. Backspace does too. Expected of Backspace: on Home nothing happens; with one of the app's questions open ("Use automatic DNS?") nothing happens behind it; and the page it leads to is the one Back names.

ah5. Keyboard and Narrator. When a page opens, the focus is on Back. Tab then goes to the breadcrumb, which is one Tab stop as in Windows Settings: its first link has the focus, the Left and Right arrows move between `Home`, `Details` where there is one, and the page's name, and Tab goes on into the page. The page's name, the last step, can take the focus by the arrow keys and does nothing when pressed. Reached by Tab, Narrator calls the breadcrumb a group and its steps "breadcrumb bar item, 1 of 2". All of this is how the standard control behaves, and is accepted (owner, decision 136). The focus never starts on a button that changes DNS. Narrator, when a page is shown (decisions 132, 134, 137 and 139): first the page's name, then where Back leads, once, on every way. Where the focus moves to Back (a page opened from Home; a page opened with the keyboard from a card; the breadcrumb with keys): "DNS setting", then Narrator's own "Back to Home, button". Where the focus is on Back already and stays there (Enter on Back, Backspace, Alt+Left, a click on the breadcrumb, and a click on a card or link that opens a page: `Technical details`, `History` and `See what was found` on Details, `Your DNS settings stay in Windows` on Settings): the app says both in one message, "Details. Back to Home." or "Technical details. Back to Details." (in builds 0.1.1164.0 and 0.1.1166.0 only "Details" was heard there, drafts 26 and 27; after a click on a card still only the page's name in 0.1.1168.0, draft 28). After a click on Back itself: the app says the page's name alone, "Details", and Narrator then reads "Back to Home, button" by itself (in 0.1.1168.0 the app said it too, and it was heard twice; draft 28). A click on a card does not move the keyboard focus onto the card; Tab still reaches every card. Coming back to Home: "Home", then "Check again, button". Write down what is said each time; say if Back is said twice or not at all. With H the breadcrumb is read as a heading of level 1 with the page's name. On Home the strip card is read "Details: the path a lookup takes".

ah6. Where a page was. Make the window small enough that Details scrolls, with no section open, scroll down, and open `Technical details`. Go back by the Back arrow. Expected: Details is where it was scrolled to, and stays there (watch for a jump in the first second). The same by the breadcrumb's `Details`, by Backspace, by Alt+Left, and from `History`. The same with the keyboard only: Tab to a control of Technical details, then Backspace; and Tab to the breadcrumb, Right arrow to `Details`, Enter. In each case the focus ends on Back and the page has not moved. (In builds 0.1.1161.0 and 0.1.1162.0 the page was put back and then moved when the focus had been in the page or the breadcrumb.) Sections: open one of Details' sections, scroll down, go to `Technical details` and back. Expected: the section is closed again (owner, 2026-12-13: sections are closed whenever a page is shown), and the page, now shorter, is about where it was scrolled to, at its end if it was scrolled further than it now reaches. A page that is opened again from Home starts at its top with its sections closed. On Technical details `DNS servers and encryption settings` is open and `All network adapters` closed each time the page is shown.

ah7. No right-click menu. Right-click the Back arrow and each step of the breadcrumb. Expected: no menu for going back.

ah8. In a contrast theme. Expected: the breadcrumb is in the theme's own colors, the links can be told from the page's name, and the focus rectangle shows on each link. The earlier steps and "..." are in the theme's color for links (in Aquatic a light blue), the page's name and the chevrons in its color for text; a step changes color under the pointer. Look at Technical details through Details in each of the four themes Windows comes with, and check that every part can be read against the page. (In build 0.1.1161.0 all parts were in the text color and nothing changed under the pointer.)

ai1. The path in three parts (decision 133; `docs/ux-brief.md` section 6, entry 76). On a home network with automatic DNS: Home's strip shows the connection, "Your router" and the DNS service, as before. Choose `Use Quad9`: expected, the row keeps its three parts, "Your router" stays in the middle, both stretches carry the lock, the end is Quad9 with the closed lock, and no sentence stands under the strip. With `Use Quad9 without malware blocking`: the same. With a provider typed into Windows Settings without encryption (1.1.1.1): both stretches carry the eye, the end is Cloudflare with the open lock, "Readable from this PC all the way to Cloudflare." With encryption "preferred" set in Windows (fallback allowed): both stretches carry the lock with fallback.

ai2. What the stop is called. Compare with `ipconfig /all` or Windows Settings on the guest. A DNS server that is the default gateway: "Your router". A DNS server at a local address that is not the gateway (type another device's address, such as 192.168.x.53, as the DNS server): "A DNS server on your network", a different picture, and "Readable as far as the DNS server on your network. …". With no DNS server at a local-network address (a provider's servers, such as 1.1.1.1), a connection with no gateway, or with a gateway in 100.64.0.0/10 (a phone's hotspot or a cellular connection may give one): "This network". A DNS server at a local-network address decides first, whatever the gateway: with no gateway it is "A DNS server on your network", and a gateway in 100.64.0.0/10 that is also the DNS server is "Your router" (corrected after the run on 0.1.1166.0, which found this line at odds with entry 76; entry 76 is right). Say what the guest's gateway was in each case.

ai3. Hover text and Narrator. Rest the pointer on the middle stop: with Quad9 set, "IPv4 default gateway: <address>" and "Passes these lookups on and cannot read them."; with a provider unencrypted, "Passes these lookups on and can read them."; with the router answering, its DNS addresses, how they were set, and "Answers these lookups and passes them on." Narrator on the strip card says the same in a sentence (reworded by decisions 138 and 139), and where the first row is your own connection that sentence is all it says of the path: the sentence under the drawing is not read after it, because it says the same again. With Quad9 set, "Ethernet: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9."; with the router answering and Quad9 found beyond it, "Ethernet: readable by others to your router, which answers these lookups and passes them on, then encrypted to Quad9." (or "…then readable by others to Quad9.", or "…then on to Quad9, though how is not known."); with nothing known beyond it, "…then on to a DNS service that is not known."; with fallback allowed, "…then encrypted to Cloudflare, unless Windows falls back to unencrypted DNS." (the fallback said once in all); with a provider unencrypted, "…which passes these lookups on and can read them, then readable by others to Cloudflare." Still read after the row, because the row does not say it: "Asking Quad9…" while the test runs, and "Not checked without Internet access." after "Ethernet: how lookups travel is not known." With a VPN asked first the rows begin "Asked first," and "Asked next," and the order is not said again: "Asked first, WireGuard Tunnel: encrypted inside the VPN to Quad9. Asked next, Ethernet: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9. Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at <time>." (the VPN's row ends "to its own DNS" until Quad9's test has answered). In History, a connection seen for the first time is read "<connection>, first seen: <who answers>." Write down each as heard.

ai4. Details. Each connection card has "IPv4 default gateway" (and "IPv6 default gateway" where Windows holds one) after the DNS servers, with the address Windows shows. A connection without a gateway has no such row. Narrator reads the row. Known and accepted: the gateway is read when the app reads the connections (a network or DNS change, `Check again`, the window opened); a default route that changes by itself with nothing else is shown at the next reading, not at once.

ai5. A VPN asked first, and a rule for every name: the VPN's or the rule's row has no middle stop; the person's own connection under it has its three parts.

ai6. Without Internet access: the three parts stand, both stretches are "not known", and the hover text of the stop says nothing about what it does.

ai7. Sizes. Text size 100% and 200%, the smallest window, display scale 100%, 125% and 150%, light, dark and a contrast theme: three stops and two marks fit in every row, the label "A DNS server on your network" wraps and is not cut, nothing covers anything. Where the window is too narrow for the drawing the sentence stands in its place, as before.

ai8. Not stored. After all of the above, search the app's files (LocalState, and ProgramData\AppThrive after a change) for the gateway's address where it is not also a DNS server: it must not be there. History and notifications must not show it either.

aj1. The keyboard focus stays where it is on Home (decision 141; point FS of the run on build 0.1.1169.0). On Home, Tab to the card with the path, to `Settings`, and to the link `History` in turn, and each time cause a new reading without touching the app: change DNS in Windows Settings and save, connect or disconnect a VPN, or wait for the reading after a network change. Expected: the focus is on the same control before and after, the focus rectangle does not move, and Narrator is not moved. The state's name and sentence are still said once when the state changes. After `Check again` is chosen the focus is on `Check again`, as that is where it was. When Home is shown the focus is on the card with the path (step aj6). The first reading after the app starts counts too (draft 29 of the run on build 0.1.1173.0): start the app, Tab to the card with the path, and cause a reading in a new minute.

aj2. "Asking Quad9…" with Narrator (was not reached on build 0.1.1169.0; the row's words changed with decision 145, step aj7). With the focus on the card with the path, change DNS in Windows Settings to a DNS server on the network and save; within the next seconds have Narrator read the current item again (Narrator+Tab). Expected: the row ending "…then on to a DNS service that is being checked.", then "Asking Quad9…"; once the test has answered, read again, the row with what the test found. The card is the same control throughout: Narrator does not say it anew by itself when its words change.

aj3. A click beside a link (point FX a). On Home click in the empty part of the line "Last change … · History": just right of the link, 100, 300 and 500 units right of it, and under it. Expected: only a click on the word `History` opens History. The same for `Try another browser` on Details where that link is shown. Tab still reaches each link and Enter opens it.

aj4. History, a connection first seen, with Narrator (point FU): "<day> <time>. Ethernet 2, first seen: Your router. IPv4 DNS servers: <address>, provided by the network, No encryption." There is no "To" before the servers, as there is nothing they changed from. A row of a change still says "From … To …".

aj5. The components' versions (decision 142). On Technical details the card `Build` has two lines: the build line as before ("Version <number>, installed package …, running without administrator rights."), and under it "Components in use: .NET <version>, Windows App SDK <version>, Windows Community Toolkit <version>." Expected: three versions, none "(version not reported)"; the Windows App SDK's agrees with the Microsoft.WindowsAppRuntime package Windows lists (`Get-AppxPackage Microsoft.WindowsAppRuntime.2*`, the newest); the text can be selected and copied; it is whole at Text size 200% and in a contrast theme. Write the line down as shown. The line names the runtime the app has loaded: when Windows installs a newer Windows App SDK runtime while the app runs, the line names it from the app's next start.

aj6. No control has the focus when Home is shown (owner decision 146, replacing decision 144's card; drafts 29, 30 and 31). This replaces what steps a and f of the redesign's list and the step of the notification's `Use Quad9…` say of the focus on Home. Each of these in turn, in a minute other than the one "Checked today at" shows, and once in the same minute: start the app from the Start menu, by a click and by keys; open Details and come back with a click on Back, and with Backspace; the same from History, opened with its link, and from Settings; close the window and open it from the notification area; choose `Use Quad9` (by a click, by Enter, by Alt+U) and approve; `Use automatic DNS` and approve; close the introduction and the Start with Windows offer with their X, by Enter; close the result card with its X, by Enter. Expected after each, at once and 4 seconds later: no control has the keyboard focus (the element with the focus is the page's scroll viewer, a pane); no focus rectangle anywhere; no focus event names `Check again`, the card with the path or any other control, not for a moment either; Enter and Space do nothing; the arrow keys scroll Home where it is longer than the window. The first Tab then goes to `Check again`, with its rectangle, and Shift+Tab in its place to the last control of Home. Tab right round Home and round Details: every control is reached once, in the order of before, and Tab never stops on something that is not drawn; Shift+Tab from the first control of Details goes to Back. With Narrator: "Home" where Home was shown again and nothing after it; at a start and a reopen the window's title; say what else is said, if anything ("pane", "scroll viewer"). Narrator's own moves (Narrator key + Right, and scan mode) still reach every control, and Space or Enter then presses it. At Text size 200% in the smallest window: Home is at its top after Backspace, a click on Back and a reopen, with the state's name in view. A click on an empty part of Home with the focus on `History`: no control has the focus afterwards. The confirmation `Change DNS to Quad9 on this PC?` (a guest with a sign of an organization), cancelled: where is the focus? Tab to `History`, switch to another window and back: the focus is on `History`; the same with `Check again`. Then `Check again` itself: Tab or click to it, press it with Enter, with a click and with Alt+C, in a new minute. Expected: the focus stays on `Check again` each time (with Alt+C, wherever it was), and nothing is said but a change of state. The line "Checked today at <time>" with the button looks as it did on build 0.1.1173.0.

aj7. The end of the path while Quad9 is being asked (owner decision 145; D7 of the run on build 0.1.1173.0). On automatic DNS behind a router, with the window open, each in turn: press `Check again`; change DNS in Windows Settings to a DNS server on the network and back to automatic; connect and disconnect a VPN, once slowly and once twice within ten seconds. Record Home several times a second from the change until 5 seconds after the answer. Expected from the first reading after the change until the test answers: the row's first stretch as it will stay (the eye, to `Your router`); the second stretch a grey dashed line with a small turning ring; at the end a turning ring with "Asking Quad9…" under it; under the drawing "Readable as far as your router. Asking Quad9 where lookups go from there."; the sentence under the state "Lookups leave this PC without encryption. Whoever runs this network can see which websites you look up." Expected at no moment before the answer: "Not known" at the end, the question mark, or "and possibly your Internet provider". After the answer: what the test found, as before (Quad9 with its stretch, or "Not known" with "and possibly your Internet provider" where another service answered). How long it turns: some seconds as a rule; when two changes fall within ten seconds, at most ten seconds longer, never 40. Give the times. With Quad9 set on this PC (`DNS Secured`), and with 1.1.1.1 set: nothing turns and nothing says "Asking Quad9…" on Home, at `Check again` too. With the window closed to the notification area: change DNS in Windows Settings; no lookup of Quad9's test name is made (the guest's DNS client log, or a capture); open the window: the end of the path turns and then shows the answer. Narrator on the card while it turns: the row ends "…then on to a DNS service that is being checked.", then "Asking Quad9…"; nothing is said by itself when the answer comes. In a contrast theme, at Text size 200% and with Windows' animation effects off: the rings and "Asking Quad9…" are whole and readable (say whether the ring turns with animations off). Details, card "Checked with Quad9": "Asking…" while the test runs, then the result, as before.

ag. A faster check after `Use Quad9` (owner decision 127). On guests. None of this has been timed by the developer.

ag1. Choose `Use Quad9` and approve. Expected: "Checking that the Internet still works" shows for about 1 to 2 seconds (decision 132; it was 3 to 4), counted from the moment the Windows prompt closes, then the result card "Quad9 is set on <connection>". Give the seconds on three tries, and say whether "Checking…" can be read at all in that time or only flashes. The same for `Turn off` and `Turn on` in the Quad9 card. The first change after an install can take a second longer (the helper's first start).

ag2. Where Quad9 does not answer (block 9.9.9.9, 149.112.112.112 and Quad9's IPv6 addresses for the guest on the host or the router, port 443). Choose `Use Quad9` and approve. Expected: after at most about 11 seconds, "The change was undone" with "A test lookup through Quad9 got no answer, so your previous settings were put back. Try again later."; Windows holds the settings from before.

ag3. The connection gone. Choose `Use Quad9`, approve, and disconnect the guest's network adapter from its network as fast as you can, within the first second. Expected, either of two, both ending with the previous settings put back: after about 30 seconds "The change was undone" with "Windows stopped reporting Internet access after Quad9 was set, so your previous settings were put back." (Windows noticed before the watch ended); or after at most about 9 seconds "A test lookup through Quad9 got no answer, so your previous settings were put back. Try again later." (the connection went during the lookup). Say which, and when the disconnect came. If the change was kept because the disconnect came after the lookup was answered, say so: that is the next case. Then the disconnect about five seconds after the approval, when the change has been kept: expected, and known (decisions 127 and 132): the change stays, Home shows what Windows reports, and `Your previous settings` is offered.

ag4. `Use automatic DNS` from Quad9. Expected: unchanged, about 8 to 9 seconds of "Checking that the Internet still works".

ag5. The result card after the Internet has gone (decision 135). Choose `Use Quad9`, approve, wait for the card "Quad9 is set on <connection>", and disconnect the guest's network adapter. Expected: Home's header says `No Internet`; the card still stands with `Restore previous settings`, and its sentence, "Windows reported Internet access after the change. Your previous settings are saved. …", is still true. Nothing on Home says that Windows reports Internet access now.

ag6. The result card after the settings are changed elsewhere (decision 137). Choose `Use Quad9`, approve, and leave the card "Quad9 is set on <connection>" open. In Windows Settings set the connection's DNS back to automatic. Expected: once the app has noticed the change, the card is gone; History has both changes; Home offers `Use Quad9` again. The same after `Use automatic DNS` ("DNS now comes from the network"), then a DNS server typed in Windows Settings. A VPN connecting, or a change on a VPN's adapter, does not close the card.

af. A change the app is ended during (owner decision 125; from step ac8 of the run on 0.1.1155.0). On guests. After each step read the Application log for records that name DnsGuardian, as in step ac. None of these has been seen by the developer.

af1. An update during the check, the README's way. (Since decision 132 the check after `Use Quad9` lasts only about 1 to 2 seconds, too short to reach by hand: use `Use automatic DNS` from Quad9, whose check still lasts about 8.) Choose `Use Quad9`, approve, and start the install of a newer package at once, so that Windows begins to replace the package while Home says "Checking that the Internet still works". Expected: the app does not end at once: it stays until the check has ended, then ends by itself within a second or two, at most about 20 seconds after Windows began; the installer waits that long and then finishes. No "Application Hang" record. After the update, start the app: `DNS Secured`, "In use: Quad9", `Your previous settings` offered, and History's row "… to Quad9, …, by DNS Guardian, at your request" as after any kept change. Note the seconds from the start of the deployment to the end of the app's process.

af2. The same when the change is put back. As af1, and disconnect the guest's network adapter from its network right after the approval, so that the check fails. Expected: either the check ends within 20 seconds and the app records "The change was undone" as always, then ends; or the 20 seconds are over first, the app ends, the helper puts the settings back, and at the next start History has the row of af4. Say which was seen, with the times. No "Application Hang" record.

af3. A sign-out during the check. Choose `Use Quad9`, approve, and sign out within the next seconds. Expected: the app ends at once, as in step ac4; Windows shows no screen that names DNS Guardian as holding up the sign-out. Windows ends the helper too, so Quad9 stays set and unchecked (seen on build 0.1.1158.0; decision 126). After signing in and starting the app, expected since the build after 0.1.1158.0: no Windows prompt and no change; no notification; Home `DNS Secured`, "In use: Quad9", and the small line "Last change today <time>, by DNS Guardian", where the time is that of the change, not of this start; History's newest row "<before> → Quad9" with "<connection> · by DNS Guardian, at your request" at that same time, and nowhere "outside DNS Guardian"; on `DNS setting`, `Your previous settings` with "<what it was>. Saved today at <time of the change>" and `Restore`. Should Windows hold the settings from before the change instead (the helper got to put them back): the row of af4. Say which was seen.

af4. The app ended by force during the check. Choose `Use Quad9`, approve, and while Home says "Checking that the Internet still works" end the app's process from an administrator console (`Stop-Process -Name DnsGuardian.App -Force`). Expected: Windows holds the settings from before the change within seconds (the helper put them back). Start the app from the Start menu. Expected: no Windows prompt and no change; Home says `DNS Not Secured` and offers `Use Quad9`; Home's second small line reads "Last change today <time>, not kept by DNS Guardian", with the link `History`; History's newest row has the headline "The change was not kept" and under it "<connection> · not kept, DNS Guardian was ended before its check", with the time the change was applied; opened, it shows the settings in place and, under "What happened", "DNS Guardian made a change at your request and was ended before it could check that the Internet still works. The change is not in place: these are the settings found when DNS Guardian next started." There is no card about it on Home and no notification.

af5. The row is written once. Exit and start the app again after af4. Expected: no second such row. A start after an ordinary exit, with no change interrupted, adds no such row either.

af7. The way back after af3. In the state af3 left with Quad9 in place, choose `Restore` on `Your previous settings` and approve. Expected: the settings from before the change are in place again (automatic DNS, if that is what the guest had), and the row is gone.

af6. An update while the Windows prompt is still open (choose `Use Quad9` and start the update before answering the prompt), and an update while no change runs. Expected: the app ends at once, as in steps ac1 and ac2; no wait. (Failed on 0.1.1158.0 and 0.1.1159.0, draft 23: the app was closed as hung after about 36 seconds; fixed in the build after 0.1.1160.0.) The prompt stays on screen after the app has gone, because an app cannot take a Windows prompt away. Then answer it Yes and, on another try, No. Expected both times: nothing is changed in Windows, and no window or message of DNS Guardian's appears.

ae. One Quad9 card on `DNS setting` (owner, 2026-12-12; `docs/ux-brief.md`, section 6, entry 73). This replaces, in steps aa10, aa12 and aa16 and in step i of round 9, the row `Quad9 without malware blocking` with its button `Use`: that row is gone. Everything else in those steps stands. The steps that change DNS are for a guest.

ae1. Neither Quad9 choice in use (automatic DNS, or another provider set in Windows). Open `DNS setting`. Expected: the first card is one row: `Quad9`, the tag `Recommended`, "Encryption required. Quad9 states that it blocks websites known to spread malware or steal passwords, and that it does not keep a record of your IP address.", and the filled button `Use Quad9`. No row or button anywhere on the page names "without malware blocking". `Automatic` follows as before.

ae2. Choose `Use Quad9` and approve; open `DNS setting` again. Expected: one card with the accent border and two rows. First row: `Quad9`, `Recommended`, "Encryption required. Quad9 states that it does not keep a record of your IP address.", and the check mark with "In use" where the button was. Second row, set in a little from the first and parted from it by a quiet line, not an accent one: `Malware blocking`; "Quad9 states that it blocks websites known to spread malware or steal passwords. Turn it off only when it blocks a website you are sure is safe."; the value "On"; and an ordinary button `Turn off` with a shield. No button on the page is filled.

ae3. Choose `Turn off`. Expected: the dialog "Use Quad9 without malware blocking?" with its text as before and `Cancel` focused. Choose `Cancel`. Expected: no Windows prompt; the row still says "On" and still offers `Turn off`. Choose `Turn off` again, then `Use without blocking`, and answer No at the Windows prompt. Expected: Home's card "Nothing was changed"; on `DNS setting` the row still says "On". The value never showed "Off".

ae4. Choose `Turn off`, `Use without blocking`, and approve the Windows prompt. Expected: the window goes to Home and shows the change as every change (steps l to o); Home's card `DNS setting` says "In use: Quad9 without malware blocking". Open `DNS setting`. Expected: the card still has the accent border and "In use" in the first row, with the same sentence; the second row has the value "Off", "Off. Quad9 no longer blocks websites known to spread malware or steal passwords.", and the button `Turn on` with a shield, filled (the page's only filled button).

ae5. Choose `Turn on` and answer No at the Windows prompt. Expected: no dialog of the app before the prompt (on a PC with no sign of an organization or a VPN); "Nothing was changed"; the row still says "Off". Choose `Turn on` again and approve. Expected: the change runs as `Use Quad9` does; afterwards Home says "In use: Quad9" and the row says "On" with `Turn off`.

ae6. With signs of an organization or a VPN (a VPN connected, or a name-resolution rule set by hand on a guest), in the state of ae4. Expected: `Turn on` is an ordinary button, not a filled one, and pressing it asks "Change DNS to Quad9 on this PC?" first, as `Use Quad9` does (step aa7).

ae7. While a change runs (the seconds after approving any change). Expected: `Turn off` or `Turn on` is unavailable together with every other button that changes DNS.

ae8. After ae5, choose `Use` on `Automatic` and approve. Expected: the Quad9 card is one row again as in ae1, without the second row and without the accent border; `Automatic` has the border and "In use"; `Your previous settings` reads "Quad9. Saved today at <time>". (From the state of ae4 it reads "Quad9 without malware blocking. Saved today at <time>".)

ae9. By keyboard and for a screen reader, in the states of ae2 and ae4. Tab through the page. Expected: the focus reaches `Turn off` (or `Turn on`) before `Use` on `Automatic`; Narrator reads the button as "Turn off malware blocking" (or "Turn on malware blocking") with the row's description, and reads the value with the row: "Malware blocking, On" (or "Malware blocking, Off"). The value is not a separate stop of its own.

ae10. Look at the page in the three cases (ae1, ae2, ae4) in light, in dark and in a contrast theme, at Text size 100% and 200%, and in the smallest window. Expected: the two rows read as one card; nothing is cut off or covers another; where the card is too narrow the value and the button go under the row's text, at the left, as every card's control does (step y7); in a contrast theme the card has the frame every other card has.

aa1. The header in one reading order (request 17, part A). Expected on Home in every state: the mark; the state; one sentence; then two lines of small text, kept apart (owner, 2026-12-11; they were one line up to build 0.1.1142.0): "Checked today at <time>" with the `Check again` icon directly after it, and under it the last change ("Last change today <time>, by DNS Guardian", "Last change today <time>, <connection> first seen", "Last change today <time>, <connection>, set on this PC, outside DNS Guardian", or "No changes seen yet"), a middle dot, and the link `History`. No button and no reason in the header. Tab from `Check again` reaches `History` next. Narrow the window, and set Text size 200%: each line wraps as text, the last change always starts a line of its own, `History` is never cut off and never stands alone at the start of a line.
aa2. What follows from `DNS Not Secured` (part A). Expected, the second sentence by case: behind a router with nothing known beyond it, or with another DNS service answering, "Lookups leave this PC without encryption. Whoever runs this network, and possibly your Internet provider, can see which websites you look up."; behind a router that passes lookups to Quad9 encrypted (step q4a's network), after the test has answered, "… Whoever runs this network can see which websites you look up."; with a provider set by hand without encryption (for example `1.1.1.1` with encryption off), "… Whoever runs this network, and your Internet provider, can see which websites you look up."; on a PC an organization likely runs ("A server on your network"), only "Lookups leave this PC without encryption." While "Asking Quad9…" shows, the first form stands. Under `DNS Secured`: "Lookups go to Quad9, encrypted."; with an encrypted server not known by name, "Lookups go to an unrecognized DNS service, encrypted."
aa3. The recommendation card in `DNS Not Secured` (part B). Expected directly under the header, above the first-run card and the strip: one card with an accent border, the title "Encrypt your lookups with Quad9", the tag `Recommended`, "A free DNS service run by a non-profit. Windows asks you first, and you can undo it.", and at the right the filled button `Use Quad9` with the shield. On step q4a's network, after the test: "Set Quad9 on this PC too", "Quad9 already answers through your router. Set here too, it stays if the router changes, and lookups leave this PC encrypted." With a provider set by hand without encryption the description is "Replaces <provider> with Quad9, with encryption required. Windows asks you first, and you can undo it." In the narrowest window the button stands under the text and nothing is cut off. At Text size 200% in the window the app sizes for itself the card is wide enough, so the button stays at the right; nothing is cut off and nothing lies over anything else. In a contrast theme the card has the same frame as every other card. After a name-resolution rule is added and removed again by command (step aa4 says what the card looks like while it is there), the tag, the accent border and the filled button come back by themselves, without `Check again`.
aa4. The card when the change is confirmed first. With a work or school account on the PC, or local name-resolution rules for some names, in `DNS Not Secured`. Expected: the same card without the tag and without the accent border, and `Use Quad9` as an ordinary button. Pressing it shows the dialog of step k, unchanged.
aa5. The card in `DNS via VPN` and `DNS via Rule`. With a VPN asked first and your own connection on the router's DNS. Expected: no card under the header; after the strip, a card "<connection> is asked second, without encryption", "You can set Quad9 on it. The VPN is still asked first. Windows asks you first, and you can undo it.", no tag, an ordinary button. With a rule for every name in place of the VPN: "<connection> is set without encryption" and "… The rule is still asked first. …" (no "second": Microsoft does not state that order). With Quad9 set on your own connection: no card.
aa6. The card in the other states. `DNS Partly Secured`: under the header, "Require encryption with Quad9", `Recommended`, the reason that stood under the button before ("Sets Quad9 again with encryption required, which turns the unencrypted fallback off." or "Replaces <provider> with Quad9, …") and "Windows asks you first, and you can undo it." `DNS Secured`: no card. `No Internet` with DNS servers set by hand: "Use this network's own DNS", "If the sign-in page will not open, Use automatic DNS takes DNS servers from this network. Windows asks for your approval first.", and the ordinary button `Use automatic DNS`; otherwise no card. While a change runs, the card is not shown and the progress stands under the header's text; after a change that was put back, the card stays away until the result card is closed.
aa7. No warning card on Home (part C). With a VPN connected, a work account or local rules, in a state that offers `Use Quad9`. Expected: no card "A VPN, a work account or DNS rules were found" on Home. Press `Use Quad9`: the dialog "Change DNS to Quad9 on this PC?" appears as before, with the same text, `Cancel` focused. On a PC joined to a domain the card "An organization appears to run this PC" is still shown.
aa8. The strip's sentence (part D). `DNS Secured` with one connection and no VPN: the strip shows the drawing and no sentence and no hairline; at Text size 200% in the narrowest window, where the drawing gives way, "Encrypted from this PC all the way to Quad9." shows in its place. Behind a router: "Readable as far as your router. How lookups travel after that is not known."; on step q4a's network after the test, "Readable as far as your router. Encrypted from there to Quad9."; on step v12's network, "Readable as far as your router. Readable from there to Quad9." The name a DNS service gives itself is under the end mark and in its hover text, and the time of the test is in the hover text and on Details; neither is in the sentence. With a VPN asked first the sentences are as before (steps v and v11).
aa9. Home's card `DNS setting` (part E). Expected its description, by what Windows holds on your active Wi-Fi and Ethernet connections: "In use: Quad9"; "In use: Quad9 without malware blocking"; "In use: automatic, from your network"; with another provider set in Windows Settings, "In use: Cloudflare, set in Windows"; with servers DNS Guardian does not know, or of two providers, "In use: DNS servers set in Windows"; with Wi-Fi and Ethernet set differently, "In use: different settings on different connections"; with neither connected, "No active Wi-Fi or Ethernet connection". The notification-area menu is as before.
aa10. The page `DNS setting`. Open it. Expected: the title "DNS setting"; the sentence about approval as before; then a flat list with nothing to open: `Quad9` with `Recommended` and `Use Quad9`; `Quad9 without malware blocking` with `Use`; `Automatic`, "From your network. Usually not encrypted", with `Use`; under the list "Prefer another provider? Set it in Windows Settings. DNS Guardian still tells you whether your DNS is encrypted.", where "Set it in Windows Settings" is a link that opens Windows Settings at Network & internet and changes nothing; then `Why DNS Guardian sets only Quad9` as before. The choice in use has no button: it shows a check mark and "In use" in the accent color and its card has the accent border. Check each of the three in use.
aa11. `Your previous settings` and a provider set in Windows. After `Use Quad9` from a connection that had Cloudflare set by hand: a fourth row `Your previous settings`, "Cloudflare, set in Windows. Saved today at <time>", with `Restore`; from automatic DNS, "Automatic, from your network. Saved …". Clear the history on the History page: the row stays and reads "Saved today at <time>" only. With no change by DNS Guardian to undo: no such row. With Cloudflare set in Windows Settings: a last row "Cloudflare, set in Windows" with the check mark, "In use" and the accent border, and every choice above it keeps its button.
aa12. Nothing about a change is different. From the page, `Use` on `Automatic` still asks "Use automatic DNS?" with `Cancel` focused and no filled button; `Use` on `Quad9 without malware blocking` still asks its question; `Use Quad9` is the only filled button and is an ordinary one when the change is confirmed first; every change still raises the Windows prompt, moves the window to Home, and is put back when Windows stops reporting Internet access (steps l to o).
aa13. `Checked with Quad9` on Details (part F). Expected: the card's title is "Checked with Quad9" and it has no button. After a check it shows the result sentence as before, and under it "Tested today at <time>. One lookup, not every lookup." (and the sentence about forged answers where the lookup arrived over an unencrypted stretch). `Check again` on Home makes the test again, at most once a minute by itself as before (step q7).
aa14. The link to Quad9's own page (parts F and H). When the card says Quad9 answered (by any protocol): under the result, the link "See Quad9's own check page" followed by "Opens on.quad9.net in <your default browser's name as Windows gives it>." (for example "Microsoft Edge"); under it "That page shows what <browser> uses. A browser with its own secure DNS setting, or a VPN, can show a different answer from Windows."; the link "Try another browser"; and last "If that page says No while DNS Guardian says Quad9 answered, that browser is not using Windows' DNS. Look for "secure DNS" or "DNS over HTTPS" in its settings." With Firefox or Brave as the default browser the caution reads "<Browser> can use its own DNS service by default. If the page says No, look at DNS over HTTPS in <Browser>'s settings." When another service answered, the test got no reply, or there is no Internet access: none of these lines. Change the default browser in Windows Settings and choose `Check again`: the name follows.
aa15. Pressing the links. "See Quad9's own check page" opens https://on.quad9.net/ in the default browser and nothing else happens in DNS Guardian. "Try another browser" shows Windows' own "Pick an app" chooser for that address; choosing a browser there with "Just once" opens the page in it. With a capture of network traffic running: DNS Guardian itself makes no request to on.quad9.net, before or after the link is pressed. After `Use Quad9` on a PC where the test then says Quad9 answered, the result card carries the same link with "Opens on.quad9.net in <browser>." and not the other lines.
aa18. A connection with IPv6 switched off (adapter properties, clear "Internet Protocol Version 6"). Choose `Use Quad9` and approve. Expected: `DNS Secured`; Home's card "In use: Quad9"; on the page the row `Quad9` has the check mark, "In use" and the accent border, and no button; `Your previous settings` is offered. Then `Use automatic DNS`, and the row `Your previous settings` reads "Quad9. Saved …". Switch IPv6 on again. Then, with IPv6 on and DNS automatic, type only Quad9's two IPv4 servers in Windows Settings (9.9.9.9 and 149.112.112.112, DNS over HTTPS on, fallback off) and leave IPv6 automatic. Expected on a network that gives no IPv6 DNS server: `DNS Secured`; Home's card "In use: Quad9, set in Windows"; on the page the row `Quad9` is not "In use" and has its button `Use Quad9`, which would add Quad9's IPv6 servers (build 0.1.1147.0 marked the row "In use" and showed no button). On a network that gives IPv6 DNS servers the row is not "In use" either; say what the state and Home's card read there. The other order (issue 34, seen on build 0.1.1148.0): `Use Quad9` with IPv6 off, then IPv6 on again in the adapter's properties and `Check again`. Windows then lists Quad9's IPv6 servers, which the helper stored with the change. Expected: `DNS Secured`; "In use: Quad9"; the row `Quad9` stays "In use"; **`Your previous settings` is still offered**, with the sentence it had (build 0.1.1148.0 lost it). History gets a row "Quad9 → Quad9" / "Ethernet · changed on this PC, outside DNS Guardian": its wording is kept for now on the owner's decision of 2026-12-12 (decision 120) and is not a fault. Then the same with IPv6 switched off again: still offered. Not covered by any step yet: IPv6 switched off in the DNS editing dialog of Windows Settings instead of in the adapter's properties (decision 120). Screen reader (issue 35): after the setting in Windows changes from Quad9's servers to those of Quad9 without malware blocking within one run of the app, the group that holds "In use" on the fourth row has the row's present title as its name, not the earlier one.

aa19. Rules for particular names in History (owner decision 118). On a guest with no name-resolution rule and no VPN, Home open. Add a rule by command, never one for every name: `Add-DnsClientNrptRule -Namespace "example.test" -NameServers "10.0.0.53"`. Expected within a few seconds, without `Check again`: no notification; the state stays; Home's second small line reads "Last change today <time>, Name-resolution rules, how it changed is not known"; the top row of `History` reads "A rule on this PC now sends lookups of example.test to 10.0.0.53. DNS Guardian did not set it." over "Name-resolution rules · how it changed is not known", with the gray mark. Opened: "Appeared", then "Names" / example.test, "DNS servers" / 10.0.0.53, "Set on this PC", and "Which program" / "Not known. DNS Guardian cannot tell which program changes DNS settings." Remove the rule: a new row "The rule that sent lookups of example.test to 10.0.0.53 is gone.", opened "Gone" with the same lines. Then: (a) add a rule with twelve names in one command; the row names the first three "and 9 more", and opened it lists all twelve; (b) add two rules in one command line and remove a third in the same; one row, "2 rules for particular names appeared on this PC and 1 is gone. DNS Guardian did not set them.", listing all three (if the app happened to read in between, two rows that together say the same are right too); (c) with the stand-in of step aa17, the opened row says "Set on this PC under a name Windows gives rules it makes for its own use (DNS_RESILIENCY)" and nowhere that Windows made it; (d) close the app from the notification area, remove a rule, start the app: the row's second line ends ", while DNS Guardian was not running"; (e) with a rule already there, install this build over 0.1.1146.0: no row for the rule that was already there, and a row when it goes; (f) with a VPN that rules send names to, such as Tailscale: only the row `"<VPN>" is now asked for <n> names by name-resolution rules.`, and no row that holds a name of the VPN's rules; `dns-change-history.json` holds none of those names; (g) with Narrator: the closed row is read as its two lines and "The opened row lists each rule's names and DNS servers.", and in the opened row each line is read by itself, "Which program" and "Not known. DNS Guardian cannot tell which program changes DNS settings." included (build 0.1.1147.0 left those two out); the row's name has no ".," where its two lines meet; (h) at Text size 200% and in the narrowest window nothing in the opened row is cut off. `Clear this list` removes the rows.

aa17. A rule Windows makes for itself (owner decision 117). On a guest in no domain, with no work account and no VPN, in `DNS Not Secured`: look for a rule Windows made (`Get-DnsClientNrptRule`; its `Name` starts with `DNS_RESILIENCY_`), or make a stand-in with the same name by writing the registry key as Windows does, never with a rule for every name. Windows' own rule cannot be called up: Windows Update's healing client was seen to write it shortly after a start, on one guest of seven, for `fe3cr.delivery.mp.microsoft.com` (its settings also name `slscr.update.microsoft.com`), and it was gone after a restart, so look before restarting and use the stand-in otherwise. Expected: Home's card has the tag `Recommended`, the accent border and the filled button, and `Use Quad9` goes straight to the Windows prompt, with no question first (cancel the prompt). On Details, under "Name-resolution rules": a card "Rule for 1 name" whose rows are always shown, with nothing to open: "Names" <name>, "DNS servers" <server>, "Set" On this PC, "Set by" Not identified, "Name" Starts with DNS_RESILIENCY, as rules Windows makes for its own use do. The sentence "Sends lookups of <name> to <server>. Set on this PC under a name Windows gives rules it makes for its own use (DNS_RESILIENCY). Not managed by DNS Guardian." is not drawn on Details: it is what a screen reader says for the card's title, before the rows (corrected after the run on build 0.1.1147.0, which read this step as a closed and an opened form). Technical details: "… set on this PC: 1, of which under Windows' own label (DNS_RESILIENCY) and not counted as a sign: 1." `History` has a row for the rule's appearing when it came while the app was running, and one for its going (step aa19). Then add an ordinary rule beside it (`Add-DnsClientNrptRule -Namespace "example.test" -NameServers "10.0.0.53"`) and choose `Check again`: the card loses the tag and `Use Quad9` asks first, as in step aa4. Remove it again. A rule for every name stored under the label is `DNS via Rule` like any other.

aa16. By keyboard and for a screen reader. Tab through Home in `DNS Not Secured`: `Check again`, `History`, `Use Quad9` in the card, then the first-run card if shown, the strip, `DNS setting`, `Settings`. In `DNS via VPN`: `Check again`, `History`, the strip, `Use Quad9`, `DNS setting`, `Settings`. The button is named "Use Quad9" and its help text is the card's title and description; the card's title is a heading. On the page `DNS setting` a screen reader reads "In use" for the choice in use and the full names of the buttons ("Use Quad9 without malware blocking", "Use automatic DNS", "Restore previous settings"). The links are named by their words.
y1. History is a line in Home's header (owner, 2026-12-10). Expected: Home has no `History` card; its cards with an arrow are the strip, `Change DNS` and `Settings`. Under the caption ("<who answers> · Checked today at <time>") stands one more line in the caption's size and color: the sentence the card showed ("Last change: today <time>, <connection>, <how it changed>."), followed by the word `History` as a link in the link color. On a PC where no change has been seen the line reads "No changes seen yet." and the link is there too. Clicking the link opens the History page; Back returns to Home. No tooltip appears over the line or the link.
y2. The link by keyboard and for a screen reader. Press Tab from `Check again`. Expected: the next stop is the link, with a visible focus rectangle around the word `History` only; Enter opens the History page. A screen reader names it "History", a link; the sentence before it is read as text of the header and is not part of the link's name.
y3. Wrapping. Make the window as narrow as it goes, and set Text size 200%. Expected: the line wraps as the caption does; the word `History` is never cut off and never stands alone on a line (it keeps the sentence's last word beside it). With `Use Quad9` shown, the line never runs under or beside the button so that either is covered: in the narrow window the button stands below the line, as it does below the caption. The window's fitted height (step x1) follows the card that is gone and the line that is added.
x7. The strip's pictures at a large Text size (owner, 2026-12-10). In `DNS via VPN`, and in `DNS Not Secured` behind a router, set Windows' Text size to 150% and to 200% with DNS Guardian open. Expected, without starting the app again: in the strip the icon at the start of each row, the lock, eye or question mark on a line, the router's icon and the mark at the end of a row are larger in step with the text (twice as large at 200%), each line meets the middle of its icons, the plate reads "DNS", no name breaks inside a word, and the numbers sit inside their circles. The mark at the top of Home and the icons on the cards keep their size. Back at 100% the drawing is as before.
x6. At display scales 100%, 125% and 150%, each at Text size 100%, 150% and 200%, in `DNS Secured`, `DNS Not Secured` with the first-run card, and `DNS via VPN`: x1 holds.
p13. Not exercised on a real PC by the developer, to be checked where a guest allows: every notification of p8, p9, p11, p12 and p14 (the developer's PC was not connected or disconnected); a name-resolution rule for every name (`.`) pointing to a VPN (expected: that VPN is `Asked first` whatever the metrics, with the `Lookups` row "Asked first: a name-resolution rule sends every name to DNS servers reached through this connection."); rules set by Group Policy (expected: only those count, the local ones are ignored, as Windows does); the mark in a contrast theme (expected: Windows' text color) and on a light taskbar; the tray tooltip under a real pointer.

Upgrade

q. Install this build over a build from before the redesign on a PC where `Use Quad9` was used and is still in effect, once with `Keep my DNS settings when DNS Guardian is closed` turned off beforehand. Expected: the introduction is shown once, above the footer; the notification choice under Settings is as it was; nothing in Windows changed; no card offers to set a provider again.

Exit and Settings

r. On a PC where DNS Guardian was never run, close the window with its X. Expected: one Windows notification, "DNS Guardian is still running", "It stays in the notification area so it can tell you when DNS settings change. To exit, right-click its icon and choose Exit."; selecting it opens the window. Close the window again, and again after a restart of the app. Expected: no such notification. It is shown also when `Notify me when DNS protection changes` is off. On another fresh PC turn notifications off for DNS Guardian in Windows Settings (System, Notifications) first. Expected: nothing is shown, and no dialog takes its place. Then: with Quad9 set, choose Exit in the tray menu. Expected: DNS Guardian exits at once, with no question, and Windows keeps Quad9. Start a change, and choose Exit while "Checking that the Internet still works" is shown. (Exit while the Windows prompt is open is a step only the owner can run on a real PC: in a virtual machine the prompt takes the whole screen.) Expected: the app does not exit; its window comes forward; Exit works once the result card is shown.
s. Open Settings. Expected: the card `Notifications` with "Tells you when DNS stops being secured, becomes secured again, or changes provider.", its switch, and an arrow that opens the longer text and the row "Show a test notification" with the button `Show`; the card `Start with Windows` with "Starts in the notification area when you sign in. It only observes." and its switch; under "Good to know" the card "Your DNS settings stay in Windows", "They stay when DNS Guardian is closed or uninstalled. To go back first, use Restore previous settings or Use automatic DNS.", which opens `DNS setting`, and the card "DNS Guardian keeps running when you close the window", "It stays in the notification area. To exit, right-click its icon there and choose Exit."; then the card "About", "Version" followed by the number of the build you installed (for example "Version 0.1.1170.0", the same number Windows shows for DNS Guardian under Installed apps and the card `Build` on Technical details begins with), "Published by AppThrive." (the publisher of the package), and one line, "Privacy policy, Terms of use, License agreement and Source code: not published yet.", with no link in it. There is no checkbox about keeping DNS settings.

Home's layout and cards (owner decision 94)

t. At the default window size and Text size 100%, in `DNS Not Secured`: note where the lock is. Then, one after another: the introduction; a declined `Use Quad9` ("Nothing was changed"); on a PC with signs of an organization, its card. Expected: each card is under `Use Quad9` and its two lines, nothing is cut or covered, nothing scrolls, and the lock has not moved.
u. Choose `Use automatic DNS` (with Quad9 set), confirm and approve. Expected: while the card "DNS now comes from the network" is open, `Use Quad9` and its two lines are not on Home; the card carries `Restore previous settings`. Close the card. Expected: `Use Quad9` and its lines are back. The same after a change that was put back ("The change was undone"): no `Use Quad9` until the card is closed, no "Technical detail" line on the card, and no restore button. Make the change fail both ways, once by removing the route to the Internet with the adapter still connected and once by pulling the cable. Expected each time: History has one row for it, "The change was undone", "<connection> · put back by DNS Guardian", and Details says "Last change: ..., made by DNS Guardian and put back."
v. With Text size at 200% (Settings, Accessibility), and separately in a window made short: the empty band above the lock shrinks to almost nothing before anything else gives way; when column and card do not both fit, Home scrolls as one column with the card in it, and the footer stays. Nothing is ever drawn over the state, its sentence, `Use Quad9` or its lines. During a change the block "Checking that the Internet still works" is centred: the ring above, the bold line and the caption under it.
w. Close the window with its X and open it again from the tray. Expected: the Close button is not red, with the pointer moved off the window and without it having passed over a window button since. Repeat with the window opened from the Start menu. The contrast-theme part is a step only the owner runs, on a PC that is not a virtual machine (owner's decision of 2026-12-09: issue 27 is parked as a matter of the Hyper-V guests, where the app ends at about half of the switches back to "None"): switch a contrast theme on and off ten times with the app running. Expected: the app keeps running.
x. Open Details and Change DNS, open a section on each, go Back and open the page again. Expected: every section is closed again, with its arrow pointing down.
y1. Home, each state (`DNS Not Secured`, `DNS Partly Secured`, `DNS Secured`, `No Internet`). Expected: the lock at the upper left; beside it the state as a heading, its sentence, and a caption "<who answers> · Checked today at <time>" followed by the `Check again` icon button; then at most one card from the slot; then one card per connection ("Ethernet", "Your router · not encrypted") with an arrow; then `Change DNS` ("Quad9, previous settings, automatic DNS"), `History` ("No changes seen yet." or "Last change: …"), `Settings` ("Notifications, Start with Windows, About"). Nothing is centred and nothing covers anything.
y2. Home's action. In the default window `Use Quad9` is under the words, at the right, with its two lines under it at the left. Make the window wide. Expected: the button moves to the right end of the status row. On a PC with signs of an organization or with a VPN it is an ordinary button; `Use automatic DNS` (No Internet, servers set by hand) is an ordinary button.
y3. No connection. Turn off every adapter. Expected: no connection card, and a card `Details` in its place, which opens Details.
y4. Every card that has an arrow opens its page by click, by Enter and by Space, and (with a tool or Narrator's "do primary action") by an Invoke. Back in the title bar, Alt+Left and the mouse's back button each go back one step: from Technical details to Details, from Details to Home.
y5. Settings. Expected: the cards of the table above. The `Notifications` switch turns notifications on and off as the check box did; `Show` raises the test notification; the `Start with Windows` switch works as before, and when it was turned off in Task Manager its description says so and a card `Open Windows startup settings` appears; the card `Your DNS settings stay in Windows` opens Change DNS, and Back returns to Settings.
y6. Technical details. Expected: one card per group, each with the words it had. `DNS servers and encryption settings` is open, with rows IPv4 and IPv6. Choose `Copy` and paste into Notepad. Expected: "IPv4", the IPv4 text, "IPv6", the IPv6 text. Nothing else happens. `All network adapters` is closed; opened, it has one row per adapter with its name and, under it, labels (`Kind`, `Included` or `Left alone`, `Device`, `Adapter ID`, `IPv4 DNS`, `IPv6 DNS`) each with its value, in the ordinary text face. Its `Copy` puts the whole list on the clipboard as text.
y7. The smallest window (step c gives its size at each display scale and Text size) and Text size 200%, at display scale 100%, 125% and 150%. Expected on Home and on every page: a card's control is under its text, at the left; no text or control is cut off or covers another, in the page and in the title bar. Home's caption wraps onto a second line and `Check again` is still in view beside it and reachable with Tab and Alt+C. In the title bar "DNS Guardian" is whole, and "Preview" is either whole or not shown; its rectangle never reaches Minimize. On Technical details open "All network adapters", the first time since the app started and again after leaving the page and coming back, and turn the mouse wheel down: the page moves down at every notch, never back, and ends with the card "Build" in view (issue 32).
y8. Narrator on Home and on Settings. Expected: a card is read as its title, its description and the state of its control ("Notifications, on, switch"; "Change DNS, Quad9, previous settings, automatic DNS, button").
y9. The title bar (owner or acceptance session; the developer did not run these). On a page, so that Back is shown: switch Windows between light and dark several times, then between "None" and a contrast theme and back, several times (issues 27 and 28), then close the window with its X and open it again. Expected: the app keeps running, Back and the three window buttons stay visible in every theme (in light they are black, not white: issue 28, for which the buttons' color is now named), and the Close button is not red when the pointer is off it. If any of this fails with Back in the title bar and not without it, say so: the title-bar change is one commit.

Not tested by hand before this round is listed in the handoff for the build.
