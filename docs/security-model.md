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
- The helper checks that its caller is the DNS Guardian app executable installed beside it. This is defence in depth, not a security boundary (see "What the helper may trust").
- The app accepts a connection only from the helper process it started.
- The helper connects with anonymous impersonation so the unelevated app can never act with the helper's identity.
- The helper refuses to act when it is not elevated.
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
  and stores it where only administrators can write. A restore request names a snapshot the
  helper made. It can never carry snapshot contents. Otherwise "restore" would mean "set any
  DNS servers an unelevated program chooses".
- "Use automatic DNS" lowers protection. The app must confirm it with the user, and the
  helper must still be safe if a hostile caller requests it: the worst outcome is the DNS the
  network would have supplied anyway.
- The app never reports success because the helper said so. It re-reads the configuration
  from Windows and reports what it observes. "No response" means "state unknown: re-observe".

### Open question: applying a provider the user added

Since Milestone 4 the user can add their own DNS provider. The rules above mean the helper
cannot apply one as things stand: a request may not carry addresses, the helper's table is
compiled in, and the helper does not read per-user files. Until the owner decides, only the
built-in Quad9 profile can be applied by the helper; a user-added provider is recognized
and named, and the user sets it in Windows Settings themselves.

Options, for the owner to choose before Milestone 5 adds applying:

1. Keep it that way: the helper applies Quad9 only.
2. Registering a provider becomes its own elevated step. The helper shows the addresses in
   its own window, the user confirms there, and the helper keeps the provider in its
   administrator-only store. Applying then names it by identifier as for Quad9.
3. Let a request carry addresses. This removes the protection described above and is not
   recommended.

## Before the helper may change DNS

These are release gates for Milestone 5. No DNS-changing operation may be added to the
helper until each is done and tested:

1. **Harden the helper process against code injection through the environment.** The helper
   is a .NET program, and .NET loads extra code named by certain environment variables
   (startup hooks, profilers). With classic UAC an elevated process inherits variables an
   unelevated program can set, so approving the DNS Guardian prompt could run someone else's
   code as administrator. Startup hooks are already disabled. Profilers cannot be disabled
   in a normal .NET program, so the helper must be compiled ahead of time (Native AOT),
   which removes both mechanisms. Verify by setting the variables and confirming nothing
   loads.
2. **Refuse to run outside the installed package.** The helper must confirm it is running
   from DNS Guardian's installed, administrator-only folder, and stop otherwise.
3. **Apply the "What the helper may trust" rules** to the request format.
4. **Tighten the pipe.** Remove the current user's access (the elevated helper connects
   through the Administrators entry), deny network access, and test the access rules.
5. **Test with Administrator Protection on** and with a standard user elevating with another
   administrator's credentials. The caller check is expected to need a different Windows API
   (`QueryFullProcessImageName`) there.
6. **Separate deadlines.** A change that has started is never cancelled part-way, and the
   app waits longer than the helper.
