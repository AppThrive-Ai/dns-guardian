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

### Links that open something outside the app (added 2026-12-11, request 17)

The app opens three things outside itself, each only when its link or button is pressed,
each through the Windows launcher, and each a fixed address compiled into the app: the
Windows Settings pages `ms-settings:startupapps` and `ms-settings:network`, and Quad9's
check page `https://on.quad9.net/`. Nothing typed, nothing read from the PC and nothing
received from the network goes into an address. The app starts no program by a path
except its own elevated helper. "Try another browser" passes the same fixed address with
the request for Windows' own "Open with" chooser; Windows shows the chooser and starts
what the person picks. None of this runs elevated, and none of it is a step of a DNS
change.

To name the browser beside the link, the unelevated app asks Windows which app opens
web addresses (`AssocQueryString` for `https`, friendly app name). The name is shown and
used to choose between two fixed cautions; it is never used to judge DNS, never kept,
and never passed to the helper. The app must never read a file in a browser's profile
or installation, read a browser's settings or policies, list installed browsers, or
start a browser by the path of its program. In Chrome and Edge the file that holds the
secure DNS setting also holds the key that protects saved passwords; reading it is what
password-stealing malware does.

## External DNS changes

Treat externally observed DNS changes as facts to evaluate, not commands to reverse. DNS Guardian must not enter a configuration tug-of-war with VPNs, DHCP, corporate policy, other security software, or the user. Reevaluate protection, record non-sensitive configuration history, notify on meaningful degradation, and require explicit action before changing DNS.

Process attribution must be evidence-based. Never assign blame to a process solely because it was active near the change.

## Elevated helper channel (built in Milestone 0, revised in Milestone 5)

- The app starts the helper with a Windows elevation prompt only for an action the user asked for. Nothing elevates at install or at startup.
- One launch handles one operation and then the helper exits. A status check or a restore is one request and one response. A DNS change is two: the request, then the decision to keep the change or roll it back (see "How a DNS change works").
- The request names an operation from a closed enumeration and, for one operation only, the identifier of an approved profile. No request can carry a DNS server address, an adapter, a command, script, executable path, or registry path (see "Decision: the helper sets Quad9 only"). Unknown fields and unknown operations are rejected.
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
  table compiled into the helper. There is no exception: no request can carry an address.
- The helper captures the rollback snapshot itself, immediately before it changes anything,
  and stores it where only administrators can write. A restore request carries nothing:
  the helper restores the one snapshot it made. It can never carry snapshot contents. Otherwise "restore" would mean "set any
  DNS servers an unelevated program chooses".
- "Use automatic DNS" lowers protection. The app must confirm it with the user, and the
  helper must still be safe if a hostile caller requests it: the worst outcome is the DNS the
  network would have supplied anyway.
- The app never reports success because the helper said so. It re-reads the configuration
  from Windows and reports what it observes. "No response" means "state unknown: re-observe".

### Decision: the helper sets Quad9 only

**Decided by the owner on 2026-12-07 (decision 80): DNS Guardian sets Quad9 and no other
provider.** The two Quad9 profiles compiled into the helper (`quad9-secure` and
`quad9-unfiltered`) are the only providers it can set. A request has no member that could
carry a server address, and a request with an unknown member is rejected. The protocol
version is 4.

History. From 2026-12-06 until this decision the helper could also apply a provider the
user had added, after an administrator confirmed its servers in a window the helper
showed. That path, its confirmation window, the list of confirmed providers
(`confirmed-dns-providers.json`), the rules for provider names and lookalike addresses,
and the 5-minute wait for the window are all removed. With them goes the risk the owner
had accepted for that feature: a hostile program running as the user can no longer bring
servers of its own choosing in front of an administrator. The worst a hostile request can
now cause, after the user approves the Windows prompt, is Quad9, the network's own DNS, or
the settings the helper itself saved earlier.

The finding of the Milestone 9 security review that another program could cover the text
of the confirmation window (decision 69) is closed by this removal: there is no window.

