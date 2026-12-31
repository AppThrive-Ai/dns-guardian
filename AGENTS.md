# Coding Agent Instructions

Read `README.md`, `PRD.md`, `docs/architecture.md`, and `docs/security-model.md` before changing code.

## Core rule

If Windows already provides a suitable native capability, consume or configure it rather than recreating it.

In particular:

- Windows determines Internet connectivity.
- Use native Windows connectivity APIs/events through `WindowsConnectivityMonitor`.
- Do not build an AppThrive connectivity detector.
- Do not add periodic public endpoint pings merely to reproduce Windows connectivity state.
- DNS Guardian separately evaluates DNS security.

## Readability

Optimize for human readability, auditability, correctness, security, testability, and maintainability. Prefer explicit code over clever abstractions.

Use descriptive names. Examples:

- `windowsConnectivityState`, not `net`
- `previousDnsConfiguration`, not `oldDns`
- `ApplyApprovedDnsProfileAsync`, not `SetDns`
- `IsUsingEncryptedDns`, not `secure`

Avoid single-letter variables except trivial loop indexes.

## Security-sensitive code

Privileged code must be intentionally boring and narrowly scoped.

Never introduce:

- arbitrary shell execution;
- arbitrary PowerShell supplied by UI/input;
- generic privileged command dispatch;
- user-controlled executable paths;
- silent plaintext downgrade;
- DNS mutation without rollback state.

## Comments

Comments explain why, non-obvious Windows behavior, security boundaries, privilege requirements, risk decisions, and compatibility workarounds. Do not narrate obvious syntax.

## Documentation

Use XML documentation for public APIs and security-sensitive internal interfaces. Document side effects and privilege requirements.

## Abstractions

Add an abstraction only when it creates a real OS/security boundary, materially improves testability, or has multiple realistic implementations. Avoid speculative factories and strategy layers.

## Completing every change

1. State the intended behavior.
2. Implement the smallest clear change.
3. Preserve privilege boundaries.
4. Add/update readable tests.
5. Build the complete solution.
6. Run applicable tests.
7. Resolve warnings introduced by the change.
8. Update documentation when behavior changes.
9. Summarize changed files, tests, limitations, and security implications.

Do not reformat or rewrite unrelated code.

## Pictures and test copies

To picture a screen or try it in a state this PC is not in, run `build/New-ScreenshotPictures.ps1` (Windows PowerShell). It builds the screenshot copy, registers it beside the installed app, takes the scenes of a JSON file, puts every Windows setting back and removes the copy, without an administrator. Extend it rather than writing another; if a run is cut off, run it with `-CleanUp`.

## Captive portal rule

Treat captive/guest Wi-Fi as a first-class safety case. Use Windows native constrained/connectivity state; do not invent a separate portal detector. Never auto-enforce Quad9 during a constrained/captive state. A network-change event triggers observation and reevaluation only. If automatic/network DNS must be restored for compatibility, use the normal explicit, transactional DNS-change path. After Windows returns to Internet access, reevaluate and notify on a material protection-state change; do not silently reapply secure DNS.

## Network-change event rule

Use native Windows network-status change notifications as the trigger for debounced DNS-security reevaluation. A read made at once on the first notification may update what is displayed, and nothing else: only the debounced reevaluation is compared with the last state, recorded, or notified about. Re-read Windows connectivity first; only evaluate DNS security when normal Internet access is present. Update UI state every time the effective state changes, but notify only for meaningful protection-state transitions. Suppress duplicate alerts. Never treat a network-change event as authorization to change DNS.

One exception to "observation and reevaluation only": after the debounced reevaluation, the app may have Windows make Quad9's documented test lookup, at most once in ten seconds, only while the app's window is open, only while Windows reports normal Internet access, never on a timer, and never as a connectivity check; its result informs and never decides the state or leads to a change.

## Whose DNS answer rule

Whose DNS answer Windows uses is decided only by `DnsObservation.ConnectionsInAnswerOrder`, and the sentences that say it are in `WhoseAnswerSentences`. Do not sort connections or look up an interface metric anywhere else to decide it.

## DNS drift and attribution rule

DNS configuration drift detection is required. Compare newly observed configuration with the last observed state, reevaluate protection, and record a bounded non-sensitive local configuration event. Drift detection never authorizes automatic repair.

Process attribution is optional unless a reliable supported Windows mechanism is validated. Never infer that process X changed DNS simply because it was running or because a correlated event occurred. Use `Unknown` when evidence is insufficient. Do not add invasive system-wide auditing dependencies solely to make attribution appear complete.
