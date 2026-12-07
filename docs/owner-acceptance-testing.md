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
- There are no notifications (Milestone 6) and no corporate or managed-DNS indication
  (Milestone 7).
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

Known limitations: adding your own provider arrives in Milestone 4; no notifications yet; a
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
