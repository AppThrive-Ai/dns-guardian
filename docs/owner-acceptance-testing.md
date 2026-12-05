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
