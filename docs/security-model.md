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
- apply a provider the user added, after an administrator confirmed its servers in the helper's own window;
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
- The request names an operation from a closed enumeration and, for one operation only, the identifier of an approved profile. One other operation carries the details of a provider the user added, which the helper uses only after an administrator confirmed them (see "Decision: applying a provider the user added"). No request can carry an adapter, a command, script, executable path, or registry path. Unknown fields and unknown operations are rejected.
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
  table compiled into the helper. The one exception is a provider the user added: its
  request carries addresses, and they are used only after an administrator confirmed
  exactly those addresses in a window the helper shows itself.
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

Since Milestone 4 the user can add their own DNS provider. The helper's table of profiles
is compiled in, and the helper does not read per-user files, so applying such a provider
means its addresses must reach the helper in a request.

**First decision by the owner on 2026-12-06: the helper applies Quad9 only.** Superseded
the same day, after the owner tried the Milestone 4 build:

**Decided by the owner on 2026-12-06: the helper can apply a provider the user added, after
an administrator confirmed its servers.** How it works:

1. The app sends `ApplyUserAddedDnsProfile` with the provider's name, up to two IPv4 and
   two IPv6 server addresses, and its DNS-over-HTTPS address. This is untrusted text.
2. The helper checks it with the same rules as when the user typed it
   (`DnsProfileValidator`): real server addresses only, an `https://` address, encryption
   always required, and neither the name nor an address of a provider DNS Guardian offers
   itself. A well-known provider that DNS Guardian only names (Cloudflare, Google Public
   DNS, AdGuard) is accepted solely as itself: its own servers, under its own name, with
   its own DNS-over-HTTPS address. So the confirmation window can never show "Quad9" or
   "Cloudflare" above other servers, or another name above theirs.
3. The helper looks in its list of confirmed providers,
   `AppThrive DNS Guardian\confirmed-dns-providers.json` under the computer-wide program
   data folder. The folder is the same administrator-only folder as the snapshot, checked
   the same way on every use and never repaired. If the folder cannot be trusted, nothing
   is changed. Users of the PC can read the folder and nothing more (decision 78): the
   app reads the list there to know whether removing a provider needs the helper. A
   folder that passes the check but was made before users could read it is given that one
   read entry; that is the only change the helper ever makes to an existing folder.
4. If exactly these servers and this DNS-over-HTTPS address are in the list, the helper
   goes on. The name is not part of the comparison, so an earlier confirmation cannot be
   reused for other servers by repeating a name.
5. Otherwise the helper shows its own window with the name, the addresses and the
   DNS-over-HTTPS address, and asks whether to use them. The buttons are OK and Cancel,
   with Cancel as the default; no letter key answers the window. Only an explicit OK
   continues. The helper then saves the provider to the list; if it
   cannot be saved safely, nothing is changed.
6. From here the change is the same transaction as for Quad9: snapshot, write, read back,
   wait for the decision, roll back unless told to keep.

What the window can be trusted for: the elevated helper shows it, and Windows does not let
a program without administrator rights change an elevated window's text or press its
buttons.

What it cannot be trusted for (found in the Milestone 9 security review): the window is on
the user's own desktop, so a program running as the user can draw a window of its own over
this one's text and show other servers there, leaving the buttons uncovered. Windows' own
approval prompt avoids this with a separate desktop; this window does not. A person who
approves the Windows prompt for a program they did not start, and then presses OK, can be
shown false details. Closing this needs the confirmation to be shown on a separate desktop
the helper creates, which is not built. It is recorded as an open risk for the owner in
`docs/threat-model.md`.

The name in the window is labelled as typed by whoever added the provider. Names can hold
only plain English letters, digits, spaces and a few marks, cannot be or contain the name
of a provider DNS Guardian names unless the DNS-over-HTTPS address is in that provider's
own domain, and a DNS-over-HTTPS address that merely looks like such a provider's is
refused. The helper applies these rules itself; it does not rely on the app.

The app waits up to 5 minutes for the first answer of this operation, because a person is
reading the window. If the window is answered later than that, the app has stopped
listening, and the helper puts any change back.

What a request still cannot do: choose adapters, name a file or registry path, run a
command, or supply snapshot contents.

**Residual risk, stated plainly.** A hostile program running as the user can start the
helper with servers of its own choosing. The user then sees the usual Windows approval
prompt for DNS Guardian, followed by the helper's window showing those servers. The
protection is the administrator reading that window and choosing Cancel. An administrator
who chooses OK without reading it sends this PC's lookups to those servers, encrypted, until
the setting is changed again. With Quad9 only, the worst such outcome was Quad9 or the
network's own DNS. The owner accepted this in exchange for being able to choose a provider.
The change is still saved first, watched, and rolled back if Windows loses Internet access.

