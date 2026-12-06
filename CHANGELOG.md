# Changelog

## Unreleased

### Milestone 0 - platform feasibility

- Added the solution: `DnsGuardian.App`, `DnsGuardian.Core`, `DnsGuardian.Windows`, `DnsGuardian.ElevatedHelper`, and two test projects, on .NET 11, WinUI 3, and Windows App SDK 2.7.
- Added `WindowsConnectivityMonitor`, which relays the connectivity level Windows reports and its change notification.
- Added read-only discovery of per-adapter DNS servers, DNS source, and DNS-over-HTTPS settings.
- Added an event-driven hint that Windows DNS configuration may have changed.
- Added the elevated helper skeleton with a closed operation list and a validated single-request protocol. Its only operation reports status and changes nothing.
- Added a tray-first packaged app with single instancing, an opt-in startup task, and a diagnostics page.
- Added test-signed MSIX packaging, install and uninstall scripts, and a CI workflow that uploads an installable package.
- Added `docs/feasibility-report.md`, including an open owner decision about Microsoft Store acceptance of on-demand elevation.
- This build never changes DNS and does not evaluate whether DNS is secured.

### Specification

- Defined three-state consumer model: DNS Secured, DNS Not Secured, No Internet.
- Made Windows native connectivity state authoritative instead of implementing custom Internet detection.
- Added transactional DNS switching with pre-change snapshot and automatic rollback on connectivity loss.
- Added captive-portal and roaming guest-Wi-Fi behavior, including compatibility with network-provided DNS.
- Added event-driven DNS-security reevaluation after Windows network changes.
- Added state-transition notification policy with debouncing and duplicate suppression.
- Clarified that network-change events trigger observation, never automatic DNS mutation.
- Added DNS configuration drift detection as a core V1 requirement.
- Added bounded local DNS configuration-change history without query/domain logging.
- Added conservative, evidence-based change attribution with Unknown as a valid result.
- Added Milestone 0 research for supported Windows process-attribution mechanisms and Store/privacy/performance implications.
- Prohibited automatic repair solely in response to externally detected DNS drift.
- Added owner `START-HERE.md` with Git/GitHub/Copilot bootstrap instructions.
- Added `AUTONOMOUS-DEVELOPMENT.md` execution contract and escalation rules.
- Added persistent GitHub Copilot repository instructions.
- Added specialized engineer, security reviewer, test reviewer, and release engineer agent profiles.
- Added owner acceptance-testing checklist.
- Expanded `START-HERE.md` with exact local Git initialization, GitHub CLI authentication/repository creation, push, verification, remote-recovery, and routine Git commands.
