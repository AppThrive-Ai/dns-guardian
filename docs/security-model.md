# Security Model

## Trust boundaries

The ordinary WinUI process runs unelevated. A narrowly scoped helper performs DNS mutations with elevation only when necessary.

## Safe-change invariant

DNS Guardian must not knowingly leave a user with less connectivity because of a DNS change.

Normal flow:

1. Require native Windows InternetAccess baseline.
2. Capture and persist rollback DNS state.
3. Apply an approved profile through the elevated helper.
4. Observe Windows connectivity state after the change.
5. Verify DNS security separately.
6. If connectivity was lost following the change, restore the captured configuration automatically.
7. Observe Windows connectivity again and report outcome truthfully.

## Elevated helper rules

Permitted conceptual operations:

- apply an approved profile;
- restore captured configuration;
- reset DNS to automatic.

The helper must not expose arbitrary command execution, arbitrary PowerShell, arbitrary executable invocation, or unvalidated mutation targets.

## Failure behavior

Failure must be visible. Never convert uncertainty into `DNS Secured`. A rollback whose outcome cannot be verified is high severity.

## Privacy boundary

No DNS queries, browsing history, or domain activity are collected by DNS Guardian. Connectivity determination must not depend on AppThrive infrastructure.

## External DNS changes

Treat externally observed DNS changes as facts to evaluate, not commands to reverse. DNS Guardian must not enter a configuration tug-of-war with VPNs, DHCP, corporate policy, other security software, or the user. Reevaluate protection, record non-sensitive configuration history, notify on meaningful degradation, and require explicit action before changing DNS.

Process attribution must be evidence-based. Never assign blame to a process solely because it was active near the change.

## Elevated helper channel (as built in Milestone 0)

- The app starts the helper with a Windows elevation prompt only for an action the user asked for. Nothing elevates at install or at startup.
- One launch handles one request and then the helper exits.
- The request names an operation from a closed enumeration. It cannot carry a command, script, executable path, or registry path. Unknown fields and unknown operations are rejected.
- The helper accepts requests only from the DNS Guardian app executable installed beside it, identified by the operating system, not by anything the peer sends.
- The app accepts a connection only from the helper process it started.
- The helper connects with anonymous impersonation so the unelevated app can never act with the helper's identity.
- The helper refuses to act when it is not elevated.
- The helper must not read the user's profile or per-user app data: with Windows Administrator Protection it runs as a different account. Everything it needs arrives in the request.
