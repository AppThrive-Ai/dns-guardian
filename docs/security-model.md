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

## Elevated helper channel (built in Milestone 0, revised in Milestone 5)

- The app starts the helper with a Windows elevation prompt only for an action the user asked for. Nothing elevates at install or at startup.
- One launch handles one operation and then the helper exits. A status check or a restore is one request and one response. A DNS change is two: the request, then the decision to keep the change or roll it back (see "How a DNS change works").
- The request names an operation from a closed enumeration and, for one operation only, the identifier of an approved profile. It cannot carry a server address, a DNS-over-HTTPS address, an adapter, a command, script, executable path, or registry path. Unknown fields and unknown operations are rejected.
- The helper checks that its caller is the DNS Guardian app executable installed beside it. It asks Windows for the caller's executable with `QueryFullProcessImageName`, which also works when the caller belongs to a different account. This is defence in depth, not a security boundary (see "What the helper may trust").
- The app accepts a connection only from the helper process it started.
- The pipe between them grants access to the local Administrators group only, and denies access from the network. The current user is deliberately not granted access: the app already holds its end, and the elevated helper always holds the Administrators group.
- The helper connects with anonymous impersonation so the unelevated app can never act with the helper's identity.
- The helper refuses to act when it is not elevated.
- The helper refuses to change DNS unless it was compiled to native code and is running from a folder only administrators can change (see the release gates below). The status check still answers and says which of the two is missing.
- The helper must not read the user's profile or per-user app data: with Windows Administrator Protection it runs as a different account. It keeps what it needs in a machine location only administrators can write.

## What the helper may trust

A security review in Milestone 0 established that the helper cannot reliably know who is
talking to it. A program running as the same user can inject code into the genuine app, or
falsify the executable path the helper reads. The rule that follows:

**The helper treats every request as if a hostile program sent it. The only authorization is
the user approving the Windows elevation prompt, and that approval must never be able to
cause more than one of a few fixed, safe outcomes.**

Consequences for every DNS-changing operation:

- A request names a DNS profile by identifier. The addresses and DoH templates come from a
  table compiled into the helper. A request can never carry server addresses or templates.
- The helper captures the rollback snapshot itself, immediately before it changes anything,
  and stores it where only administrators can write. A restore request carries nothing:
  the helper restores the one snapshot it made. It can never carry snapshot contents. Otherwise "restore" would mean "set any
  DNS servers an unelevated program chooses".
- "Use automatic DNS" lowers protection. The app must confirm it with the user, and the
  helper must still be safe if a hostile caller requests it: the worst outcome is the DNS the
  network would have supplied anyway.
- The app never reports success because the helper said so. It re-reads the configuration
  from Windows and reports what it observes. "No response" means "state unknown: re-observe".

### Decision: applying a provider the user added

Since Milestone 4 the user can add their own DNS provider. The rules above mean the helper
cannot apply one: a request may not carry addresses, the helper's table is compiled in, and
the helper does not read per-user files.

**Decided by the owner on 2026-12-06: the helper applies Quad9 only.** A provider the user
added is recognized and named by the app, and the user sets it in Windows Settings
themselves. When asked to apply such a provider the app says so and does not start the
helper. This keeps the privileged code as small as it can be.

A possible later addition, not built: registering a provider becomes its own elevated step.
The helper shows the addresses in its own window, the user confirms there, and the helper
keeps the provider in its administrator-only store. Applying then names it by identifier as
for Quad9. Letting a request carry addresses remains ruled out.

## How a DNS change works (Milestone 5)

The helper accepts three DNS-changing operations and two decision messages:

| Message | What it does |
|---|---|
| `ApplyApprovedDnsProfile` | Sets the approved profile named by identifier (only `quad9-secure` exists). Waits for a decision. |
| `UseAutomaticDns` | Makes the connections take their DNS servers from the network. Waits for a decision. |
| `RestorePreviousDnsSettings` | Puts back what the helper saved before its most recent change. One step, no decision. |
| `KeepAppliedChange` | Second message of a change: keep it. |
| `RollBackAppliedChange` | Second message of a change: put the saved settings back. |

What the helper decides for itself, whatever the request says:

- **Which adapters.** Only the active hardware Wi-Fi and Ethernet adapters, chosen by the
  same `AdapterPolicy` the app displays. VPN, virtual, tunnel, Bluetooth, mobile broadband
  and disconnected adapters are never written.
- **Which settings.** Only from three places: the approved profile table compiled into the
  product, "automatic" (no manual servers), or the snapshot the helper saved itself.
- **Encryption.** Quad9 is written with its DNS-over-HTTPS address set explicitly and
  unencrypted fallback not allowed. The fallback flag is set only when the settings being
  written say so, which today happens only when restoring a snapshot that had it.

The order of one change:

