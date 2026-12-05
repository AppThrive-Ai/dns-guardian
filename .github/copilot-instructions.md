# DNS Guardian Repository Instructions for GitHub Copilot

Before changing code, read `PRD.md`, `AGENTS.md`, `AUTONOMOUS-DEVELOPMENT.md`, `docs/product-decisions.md`, `docs/architecture.md`, `docs/security-model.md`, and `docs/testing.md`.

## Product invariants

- Windows determines Internet connectivity. Do not invent a second general-purpose connectivity detector.
- DNS Guardian independently evaluates DNS security.
- Consumer states are exactly: DNS Secured, DNS Not Secured, No Internet.
- Network-change events trigger debounced observation/reevaluation, never automatic DNS mutation.
- Captive portals, VPNs, corporate DNS, and guest Wi-Fi are first-class safety cases.
- DNS changes are transactional: baseline, snapshot, apply, observe, verify, commit/rollback.
- External DNS drift triggers reevaluation and possibly notification, never automatic repair solely because drift occurred.
- Process attribution must be evidence-based; Unknown is valid. Correlation is not attribution.
- No local DNS proxy, VPN, network interception driver, account, ads, DNS query logging, AppThrive connectivity endpoint, or default telemetry.
- The normal app is unelevated. Privileged mutation code is narrow, validated, and short-lived.
- Prefer Windows-native APIs and current official Microsoft documentation.

## Engineering quality

- Human-readable code is a product requirement.
- Prefer explicit code over clever abstractions.
- Use descriptive variable, type, and method names.
- Comments explain why and non-obvious platform/security behavior, not syntax.
- Add behavior-focused tests for changes.
- Keep documentation synchronized with observable behavior.
- Build and run applicable tests before declaring work complete.
- Never weaken privacy, security, rollback, or test requirements just to make CI pass.

## Autonomy

Use `AUTONOMOUS-DEVELOPMENT.md` as the execution contract. Resolve routine engineering failures yourself and escalate only for the conditions listed there.