The helper's data folder holds only the saved previous settings. It is created owned by
the Administrators group, takes nothing from its parent folder, and grants full control to
Windows itself (SYSTEM) and to Administrators only. Other users of the PC get no access
(decision 78, which let them read it, is reversed). A folder that exists and does not
pass the check is refused, never repaired.

A `confirmed-dns-providers.json` left in that folder by an earlier preview build is never
read again. It stays until an administrator deletes the folder.

A user who wants another provider sets it in Windows Settings. DNS Guardian still reads
and reports on it (see `docs/architecture.md`), and changes nothing about it unless the
user chooses one of DNS Guardian's own actions.

## How a DNS change works (Milestone 5)

The helper accepts three DNS-changing operations and two decision messages:

| Message | What it does |
|---|---|
| `ApplyApprovedDnsProfile` | Sets the approved profile named by identifier (`quad9-secure`, or `quad9-unfiltered` for Quad9 without malware blocking). Waits for a decision. |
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
- **Encryption.** Both Quad9 profiles are written with the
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
6. The app watches the connectivity Windows reports. Once at least 8 seconds have passed
   and Windows reports normal Internet access, the connectivity watch is satisfied; if
   Windows has not reported Internet access by 30 seconds, the app asks for a rollback.
   For `Use Quad9` (either service) one more step follows a satisfied watch: the app has
   Windows look up one name, Quad9's own, and waits up to 8 seconds for an answer. An
   answer keeps the change; no answer asks for a rollback. The app decides no later than
   36 seconds after the change was applied, which is always inside the helper's 60.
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

### Nothing at start, nothing at exit

Settings applied through DNS Guardian stay in place when the app is closed. Starting or
exiting never changes DNS, and the app neither asks at exit nor offers a provider at
start. The choice that allowed both (owner decision of 2026-12-06) was removed by the
owner on 2026-12-08, and with it one path that could lead to a DNS change. The app may
offer once, on Home, to turn on Start with Windows; that starts the observer and nothing
else.

What the window offers is decided from the last observation (`DnsChangeOffers`): a choice
that is already set is not offered, so that Windows is not asked to approve a change of
nothing. That is a matter of presentation. It is not a check the change relies on: the
helper reads the settings itself, and decides for itself whether anything is changed.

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
  text, or more entries or more names than DNS Guardian keeps make the whole file
  unusable, and monitoring starts afresh. The worst a tampered file can cause is a wrong
  history entry, a wrong notification, or a missing one.
- Risk decision (owner, 2026-12-11): the history keeps the names and DNS servers of
  name-resolution rules for particular names that lead to no VPN, when such a rule appears
  or goes. Any program running as the user can read the file, as it can read the rules
  themselves in the registry while they exist; what the file adds is that the names stay
  after the rule is gone, and that a copy of the user's profile carries them. Rules that
  lead to a VPN or virtual network, which most often hold an organization's names, are
  kept as a count and a one-way digest only. The entry is a record and nothing else: no
  notification, no state and no change follows from it, nothing sets a rule or DNS from
  it, and it never says who made a rule. The names are bounded (2,000 for one reading's
  rules, 20,000 in the whole list, the oldest entries going first) so that rules with very
  many names cannot make the file too large to be read again.
