# Changelog

## Unreleased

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
