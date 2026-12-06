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
3. **Elevated helper.** Press `Check elevated helper`. Windows shows a UAC prompt naming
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