- A notification carries text, the state mark as an image from the app's own package, and
  one button, `Open DNS Guardian`. Selecting the notification or the button opens the DNS
  Guardian window, exactly as the first item of the tray menu does. It offers no action
  that changes DNS. Nor does the tray icon or its menu: a click opens the window, and the
  menu's items open the window (`Use Quad9…` on Home, `Use automatic DNS…` at the
  question the window asks before that change) or exit. Every change is still confirmed
  in the window and approved in the Windows prompt.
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
- Risk decision (owner, 2026-12-11): a name-resolution rule stored on this PC under a name
  that starts with `DNS_RESILIENCY_` is not counted as a sign, when it is for particular
  names. Windows 11 was seen to store such a rule for one of Windows Update's hosts on a PC
  where nobody had set a rule, and the question before `Use Quad9` then spoke of a VPN the
  PC did not have. On that PC the rule was written while Windows Update's healing client
  (`SIHClient.exe`, the one program file of Windows that holds this name) was running,
  before the app was installed, and it was gone after a restart. This is why the label is
  believed to be Windows' own; the app does not read which program wrote a rule and does
  not check it. The name is a label, not proof: a program with administrator rights
  can store its rule under such a name, and the question is then not asked for that rule
  alone. That program could change DNS itself, and the question is advice, not
  enforcement, so nothing is lost that was protected. The app never says Windows made the
  rule; Details says what the rule is named and "Set by: Not identified". A rule for every
  name and a rule set by policy count whatever they are named, and the label never
  decides the state or who is said to have changed DNS.

## Release gates for changing DNS: status

These gates were set in Milestone 0. This is where each stands at the end of Milestone 5.

| Gate | What was done | How it is tested | Not yet tested |
|---|---|---|---|
| 1. No code injection through the environment | The helper that ships is compiled to native code (Native AOT), so there is no .NET runtime for startup-hook or profiler variables to act on. A helper running on the .NET runtime detects that and refuses every DNS-changing operation. | The package script runs the published helper alone in an empty folder and requires it to start, which a managed helper cannot. Tests confirm a helper that is not natively compiled refuses to change DNS. | Native compilation happens in CI only: the development PC has no Visual Studio C++ build tools. Setting the variables against the installed native helper and observing that nothing loads has not been done by hand. |
| 2. Refuse to run outside the installed package | The helper checks that its own folder is a real folder, owned by administrators or Windows, that nobody else can change, and refuses to change DNS otherwise. | Tests of the rule against access lists, including the access list of a real installed package folder, a user-writable folder, and a missing folder. | The check on the actually installed native helper, until the owner's acceptance round (the status check reports it). |
| 3. Hostile-request rules | Requests cannot carry adapters, paths, commands, or snapshot contents. The helper chooses adapters and captures and keeps the snapshot itself. A profile is named by identifier. No request can carry a server address (owner decision 80 of 2026-12-07 removed the one operation that did). | Tests that a request with any extra member is rejected, that only `quad9-secure` and `quad9-unfiltered` are accepted as profiles (one test fails if that list grows, another if the list of operations does), that a profile with any other identifier never reaches the helper, and of every rollback rule against a simulated system. | Nothing specific to this gate. |
| 4. Tighten the pipe | Access for Administrators only; the current user's access removed; network access denied. | A test reads the pipe's access rules. | A real elevated helper connecting through the Administrators entry, until the owner's acceptance round. |
| 5. Administrator Protection and standard users | The caller check uses `QueryFullProcessImageName`; the helper keeps nothing in the user's profile; the pipe relies on the Administrators group. This follows the documented design. | **Not tested on any machine.** | Windows Administrator Protection turned on, and a standard user elevating with another administrator's credentials. Both must be tested before a public release. They are optional steps in the owner checklist. |
| 6. Separate deadlines | The helper waits 60 seconds for the decision; the app decides within 40; writing is never cancelled part-way; no decision means rollback. | Tests of the decision rules and of the "app goes away" case. The real 60-second timeout is not waited for in tests. | The timeout itself in a real run. |

One more limit that is not a gate: the code that writes DNS settings through Windows is
exercised only on the CI virtual machine, where two tests set and restore a real adapter's
settings. It has not yet run on a real PC with Wi-Fi. The owner's Milestone 5 acceptance
round is the first time it does.

## Notifications when Quad9 blocks a name (added 2026-12-11)

An opt-in feature that lets the unelevated app learn of lookups that ended in "no such
name" and ask Quad9 whether it blocked them. Off unless the person switches it on and
approves a Windows prompt. The package manifest is unchanged: no capability, no service,
no driver, no packet capture. `docs/store/permissions.md` lists the permission exactly.