## How a DNS change works (Milestone 5)

The helper accepts four DNS-changing operations and two decision messages:

| Message | What it does |
|---|---|
| `ForgetConfirmedDnsProvider` | Takes one user-added provider out of the list of confirmed providers, when the user removes it. Carries the details of the provider, checked as for `ApplyUserAddedDnsProfile` and used only to choose which entries to drop. Reads and writes no DNS setting. |
| `ForgetConfirmedDnsProviders` | Empties the list of confirmed user-added providers. Takes nothing; reads and writes no DNS setting. The worst a hostile caller achieves is that the user is asked to confirm again. |
| `ApplyApprovedDnsProfile` | Sets the approved profile named by identifier (`quad9-secure`, or `quad9-unfiltered` for Quad9 without malware blocking). Waits for a decision. |
| `ApplyUserAddedDnsProfile` | Sets a provider the user added, whose details the request carries, after an administrator confirmed its servers (see the decision above). Waits for a decision. |
| `UseAutomaticDns` | Makes the connections take their DNS servers from the network. Waits for a decision. |
| `RestorePreviousDnsSettings` | Puts back what the helper saved before its most recent change. One step, no decision. |
| `KeepAppliedChange` | Second message of a change: keep it. |
| `RollBackAppliedChange` | Second message of a change: put the saved settings back. |

What the helper decides for itself, whatever the request says:

- **Which adapters.** Only the active hardware Wi-Fi and Ethernet adapters, chosen by the
  same `AdapterPolicy` the app displays. VPN, virtual, tunnel, Bluetooth, mobile broadband
  and disconnected adapters are never written.
- **Which settings.** Only from four places: the approved profile table compiled into the
  product, "automatic" (no manual servers), the snapshot the helper saved itself, or a
  provider the user added whose servers an administrator confirmed in the helper's window.
- **Encryption.** Quad9 and every provider the user added are written with the
  DNS-over-HTTPS address set explicitly and unencrypted fallback not allowed. The fallback
  flag is set only when the settings being written say so, which today happens only when
  restoring a snapshot that had it.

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
   success because the helper said so. After applying a provider it also checks that Windows
   reports that provider with encryption on each connection, and says so plainly if not.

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

### Offers at start and at exit

By default, settings applied through DNS Guardian stay in place when the app is closed.
A user can turn off `Keep my DNS settings when DNS Guardian is closed` (owner decision,
2026-12-06). Then:

- On exit, if the provider last set through DNS Guardian is in use, the app asks whether
  to go back to automatic DNS first. The choices are to do that and exit, to exit and keep
  the provider, or not to exit.
- After the next start, if Windows reports normal Internet access and that provider is not
  in use, the app shows an offer with a `Use <name>` button. It can be closed.

