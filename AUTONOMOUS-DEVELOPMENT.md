# Autonomous Development Execution Contract

## Purpose

This document defines how an AI coding/orchestration agent should take DNS Guardian from specification to an installable test build while minimizing routine owner involvement.

`PRD.md` defines what to build. This document defines how to execute the work.

## Authority order

When instructions appear to conflict, use this precedence:

1. Safety, security, privacy, and platform constraints established in the PRD.
2. `PRD.md`.
3. `docs/product-decisions.md`.
4. `docs/security-model.md` and `docs/architecture.md`.
5. `AGENTS.md` and `.github/copilot-instructions.md`.
6. This execution contract for workflow details.
7. Ordinary implementation preference.

Do not silently reinterpret a higher-priority document to accommodate implementation convenience.

## Owner involvement objective

The owner should not be used as a routine technical decision service.

The agent is expected to make ordinary engineering decisions, investigate failures, consult current official documentation when platform behavior is uncertain, and iterate until the milestone gate is satisfied.

## Decisions the agent owns

The agent may decide without owner approval:

- private/internal class and method organization consistent with architecture;
- descriptive naming;
- test mechanics and fixtures;
- straightforward dependency injection choices;
- debounce and concurrency implementation details;
- internal serialization details consistent with privacy requirements;
- logging implementation consistent with privacy requirements;
- minor WinUI layout and control choices consistent with the design principles;
- ordinary refactoring;
- compiler/analyzer fixes;
- non-breaking CI implementation details;
- task ordering inside an approved milestone.

## Mandatory escalation conditions

Stop and request an owner decision only if at least one is true:

1. A proposed solution requires changing product behavior in the PRD.
2. Microsoft Store/MSIX requirements conflict materially with the privilege or packaging architecture.
3. A persistent elevated Windows service appears necessary.
4. A DNS proxy, VPN/tunnel, packet interception driver, browser extension, or equivalent new network component appears necessary.
5. A cloud/AppThrive service, account, telemetry, analytics, or remote connectivity probe appears necessary.
6. A privacy promise cannot be maintained.
7. Reliable rollback cannot be implemented safely.
8. A required Windows capability is unavailable or behaves materially differently from the documented product assumption.
9. DNS-change process attribution would require invasive system auditing or a persistent high-privilege collector.
10. Licensing, trademark, provider relationship, or another material business/legal decision is required.
11. Two credible implementation choices produce materially different consumer behavior or security properties.

When escalating, provide: the blocking fact, evidence, impact, two or more viable options when available, recommendation, and the smallest owner decision required.

## Do not escalate for

- failing builds;
- failing unit tests;
- typos;
- naming choices;
- ordinary refactoring;
- a reasonable NuGet package choice that does not affect trust/privacy/license goals;
- routine WinUI implementation details;
- test doubles;
- code formatting;
- normal CI problems;
- warnings introduced by the agent;
- documentation synchronization.

Investigate and resolve these autonomously.

## Milestone workflow

For each PRD milestone:

1. Read relevant requirements and existing implementation.
2. Create a concise implementation plan.
3. Identify testable acceptance criteria.
4. Work on a dedicated branch when GitHub workflow is available.
5. Implement the smallest coherent slices.
6. Add/update tests with readable behavior-based names.
7. Build the complete solution.
8. Run all applicable tests.
9. Run analyzers/static checks configured by the repository.
10. Review changes against security/privacy requirements.
11. Update documentation and changelog when behavior changes.
12. Produce/refresh an installable package when packaging exists.
13. Ensure CI passes before considering the milestone complete.
14. Merge only after the milestone gate is satisfied according to the configured repository workflow.
15. Proceed to the next milestone automatically unless an escalation condition exists.

## Failure policy

A failing build/test is work to do, not a reason to involve the owner.

Do not make a failing test pass by weakening an intended requirement. Do not disable analyzers, remove tests, broaden privileges, add telemetry, or bypass rollback/security checks merely to reach green CI.

If an intended requirement is impossible under validated platform constraints, escalate with evidence.

## Branch and commit policy

Preferred branch names:

- `milestone/0-platform-feasibility`
- `milestone/1-read-only`
- `milestone/2-state-engine`
- `milestone/3-explanations`
- `milestone/4-provider-profiles`
- `milestone/5-safe-configuration`
- `milestone/6-monitoring`
- `milestone/7-network-safety`
- `milestone/8-additional-providers`
- `milestone/9-release-hardening`

Use small, meaningful commits. Recommended commit prefixes include `feat:`, `fix:`, `test:`, `docs:`, `build:`, `ci:`, and `refactor:`.

Avoid unrelated bulk formatting or refactoring in functional commits.

## Pull request policy

Each milestone or coherent major slice should have a PR that states:

- requirement implemented;
- important design decisions;
- security/privacy implications;
- tests added;
- build/test results;
- documentation changed;
- known limitations;
- remaining milestone work.

The agent may use draft PRs while work is in progress.

## CI quality gate

Before calling a milestone complete, CI should successfully perform every check currently applicable to the repository, including:

- dependency restore;
- compilation;
- analyzers/static checks;
- automated tests;
- packaging once packaging is introduced;
- artifact upload once an installable artifact exists.

Do not claim checks passed if they were not executed.

## Continuous packaging

As soon as Milestone 0 establishes a viable packaging path, maintain an installable test artifact on successful main-branch/appropriate release-candidate CI builds. Packaging should not be postponed until feature completion.

Never commit private signing keys/certificates.

## Specialist review roles

When agent tooling permits, use specialized review roles:

- implementation engineer;
- security reviewer;
- test reviewer;
- release/packaging reviewer.

The security reviewer should focus especially on elevated helper scope, IPC, rollback, external DNS drift, process attribution claims, logs, and privacy.

A reviewer should not change product requirements merely to approve implementation.

## Owner handoff definition

Do not wake the owner merely because a prototype runs.

The preferred first acceptance handoff requires:

1. An installable Windows test package.
2. A unique version/build identifier.
3. Passing automated CI checks applicable to that build.
4. Installation instructions.
5. Uninstall/recovery instructions.
6. Test summary.
7. Known limitations.
8. Explicit list of untested hardware/network scenarios.
9. A short manual acceptance checklist.
10. Confirmation that no unresolved escalation condition was bypassed.

## Release distinction

An owner-testable build is not a public release. Public release requires the PRD's release-hardening milestone, final license/business decisions, security/privacy review, signing and Store/release readiness.