**Two operations were added to the helper's closed list**, and the protocol version went
to 5. Both pass the same checks as a DNS change (elevated, compiled ahead of time, running
from a folder only administrators can change), and neither changes a DNS setting.

- `AllowReadingDnsLookupEvents` adds two access-control entries through
  `EventAccessControl`: four rights on DNS Guardian's own tracing session identifier and
  one on the provider `Microsoft-Windows-DNS-Client`.
- `StopAllowingReadingDnsLookupEvents` removes them through `EventAccessRemove`, stops the
  session, and leaves nothing in Windows.

**Whom the permission is for is never taken from the caller.** The request carries
nothing for these operations; a test pins the request's members. The helper does not use
its own identity either, which is another account when a different administrator's
credentials are typed at the prompt, or when Administrator Protection is on. It asks
Windows who is signed in to the session it runs in. Windows starts an elevated program in
the session that asked, and a program can ask only in its own session, so the answer is
the person in whose session the prompt was shown and approved. Only a person's account is
accepted (an account of the PC, a domain or Microsoft Entra ID), never a group. When
Windows names no one, nothing is changed. **Not seen:** the two cases named above; on
2026-12-11 the right account was returned where the same account approved the prompt.
They are steps of the acceptance checklist.

**What a program gains that starts the helper itself.** The helper cannot tell who started
it; the Windows prompt is the boundary, as for a DNS change. A program that asks for
"allow" and gets the prompt approved obtains what the person would have switched on, for
the person signed in, and nothing else: no data comes back from the helper, and no account
of the program's choosing is named. A program that asks for "stop allowing" can end the
feature; the app then shows the switch as off and says why.

**Risk decision: the permission is for an account, not for the app (owner to confirm).**
Windows offers no documented way to let one program read a provider's events. While the
feature is on, every ordinary desktop program running as the person can read which names
are looked up on the PC, when, and by which process, including lookups of other people
signed in to the same PC. This is the main cost of the feature and the reason it is off
by default, approved through a Windows prompt, described on the Settings page before the
switch is touched, and withdrawn completely when switched off. The alternative that was
set aside, a service in the package, needs a restricted capability and an administrator
at install time (owner's decision of 2026-12-11 to try this design first).

**What stays when the app is uninstalled while the feature is on:** the two entries and the
helper's note, because Windows runs no code of the app at uninstall. The person's programs
keep the right until the app is installed again and the feature switched off, or an
administrator removes the entries.

**Untrusted input in the unelevated app.** Three kinds, each read defensively:

- *The event's data* comes from other programs. Its lengths are checked against the buffer;
  the result is read before the name, and a name is made into a string only for "no such
  name". A name that is not a plain DNS name of at least two labels is dropped.
- *The answer to the follow-up question* comes from the network. Its reader never throws,
  never follows a compression pointer, and bounds what it takes. An answer whose
  transaction identifier is not the question's is no answer.
- *Quad9's text about a block* is shown as plain text on one line, cut to 120 characters,
  with control characters and characters that change the direction of text removed. It is
  never a link, markup or a format string.

**The rule for "blocked".** Only "no such name" with an Extended DNS Error of 15, 16 or 17
(RFC 8914). Seen on 2026-12-11 for Quad9's test name: 17, with no text. An ordinary "no
such name", "no data", a failure, a timeout or a malformed answer never notifies.

**What listening costs.** One real-time session with 64 KB buffers and no file; one
provider, filtered at the session to one event. Event tracing never makes the writer of an
event wait, so lookups are not slowed; events the app does not read in time are dropped by
Windows and counted on Technical details. Lookups waiting to be checked are bounded to 256
and verdicts to 512; beyond that the newest is dropped and counted. The session is stopped
on Exit, on process exit and on an unhandled exception; one left by a killed app is stopped
at the next start, and by switching the feature off.

**Nothing follows from a block.** No state changes, no setting is touched, nothing is
repaired. A block is announced and kept in History.