Both are questions. Starting or exiting never changes DNS by itself. An accepted offer is
an ordinary change: the same helper, the same Windows approval prompt, the same snapshot,
watch and rollback. The offer is worked out again after every observation, so a network
change can make it appear (for example once a network's sign-in is complete) or go away,
but a network change never accepts it. The offer to set a provider is not shown while
Windows reports anything other than normal Internet access, so secure DNS is not offered
on a network that still needs sign-in.

The choice and the identifier of the last provider are kept in `preferences.json` in the
app's own data folder. Any program running as the user can edit that file. It only decides
what the app offers; nothing privileged reads it, and it cannot cause a change without the
user's click and the Windows prompt. Nothing changes if the app crashes, is ended by
Windows, or the PC shuts down: the settings then stay as they were. A permanently running
administrator service that would make these changes without prompts was declined by the
owner.

## Monitoring, the change history and notifications (Milestone 6)

- Monitoring runs in the app, without administrator rights, and only reads. The code that
  compares observations and decides on notifications (`DnsGuardian.Core`, namespace
  `Monitoring`) has no way to change DNS. A change signal, a change that was noticed, and a
  notification are never treated as permission to change anything. Drift is reported, not
  repaired.
- The elevated helper takes no part in monitoring and never reads the history file.
- `dns-change-history.json` is in the app's own data folder, so any program running as the
  user can edit it. It is only compared and shown. Nothing sets DNS from it. It is read
  strictly: unknown or missing members, an invalid address, an undefined value, overlong
  text, or more entries than DNS Guardian keeps make the whole file unusable, and
  monitoring starts afresh. The worst a tampered file can cause is a wrong history entry, a
  wrong notification, or a missing one.
- A notification carries text and one button, `Open DNS Guardian`. Selecting the
  notification or the button opens the DNS Guardian window, exactly as `Open DNS Guardian`
  in the tray menu does. It offers no action that changes DNS.
- Notifications are Windows app notifications, so that one that was missed stays in the
  Windows notification center. For a notification selected while the app is not running,
  the package registers the app's own executable as the program Windows starts
  (`windows.comServer` and `windows.toastNotificationActivation` in the manifest). That
  start is unelevated and takes no input from the notification: the app opens its window
  and observes, as on any start.
- Attribution is conservative. A change is put down to DNS Guardian only when it is seen
  at the end of DNS Guardian's own change, the helper reported that change as made, and the
  adapter is one DNS Guardian changes. No program is ever named.
- Residual risk: a program that changes DNS and also edits the history file, or changes DNS
  while DNS Guardian is not running and edits the remembered settings to match, can keep a
  change from being announced. Both files are the user's own; DNS Guardian is not a defense
  against software already running as the user. The state shown in the window and the tray
  is always worked out from what Windows reports now, not from the file.

## Organization and VPN signals (Milestone 7)

- The signals are read in the app, without administrator rights, through documented
  Windows functions and policy registry keys. Reading them changes nothing and contacts
  nothing on the network. The elevated helper takes no part and the helper protocol is
  unchanged.
- Only yes, no, a count, or unknown is kept, in memory. The names of the domain, the
  tenant and the account are not kept, shown, logged, or written to disk, and nothing is
  sent anywhere.
- The assessment can only add a question before a change the user asked for. It cannot
  start a change, and it does not replace any existing check: the Windows approval prompt,
  the saved previous settings and automatic rollback all still apply after the user
  confirms.
- The warning is advice, not enforcement. It runs in the unelevated app, so a program
  running as the user could skip it, exactly as it could ask for a change itself. Such a
  program still meets the Windows approval prompt. An organization that must prevent DNS
  changes does so by not giving users administrator rights, not through DNS Guardian.
- A signal that cannot be read is unknown and counts for nothing, so a failed read can hide
  a sign but can never invent one.

## Release gates for changing DNS: status

These gates were set in Milestone 0. This is where each stands at the end of Milestone 5.

| Gate | What was done | How it is tested | Not yet tested |
|---|---|---|---|
| 1. No code injection through the environment | The helper that ships is compiled to native code (Native AOT), so there is no .NET runtime for startup-hook or profiler variables to act on. A helper running on the .NET runtime detects that and refuses every DNS-changing operation. | The package script runs the published helper alone in an empty folder and requires it to start, which a managed helper cannot. Tests confirm a helper that is not natively compiled refuses to change DNS. | Native compilation happens in CI only: the development PC has no Visual Studio C++ build tools. Setting the variables against the installed native helper and observing that nothing loads has not been done by hand. |
| 2. Refuse to run outside the installed package | The helper checks that its own folder is a real folder, owned by administrators or Windows, that nobody else can change, and refuses to change DNS otherwise. | Tests of the rule against access lists, including the access list of a real installed package folder, a user-writable folder, and a missing folder. | The check on the actually installed native helper, until the owner's acceptance round (the status check reports it). |
| 3. Hostile-request rules | Requests cannot carry adapters, paths, commands, or snapshot contents. The helper chooses adapters and captures and keeps the snapshot itself. A built-in profile is named by identifier. Addresses arrive only for a provider the user added, and are used only after an administrator confirmed them in the helper's own window (changed by owner decision on 2026-12-06; see the residual risk above). | Tests that a request with any extra member is rejected, that only `quad9-secure` and `quad9-unfiltered` are accepted as built-in profiles (one test fails if that list grows), that a user-added provider is refused without confirmation and not asked about twice, and of every rollback rule against a simulated system. | The confirmation window itself on a real PC, until the owner's acceptance round. That an unelevated program cannot press its buttons relies on Windows and is not tested by us. |
| 4. Tighten the pipe | Access for Administrators only; the current user's access removed; network access denied. | A test reads the pipe's access rules. | A real elevated helper connecting through the Administrators entry, until the owner's acceptance round. |
| 5. Administrator Protection and standard users | The caller check uses `QueryFullProcessImageName`; the helper keeps nothing in the user's profile; the pipe relies on the Administrators group. This follows the documented design. | **Not tested on any machine.** | Windows Administrator Protection turned on, and a standard user elevating with another administrator's credentials. Both must be tested before a public release. They are optional steps in the owner checklist. |
| 6. Separate deadlines | The helper waits 60 seconds for the decision; the app decides within 40; writing is never cancelled part-way; no decision means rollback. | Tests of the decision rules and of the "app goes away" case. The real 60-second timeout is not waited for in tests. | The timeout itself in a real run. |

One more limit that is not a gate: the code that writes DNS settings through Windows is
exercised only on the CI virtual machine, where two tests set and restore a real adapter's
settings. It has not yet run on a real PC with Wi-Fi. The owner's Milestone 5 acceptance
round is the first time it does.