1. The helper reads the current settings of every adapter it would change. If any cannot be
   read, or could not be written back exactly later, nothing is changed.
2. Adapters already at the requested settings are skipped. If all are, the answer is "no
   change needed" and nothing is written or saved.
3. The helper saves the current settings to its snapshot file,
   `AppThrive DNS Guardian\previous-dns-settings.json` under the computer-wide program data
   folder. The folder is created so that only administrators and Windows can change it. It
   is checked on every use: it must be a real folder, owned by administrators or Windows,
   granting change rights to nobody else. A folder that fails the check is never repaired,
   because someone else may have prepared it; the helper refuses to go on. If the snapshot
   cannot be loaded or saved, nothing is changed.
4. The helper writes the new settings, one adapter at a time, through the documented Windows
   API, and reads each write back. If a write fails or does not read back as written, every
   adapter touched so far is put back before the helper answers.
5. The helper answers "change applied, awaiting decision" and waits up to 60 seconds.
6. The app watches the connectivity Windows reports. It keeps the change once at least
   8 seconds have passed and Windows reports normal Internet access. If Windows has not
   reported Internet access by 30 seconds, it asks for a rollback. The app must decide
   within 40 seconds, which is always inside the helper's 60.
7. Only a valid "keep" that arrives in time keeps the change. A rollback request, silence,
   a closed pipe (for example because the app ended), a malformed message, or any other
   message makes the helper put the saved settings back, read them back to confirm, and
   return the snapshot file to what it held before.
8. The app reads the configuration from Windows again and shows that. It never reports
   success because the helper said so. After applying Quad9 it also checks that Windows
   reports Quad9 with encryption on each connection, and says so plainly if not.

Further rules:

- Applying a profile is refused by the app, before any prompt, unless Windows reports
  normal Internet access. Secure DNS is never applied on a network that still needs sign-in.
- "Use automatic DNS" is allowed without Internet access, because it is the way out when a
  sign-in page cannot open. The app asks the user to confirm it first, because it lowers
  protection. With no working connection to lose, the change is kept without watching.
- Once the helper has started writing, nothing cancels it part-way: every adapter ends up
  either changed or put back.
- A rollback that cannot be confirmed is reported as such, with manual instructions, and
  the snapshot is kept so `Restore previous settings` can try again.
- The snapshot holds, per adapter, only the settings from before the most recent change.

## Release gates for changing DNS: status

These gates were set in Milestone 0. This is where each stands at the end of Milestone 5.

| Gate | What was done | How it is tested | Not yet tested |
|---|---|---|---|
| 1. No code injection through the environment | The helper that ships is compiled to native code (Native AOT), so there is no .NET runtime for startup-hook or profiler variables to act on. A helper running on the .NET runtime detects that and refuses every DNS-changing operation. | The package script runs the published helper alone in an empty folder and requires it to start, which a managed helper cannot. Tests confirm a helper that is not natively compiled refuses to change DNS. | Native compilation happens in CI only: the development PC has no Visual Studio C++ build tools. Setting the variables against the installed native helper and observing that nothing loads has not been done by hand. |
| 2. Refuse to run outside the installed package | The helper checks that its own folder is a real folder, owned by administrators or Windows, that nobody else can change, and refuses to change DNS otherwise. | Tests of the rule against access lists, including the access list of a real installed package folder, a user-writable folder, and a missing folder. | The check on the actually installed native helper, until the owner's acceptance round (the status check reports it). |
| 3. Hostile-request rules | Requests name a profile by identifier and cannot carry addresses, adapters, or snapshot contents. The helper chooses adapters and captures and keeps the snapshot itself. | Tests that a request with any extra member is rejected, that only `quad9-secure` is accepted, and of every rollback rule against a simulated system. | Nothing known. |
| 4. Tighten the pipe | Access for Administrators only; the current user's access removed; network access denied. | A test reads the pipe's access rules. | A real elevated helper connecting through the Administrators entry, until the owner's acceptance round. |
| 5. Administrator Protection and standard users | The caller check uses `QueryFullProcessImageName`; the helper keeps nothing in the user's profile; the pipe relies on the Administrators group. This follows the documented design. | **Not tested on any machine.** | Windows Administrator Protection turned on, and a standard user elevating with another administrator's credentials. Both must be tested before a public release. They are optional steps in the owner checklist. |
| 6. Separate deadlines | The helper waits 60 seconds for the decision; the app decides within 40; writing is never cancelled part-way; no decision means rollback. | Tests of the decision rules and of the "app goes away" case. The real 60-second timeout is not waited for in tests. | The timeout itself in a real run. |

One more limit that is not a gate: the code that writes DNS settings through Windows is
exercised only on the CI virtual machine, where two tests set and restore a real adapter's
settings. It has not yet run on a real PC with Wi-Fi. The owner's Milestone 5 acceptance
round is the first time it does.
