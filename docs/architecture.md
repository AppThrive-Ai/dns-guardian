# Architecture

## Principle

DNS Guardian is a Windows DNS observer/configurator, not part of the DNS traffic path.

## Components

### DnsGuardian.App
WinUI 3 UI, tray integration, lifecycle, presentation, and orchestration. Runs unelevated.

### DnsGuardian.Core
Provider profiles, state evaluation, explanations, adapter policy, snapshots, and safe-change transaction logic. Keep OS-independent where practical.

### DnsGuardian.Windows
Windows-specific integration:

- `WindowsConnectivityMonitor`
- network adapters
- DNS server configuration discovery
- DoH state discovery
- network change events
- VPN/managed-environment signals

### DnsGuardian.ElevatedHelper
Short-lived elevated process for validated DNS mutation and restoration only.

## State model

Top-level state is intentionally simple:

1. `NoInternet` when Windows does not report normal Internet access.
2. `DnsNotSecured` when Windows reports Internet access but some DNS lookups are not set up to be encrypted, or verification is insufficient.
3. `DnsPartlySecured` when every DNS server is set up for encryption but unencrypted fallback is allowed.
4. `DnsSecured` only when Windows reports Internet access and all DNS-security checks pass.

Detailed diagnostic state remains orthogonal.

## No duplicate connectivity stack

DNS Guardian does not maintain a second generic Internet reachability engine. It listens to and reads native Windows connectivity state. DNS resolution and DNS-security verification remain separate checks.

## Captive portal lifecycle

Native Windows connectivity state is authoritative for recognizing constrained/no-Internet transitions. DNS Guardian does not implement a second captive-portal detection service.

On a network change: debounce, observe Windows state, update the state model, and reevaluate DNS security only when normal Internet access is available. Network change never authorizes automatic DNS mutation.

If a captive/guest network requires network-provided DNS, DNS Guardian favors restoring automatic DNS through an explicit safe user action rather than fighting the network. After portal completion, reevaluate and report `DNS Not Secured` if appropriate; do not silently force the preferred resolver back on.

## Network-change reevaluation pipeline

The Windows network-status event is the canonical trigger for reevaluation while the application is active. The pipeline is:

`Windows event -> debounce -> read native connectivity -> evaluate DNS security when Internet is available -> calculate the state -> update UI -> notify only on material state transition`

The event does not grant permission to mutate DNS. Captive portal, VPN, corporate, and guest-network safety rules still apply.

## DNS configuration observation

Maintain a last-observed DNS configuration per managed adapter and compare it with newly observed state after relevant Windows/network/DNS change signals. Drift detection is required; process attribution is opportunistic and evidence-based.

The domain model must distinguish `change detected` from `change attributed`. Unknown attribution is valid. DNS Guardian-originated mutations are confirmed through its own transaction identifiers/state rather than guessed from surrounding processes.

## Observation pipeline (Milestone 1)

Milestone 1 is the read-only build. It shows what Windows reports and gives no "secured" or
"not secured" verdict; that evaluation arrives in Milestone 2.

An *observation* is one read-only snapshot (`DnsObservation`). It holds:

- the time and the reason for the read (`ObservationTrigger`: startup, `Check again`, a
  change signal, the PC waking, a DNS change chosen in DNS Guardian, the window opened
  again, or a notification that was held back);
- the connectivity state as Windows reports it;
- every adapter Windows reports, each with an assessment: its category, whether it is a
  management candidate, and a plain-language reason (see "Adapter classification" in
  `docs/windows-dns.md`);
- each adapter's DNS servers for IPv4 and IPv6, each paired with the encryption Windows is
  *configured* to use for that server.

Whose DNS answer Windows uses is worked out once, from the observation:
`DnsObservation.ConnectionsInAnswerOrder` orders the adapters and gives each its metric and
place, beside the rule for every name and the preferred VPN. Home, Details,
`How a lookup travels`, the VPN notification and the Quad9 test take their order from it, and
`WhoseAnswerSentences` holds what the app says about it.

The flow is:

`Windows change signal -> debounce -> read connectivity -> read adapters and DNS -> assess each adapter -> observation -> describe as text -> window and tray tooltip`

1. **Signals.** Two signals from Windows start the flow: "network status changed" and "DNS
   configuration may have changed". Neither says what changed. The first read at startup and
   the `Check again` button skip the wait and read at once.
2. **Early read, then debounce.** Windows raises several signals in quick succession when a
   network changes, and writes one change in several steps. The first signal of a burst is
   followed at once by an early read (`DnsObservationMonitor.EarlyObservationMade`), which
   only updates the window and the tray icon: it may show settings half-written.
   `ObservationDebouncer` waits until the signals have been quiet for 1 second, then asks for
   the read that counts: only that one is compared with the last state, recorded in the
   history, or notified about (decision 81). A stream of signals that never stops cannot
   postpone it by more than 4 seconds after the first signal.
3. **Read.** `DnsObservationMonitor` reads connectivity first, then all adapters, and
   assesses each adapter with `AdapterPolicy`.
4. **Describe.** `DnsObservationDescriber` turns the observation into the text the app shows.
5. **Show.** The window and the tray tooltip are updated on the UI thread.

### Which project owns what

| Project | Part of the pipeline |
|---|---|
| `DnsGuardian.Core` | The observation model, `ObservationDebouncer`, `DnsObservationMonitor`, `AdapterPolicy`, `DnsObservationDescriber`, and the interfaces that stand for Windows (`IWindowsConnectivityMonitor`, `INetworkAdapterDnsReader`, `IDnsConfigurationChangeNotifier`). No Windows calls. |
| `DnsGuardian.Windows` | The real implementations of those interfaces: `WindowsConnectivityMonitor`, `WindowsNetworkAdapterDnsReader` (with `InterfaceHardwareFactsReader` for adapter facts), and `WindowsDnsConfigurationChangeNotifier`. |
| `DnsGuardian.App` | Creates the monitor, shows each observation in the window, and passes the short status line to the tray icon. |
| `DnsGuardian.ElevatedHelper` | Not part of this pipeline. |

### Rules

- **This path is read-only.** A change signal causes a fresh read and nothing else. Nothing
  in the pipeline can change DNS, and a signal is never treated as permission to change it.
- The pipeline runs without administrator rights.
- Connectivity is whatever Windows reports. The pipeline sends no test traffic of its own.
- Wording reports configuration, not behavior on the network. The text says DNS over HTTPS
  is "configured" or "required"; it never claims that lookups are encrypted. A network with
  limited access "may require you to sign in"; it is not called a captive portal. A VPN is an
  indication only ("Possibly in use").

### Not in this milestone

- No secured/not-secured verdict (Milestone 2). Until then the monitor reads DNS
  configuration on every observation, whatever the connectivity state, because there is no
  evaluation to hold back.
- No notifications. They were added in Milestone 6.
- No corporate or managed-DNS indication. It was added in Milestone 7.
- No DNS drift history. In this milestone each observation replaces the one before it on
  screen. Comparing and recording was added in Milestone 6.

## State evaluation (Milestone 2)

`DnsProtectionEvaluator` (in `DnsGuardian.Core`) turns one observation into one of the four
states, the names of the DNS providers in use, and a list of findings. It is a pure
function with no access to the system.

Order of decisions:

1. **Connectivity first.** If Windows does not report normal Internet access the state is
   `No Internet` and DNS is not judged at all.
2. **Computer-wide policy.** If a Windows policy forbids DNS over HTTPS, or has a value DNS
   Guardian does not recognize, a finding is raised.
3. **Each active Wi-Fi or Ethernet connection.** Every DNS server must have DNS over HTTPS
   set up. Windows may use any server on the list, so one unencrypted server is enough. A
   server whose encryption allows falling back to unencrypted DNS raises a milder finding.
   An encryption setting that cannot be confirmed counts as not secured: a DNS-over-HTTPS
   address that is not an https address, or a setting that relies on Windows' own
   known-server list for a server DNS Guardian does not recognize.
4. **Every other active adapter with its own DNS.** A VPN or virtual adapter, a tethered
   phone, or an adapter Windows could not classify may be answering lookups. The same test
   is applied and reported as one finding per adapter, worded without blaming the VPN. If
   its settings could not be read, that is what the finding says.

Each finding carries the best state it still allows. The state shown is the lowest of them:

| Findings | State | Color |
|---|---|---|
| None | `DNS Secured` | Green |
| Only "unencrypted fallback allowed" | `DNS Partly Secured` | Yellow |
| Anything else, including anything unreadable or not understood | `DNS Not Secured` | Red |

So an inconclusive check cannot come out as Secured or Partly Secured.

**The provider does not decide the state.** Any provider reached with required encryption
is Secured. The app says who it is when it recognizes the addresses: Quad9, the other two
services Windows itself knows (Cloudflare and Google Public DNS), and AdGuard. For a
recognized provider other than Quad9 the status adds "<name> was not set by DNS Guardian,
which sets only Quad9." Anything else is described as a provider DNS Guardian does not
recognize, with its address, and never as unsafe. A provider's address reached through some
other DNS-over-HTTPS address is not credited to that provider. The servers of a VPN or
other active adapter count too, because lookups may go through them; the tray tooltip names
a provider only when there is exactly one and nothing unrecognized.

What "Secured" means, precisely: Windows is *configured* for encrypted lookups with no
unencrypted fallback. Windows offers no way to observe individual lookups. This is the one
configuration in which Windows fails a lookup rather than send it unencrypted.

`DnsProtectionDescriber` produces the wording. The app does not speak of policies. The
state is shown as text in the window and the tray tooltip ("DNS Secured by Quad9"). The
tray icon differs by symbol as well as color (check mark, ring, exclamation mark, bar).

Not in this milestone, and delivered later: adding or choosing a provider (M4), changing
DNS (M5), notifications (M6), and organization and VPN safety signals beyond the above (M7).

## Explain my DNS (Milestone 3)

`DnsExplainer` (in `DnsGuardian.Core`) turns one observation and its evaluation into a
`DnsExplanation`: what the state means, who answers the lookups, why the state is not
Secured, what the user can do, and the technical details behind it.

It is a pure function. The same observation always gives the same text, nothing is
computed off this PC, and no DNS detail is sent anywhere (PRD sections 11 and 23). No AI
service is involved.

Wording rules it keeps:

- It restates what was observed and never claims to know how an individual lookup travelled.
- A DNS server on the local network is described as "usually your router", which passes
  lookups on to someone else.
- A provider that is not recognized is said to be just that, with "that does not mean it is
  unsafe".
- A VPN's own DNS is described as normal and is not blamed.
- A PC under an organization's policy is pointed to its IT administrator.
- It never suggests DNS Guardian changes anything by itself.

In the window the explanation is part of the Details page: "What this means" and "What you
can do" are closed sections under the connection cards, rewritten after every check. Who
answers, the reasons and the observed facts are not repeated there: the connection cards
and the Technical details page already hold them.

## Provider profiles (Milestone 4)

A `DnsProfile` (in `DnsGuardian.Core`) describes a secure DNS provider with the fields PRD
section 12 lists: identifier, name, description, IPv4 and IPv6 servers, DNS-over-HTTPS
address, encryption behavior, filtering, what DNS Guardian can verify, and documentation.

- **Two profiles, both Quad9.** `Quad9` (recommended) and `Quad9 (no malware blocking)`
  (added in Milestone 8). They are compiled into the product, and they are the only
  providers DNS Guardian can set. Quad9 is a non-profit that states it does not keep a
  record of the user's IP address; DNS Guardian cannot verify what any provider does.
- **No profiles of the user's own (owner decision 80, 2026-12-07).** From Milestone 4 until
  that decision the user could add another provider. `DnsProfileValidator`,
  `UserDnsProfileStore` and the file `user-dns-providers.json` are removed. A file left by
  an earlier preview build is never read again and goes when the app is uninstalled.

Recognizing a provider is separate from setting one. The evaluator is given the list
`DnsProvider.BuiltIn` (Quad9, Quad9 without malware blocking, Cloudflare, Google Public
DNS, AdGuard) only to *name* who answers. A user who wants another provider sets it in
Windows Settings; DNS Guardian reports on it like on any other and shows `DNS Secured` when
it is reached with required encryption.

A connection set to "use Windows' own list" for encryption is accepted only for the
providers Windows ships settings for (Quad9, Cloudflare, Google). For any other server the
DNS-over-HTTPS address must be set explicitly in Windows, because Windows has no entry for
it.

The elevated helper does not read per-user files and takes no server address in a request.
It sets a provider only from the two profiles compiled into it (`docs/security-model.md`,
"Decision: the helper sets Quad9 only").

## Transactional DNS change (Milestone 5)

From this milestone DNS Guardian can change DNS settings, only when the user chooses an
action on the page `DNS options` (named `DNS setting` until decision 150, and `Change DNS` until request 17) or on Home's card: Quad9 (`Use Quad9` on `DNS options`, `Secure my DNS` on Home), Quad9 without malware blocking
(the button `Turn off` in the Quad9 card's row `Malware blocking`, shown while Quad9 is in use; `Turn on` there applies Quad9 again),
`Restore previous settings`, or `Use Windows Defaults`. The security rules are in `docs/security-model.md`, "How a DNS change
works". The pieces:

In `DnsGuardian.Core` (no Windows calls, runs unelevated):

- `AdapterDnsSettings`: what a person can set on one adapter, namely the manual IPv4 and
  IPv6 servers and each server's DNS-over-HTTPS setting. An empty list means automatic. It
  is both what is written and what is captured. `FindProblem` checks it before any write.
- `DnsSettingsSnapshot` and `DnsSettingsSnapshotSerializer`: the "previous settings" per
  adapter, and their strict on-disk form. A file that is not valid in every detail is not
  used at all.
- `DnsChangeCoordinator`: carries out one change for the app. It checks that Windows reports
  Internet access, starts the helper through `IElevatedHelperClient`, watches the
  connectivity Windows reports, decides keep or roll back, and turns the outcome into a
  plain-language `DnsChangeResult`. It contacts no server itself; for a provider it has
  Windows make one test lookup (`IDnsAnswerCheck`) before the change is kept. After a
  change to Quad9 was kept, and when the person presses `Test` on Details, the app has
  Windows look up Quad9's test name (`IDnsTestLookup`, `Quad9ProtocolTest`; added
  2026-12-10). That lookup takes no part in keeping a change or putting it back. Since request 13
  it is also made by itself, when `Quad9TestSchedule` says one is due: at the first
  reading, on `Check again`, for a DNS change chosen in DNS Guardian, when the window is
  opened again, and after a change; only while the window is open (a test due while it
  is not is made when it is opened), at most once in ten seconds, never on a timer
  (owner decision 145; once a minute and also with the window closed until build 0.1.1177.0).
- The helper protocol (`ElevatedHelperProtocol`): the closed list of operations and
  outcomes, and the validator that holds the approved profile table.
- `AppPreferences` and `AppPreferencesStore` (`Preferences`): whether to show
  notifications; whether the introduction and the notice that the app keeps running
  have been shown; whether Start with Windows has been turned on once, at the first
  start (and whether an earlier build showed its offer); the note of a kept change; and the
  note of a change that waits for its check.
- `DnsChangeAwaitingItsCheck`: the app's own note that a change has been applied and
  waits for its check, written when the wait begins and removed when the change has
  ended. Found at a start, it means the app was ended during the check; History then
  gets one row, "The change was not kept", when what was chosen is not what Windows
  holds. It never leads to a change: the change is not taken up again.
- `KeptDnsChange`: the app's own note that DNS Guardian made a change that was kept and
  can still be undone (when, and on which connections). It decides only whether
  `Restore previous settings` is offered. The helper does not read it.
- `DnsChangeOffers`: decides which changes the window offers, so that none is offered
  that would change nothing. It never changes anything, and the helper does not rely on it.

In `DnsGuardian.Windows`:

- `ElevatedHelperLauncher` implements `IElevatedHelperClient`: the elevation prompt, the
  one-time pipe, and the two-message exchange with its deadlines.
- `WindowsAdapterDnsSettingsAccess` reads and writes `AdapterDnsSettings` for one adapter.
  The write goes through `InterfaceDnsSettingsWriter`, the only place that calls
  `SetInterfaceDnsSettings`.
- `AdministratorOnlyLocation` checks, and creates, folders only administrators can change.
  `AdministratorOnlySnapshotFile` keeps the snapshot in such a folder.

In `DnsGuardian.ElevatedHelper` (the only elevated code):

- `HelperSafetyFacts`: what the helper established about itself: elevated, compiled to
  native code, running from a protected folder. All three are required to change DNS.
- `PrivilegedDnsChanger`: the only code that changes DNS settings. Apply, keep, roll back,
  restore.
- `IPrivilegedDnsEnvironment`: everything outside the process that the changer touches
  (adapters, settings, and the snapshot file). `WindowsPrivilegedDnsEnvironment` is the real one;
  tests use a simulated one so the rollback rules can be exercised without touching a real
  adapter.
- `ElevatedHelperSession`: the pipe exchange and the wait for the decision.

One change, in order:

1. The user chooses an action. For `Use Windows Defaults` the app asks for confirmation.
2. For a profile, the coordinator checks that Windows reports normal Internet access, and
   stops otherwise without any prompt.
3. The launcher shows the Windows elevation prompt and starts the helper.
4. The helper validates the request and its own safety facts.
5. The helper reads the current settings, saves the snapshot, writes the new settings and
   reads them back; on any failure it puts back what it touched.
6. The helper answers that the change is applied and waits for the decision.
7. The coordinator watches Windows connectivity: 3 to 30 seconds for a provider (owner
   decision 127), 8 to 30 for `Use Windows Defaults`. For a provider it then has
   Windows make one test lookup of the provider's own name (up to 8 seconds). It sends keep
   or roll back no later than 36 seconds after the change was applied.
8. The helper keeps the change, or puts the snapshot back and confirms it, and exits.
9. The app reads Windows again and shows the state it finds, with the result message.

Between runs: applied settings stay. They are Windows settings, and nothing is asked at
exit or offered at start (owner's revision of 2026-12-08, which removed the choice to go
back to automatic DNS on exit, `BetweenRunsDnsOffer` and the offer card). Exit is refused
only while a change is running (`MainWindow.MayExitNow`): the change is watched from the
app's process and ends within about half a minute.

When Windows ends the app, the app ends by itself (2026-12-12). Windows says so with the
window message WM_ENDSESSION: at sign-out, at shutdown, and when it updates or removes the
package. The window watches for that message (`MainWindow.WatchWindowMessages`,
`EndOfSessionMessage`) and takes the same way out as `Exit` in the notification area's
menu, from its own message loop a moment later. It does so also while a change is running:
Windows would end the app by force anyway, and the helper, hearing nothing, puts the
settings from before the change back. A close request alone is not taken as that: the
window's Close button sends one too, and the app then goes to the notification area.

The helper is started from another thread than the window's (decision 129): Windows shows
its elevation prompt inside that call, which does not return until the prompt is answered.
Started from the window's thread, as it was until build 0.1.1159.0, it left the app unable
to answer Windows while the prompt was open, and an update that began then ended the app by
force as hung.

One wait (owner decision 125): when Windows ends only this app, as for an update of its
package (the message carries the flag "close the app" and none for a sign-out), and a
change has been applied and waits for its check, the app first lets the change end, for
at most 20 seconds (`EndOfSessionMessage.LongestWaitForARunningDnsChange`), and then
ends (`MainWindow.EndForWindows`). The change is kept or put back by the same rule as
always. At a sign-out, a restart or a shutdown there is no wait.

What becomes of a change when the app is gone before its check has ended depends on
whether the helper is still running. After this wait has run out, after Task Manager's
`End task` or after a crash of the app, it is: the helper finds the pipe closed and puts
the change back. At a sign-out, a restart, a shutdown or a loss of power it is not:
Windows ends the helper together with the app, the change stays in place, and nothing has
checked it (seen in the acceptance run on build 0.1.1158.0, step af3; the sentence above
that the helper "puts the settings from before the change back" holds only while the
helper runs). Either way the app finds its note (`DnsChangeAwaitingItsCheck`) at its next
start and says what it finds: a change that is not in place gets the History row "The
change was not kept"; a change that is in place is recorded as DNS Guardian's own, at
the time it was made, without a notification, and `Your previous settings` is offered,
because the helper saved the settings from before the change when it applied it. Nothing
is changed at that start and nothing is asked.

The app is built with the Windows App SDK self-contained (`WindowsAppSDKSelfContained` in
`DnsGuardian.App.csproj`): its runtime DLLs sit in the package beside the app and the
package manifest has no `Microsoft.WindowsAppRuntime` framework dependency. winget installs
without administrator rights and cannot install that dependency, so a package that needs it
could not be published there. `AppNotificationManager.IsSupported()` is still checked and its
fallback (the notification-area icon) is kept. About reads the Windows App SDK version from
the runtime file the app loaded (`Microsoft.WindowsAppRuntime.dll`, "2.7" for 2.7.x), because
`RuntimeInfo` describes a framework package that does not exist in this layout.

The helper that ships is compiled to native code by the package script. An ordinary
`dotnet build` produces a managed helper that answers the status check and refuses to
change DNS.

Not in this milestone: notifications and the change history, which were added in
Milestone 6, and organization and VPN safety checks before a change, which were added in
Milestone 7.

## Monitoring (Milestone 6)

After every observation the app compares what it saw with what it saw before. It records
changes of DNS configuration in a short history and shows a notification when protection
materially changes. All of it is read-only.

### The pieces

In `DnsGuardian.Core` (namespace `Monitoring`, no Windows calls):

| Piece | What it does |
|---|---|
| `DnsConfigurationDriftDetector` | Compares an observation with each adapter's DNS configuration as last seen while it was connected. Returns one `DnsConfigurationChangeEvent` per adapter that differs, and the list to compare with next time. |
| `RecordedAdapterDnsConfiguration`, `RecordedDnsServer` | What is remembered of one adapter: its identifier and name, its DNS servers with their encryption settings and DNS-over-HTTPS addresses, and whether they were set manually or supplied by the network. Text only. Nothing ever sets DNS from these records. |
| `DnsChangeAttribution` | What can be said about who made a change: `DnsGuardian`, `NetworkContext`, or `Unknown`. |
| `ProtectionNotificationPolicy` | Decides whether a new evaluation calls for a notification, and writes its title and text. |
| `DnsProtectionWatch` | Takes one observation and its evaluation, runs the two above, and returns what to remember, the new changes, and the notification, if any. A pure function. |
| `DnsMonitoringState`, `DnsMonitoringStateStore` | What is remembered between observations and between runs, and the file it is kept in (`dns-change-history.json` in the app's own data folder). |
| `RecordedNameResolutionRule`, `RememberedNameResolutionRule` | A name-resolution rule for particular names as History keeps it when it appears or goes (names, DNS servers, where Windows kept it), and as it is remembered between observations: with that content when it leads to no VPN, as a digest alone when it leads to one. |
| `DnsConfigurationChangeDescriber` | Turns a history entry into a sentence. |
| `ObservationTrigger.SystemResumed`, `DnsObservationMonitor.ObserveAfterSettling` | A request for a debounced observation for a reason other than the two change signals. Used when the PC wakes from sleep. |

In `DnsGuardian.App`:

- `MainWindow.WatchForChanges` calls `DnsProtectionWatch.Advance` after each observation is
  shown, saves the state when it changed, refreshes the History page, and raises
  `NotificationRequested`.
- `NotificationAreaIcon.ShowNotification` shows the notification through the tray icon
  (`Shell_NotifyIcon`). Selecting it opens the window, as the first item of the tray
  menu does. It can do nothing else.
- The window subscribes to the Windows App SDK `PowerManager.SystemSuspendStatusChanged`
  event and asks for an observation when the PC wakes.
- `Preferences` (named `Settings` until decision 152) has `Notify me when DNS protection changes` (on by default, kept as
  `ShowNotifications` in `preferences.json`) and `Show a test notification`.

### What counts as a change

- An adapter's DNS servers, their order, their encryption settings, a DNS-over-HTTPS
  address, or the manual or network source differs from when the adapter was last seen
  connected.
- An adapter not seen before appears with DNS servers.
- Not a change: an adapter disconnecting, or reconnecting with the same settings; a renamed
  connection; the three placeholder IPv6 addresses Windows adds by itself; a source Windows
  could not report; the loopback adapter.

A change is recorded whatever the connectivity state, including on a network that still
needs sign-in.

### Attribution

- `DnsGuardian`: the change was seen in the first observation after a change DNS Guardian
  itself made at the user's request, the helper reported the change as made (`Completed`,
  or `RollbackFailed`), and the adapter is one DNS Guardian changes (active hardware Wi-Fi
  or Ethernet).
- `NetworkContext`: the servers were supplied by the network before and after, and the
  addresses differ. This is what joining another network looks like.
- `Unknown`: everything else. Windows does not tell an app which program changed DNS
  settings (`docs/feasibility-report.md`, "Process attribution"), so no program is ever
  named and nothing is inferred from what was running.

### When a notification is shown

The comparison is with the state when Windows last reported Internet access.

| From | To | Notification |
|---|---|---|
| Secured or Partly Secured | Not Secured | `DNS Not Secured`, naming the connection whose settings changed when one did |
| Secured | Partly Secured | `DNS Partly Secured` |
| A lower state | A higher state | A brief one naming the provider |
| Secured or Partly Secured | The same state, but a different provider, after a configuration change DNS Guardian did not make | `DNS provider changed` |
| Anything | The same state otherwise | None |
| Anything | No Internet | None |

### Rules

- **Read-only.** Nothing in this path can change DNS. A change signal, a change that was
  seen, and a notification never lead to a DNS change. Drift is reported, not repaired.
- **The first evaluation ever on a PC is not announced.** It is remembered as the state to
  compare with.
- **No Internet is never announced.** The last state with Internet access is kept, so
  losing and regaining the connection with protection intact stays quiet, and protection
  that did not come back is announced once.
- **DNS Guardian's own change is recorded, not announced.** The user asked for it and sees
  its result in the window.
- **Observations made while DNS Guardian's own change is running are not compared.** The
  settings then pass through states that are not final (applied, then perhaps rolled back).
- **One notification per change.** A later observation that finds the same state says
  nothing. Bursts of signals are already merged by the debouncer.
- **Bounded.** The history keeps the 100 most recent changes and the window shows the
  newest 30. At most 32 adapters are remembered; those seen longest ago are forgotten first.
- **Between runs.** The state is saved when it changes, so a change made while DNS Guardian
  was not running is found, recorded, and announced at the next start.
- **The file is not trusted.** It is read strictly; a file with anything unexpected in it is
  discarded whole and monitoring starts afresh.

### Not in this milestone

- No organization or VPN safety checks before a change. They were added in Milestone 7.
- No process attribution. It is not available within the product's constraints.
- Notifications were shown from the tray icon, which Windows does not keep in the
  notification center. Milestone 9 changed them to Windows App SDK app notifications
  (`WindowsAppNotifier`), which are kept there and carry an `Open DNS Guardian` button. The
  tray icon's notification remains as the fallback when Windows does not take the other.
- No export of the history.

## Organization and VPN safety (Milestone 7)

Before DNS Guardian sets a public DNS provider, it checks for signs that an organization or
a VPN may need this PC's DNS left as it is. When it finds any, it explains the risk and
asks the user to confirm. It never decides for the user, and it never changes anything by
itself.

### The pieces

| Piece | Project | What it does |
|---|---|---|
| `ManagedEnvironmentSignals`, `IManagedEnvironmentReader` | Core | The facts read from Windows, with no verdict. Each is yes, no, a count, or unknown. |
| `WindowsManagedEnvironmentReader` | Windows | Reads the signals. Read-only, unelevated, and contacts nothing on the network. |
| `OrganizationManagementAssessor` | Core | Weighs the signals and the current observation into `NoIndication`, `Possible` or `Likely`, with the list of signs found. A pure function. |
| `OrganizationManagementDescriber` | Core | The text for the main page, for each sign, and for the warning shown before a provider is set. |
| `MainWindow.ConfirmChangeDespiteOrganizationOrVpnAsync` | App | Shows the warning and takes the user's answer before Quad9 or Quad9 without malware blocking is applied (`Use Quad9`, `Turn on`, `Turn off`). |

### The signals

| Sign | Read from | Weight |
|---|---|---|
| The PC is joined to an Active Directory domain | `NetGetJoinInformation` | Strong |
| The PC is joined to Microsoft Entra ID | `NetGetAadJoinInformation` (device join) | Strong |
| The PC is enrolled in device management, such as Intune | `IsDeviceRegisteredWithManagement` | Strong |
| Policy sets name-resolution rules (NRPT) | Subkeys of `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient\DnsPolicyConfig` | Strong |
| Policy sets DNS servers or DNS suffixes | `NameServer`, `SearchList`, `PrimaryDnsSuffix` under `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient` | Strong |
| Policy sets how DNS over HTTPS is used | The `DoHPolicy` value already read on every observation | Strong |
| A work or school account was added to the PC | `NetGetAadJoinInformation` (workplace join) | Ambiguous |
| Name-resolution rules set on the PC, not by policy | Subkeys of `HKLM\SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig` | Ambiguous |
| A VPN or virtual adapter with its own DNS servers is active | The observation (`ActiveVpnOrVirtualAdaptersWithDns`) | Ambiguous |

One strong sign gives `Likely`. Ambiguous signs, which personal PCs also show, give
`Possible`, however many of them there are. No signs give `NoIndication`.

### Rules

- **Read-only and unelevated.** The reader calls documented Windows functions and reads
  registry keys. It changes nothing and contacts nothing on the network.
- **Unknown counts for nothing.** A signal Windows could not report, or a function a
  Windows edition does not have, is "unknown". It is never taken as yes or as no. A
  registry key that cannot be read counts as absent.
- **A workgroup is not a domain.** Every home PC is in a workgroup.
- **No names.** Only yes, no, or a count is kept. The names of the domain, the tenant and
  the account are not kept, shown, or stored.
- **Only setting a provider is questioned.** `Restore previous settings` and `Use automatic
  DNS` move DNS back toward what the network supplies, so they are never held up.
- **Never automatic.** The assessment leads to text on the page and to a question before a
  change the user asked for. Nothing in it can change DNS, and it never blocks a change the
  user confirms. `Cancel` is the default button.
- **Never an accusation.** The text says an organization "appears to" run the PC and "may"
  need its DNS. A VPN and its DNS servers are never called unsafe (PRD section 17).
- **When the signals are read.** At start, each time the app checks at the user's request
  (`Check again`, and the checks the app makes after its own actions), and again immediately
  before a provider is set, because a VPN may have connected since. Checks caused by
  Windows change signals reuse the last reading; the VPN sign comes from every observation.
- **Nothing is stored.** The signals live in memory only.

### What the user sees

- A card on Home: what was found in one line, what it may mean, and a link to the
  Details page. `Secure my DNS` is then an ordinary button. Signs that an organization runs
  the PC show the card in every state; a VPN, a work account or DNS rules show it only
  when Home offers `Secure my DNS` (owner decision 87). The confirmation before a change
  does not depend on the card.
- `Organization or VPN` and `Signs of an organization` on the Details page: the sentences,
  the signs found, each raw signal and the assessment.
- Before a provider is set when the assessment is `Likely` or `Possible`: a dialog titled
  `Change DNS to <name> on this PC?` with the risk, what was found, and how to go back.
  `Cancel` (the default) changes nothing. `Change anyway` continues to the
  ordinary change with its Windows approval prompt.

### Not in this milestone

- No split DNS and no rewriting of enterprise DNS (PRD section 16: outside V1).
- DNS suffixes and DNS servers at private addresses are not used as signs. Home routers
  hand out both, so they would warn almost everyone.
- The warning is not a block. A user who confirms can still set a provider on a PC an
  organization runs.
- A VPN that directs DNS without an adapter of its own and without name-resolution rules
  is not found.
- Not tested on a real domain-joined, Entra-joined or Intune-enrolled PC.

## The window (redesign after Milestone 9)

The design is in `docs/ux-brief.md`; its section 6 holds every decision and wording added
while it was built. It changed presentation and flow only: when and how DNS is changed is
as the sections above describe.

One window, `MainWindow`, with Home and six pages. Each is reached through a card,
but for History from Home: `Details` through the strip's card on Home, `DNS options`,
`How a lookup travels` and `Preferences` through the line of links under Home's card
(and `How a lookup travels` also through `See what it changes` under `Secure my DNS`), `About` through its card on
Preferences, `History` through the link in Home's card and through its card on Details,
`Technical details` through its card on Preferences. There is no
navigation pane and no footer: a page is left with Back in the title bar or Alt+Left,
which returns to the page it was opened from. Only one is visible
at a time. The tray icon and a notification always open Home. A DNS change is followed on
Home from the Windows prompt to its result, wherever it was started.

Home and the pages are built the way Windows Settings builds a page (owner decision 96):
a status row or a large title, then a stack of cards. The cards are the Windows Community
Toolkit's `SettingsCard` and `SettingsExpander`; a card that leads to a page is
`Controls/PageLinkCard`, the same card with an automation peer that can be invoked. Since
decision 171 Home is one card: the state mark centered above the state and one sentence,
the path, the one action with its reason, and when that was checked with `Check again`
and the latest change with `History`. Above it is one card slot; under it one line of
links to `DNS options`, `How a lookup travels` and `Preferences`. The slot shows one card: the result of a change
that needs attention, else the organization or VPN card, else the introduction. A change
that was made and kept is one line there, with its undo, and the rest of its words are on
Details
(`MainWindow.ShowOneHomeCard`). Start with Windows is turned on once, at the first start
(`MainWindow.TurnOnStartWithWindowsOnceAsync`); Home makes no offer of it.

Where the words come from. Text that depends on what was observed is composed in
`DnsGuardian.Core`, so that it is unit-tested, and the window only places it:

| Shown | Composed by |
|---|---|
| Home: state, the sentence under it, the line (`HomeSummary.Line`), which actions are offered, when DNS was checked | `HomeDescriber` and `HomeSummary` (`Home/HomeSummary.cs`) |
| Details: why sentence, one card per connection, the last change | `HomeDescriber` (`HomeSummary.WhySentence`, `EvidenceRows`, `DescribeLastChange`) |
| How a lookup travels: the route and the sentences under it, for Now and After `Secure my DNS`; the passes the example plays and the stop each sentence is lit at | `LookupViewDescriber` (`Home/LookupView.cs`), from Home's summary and its strip (`LookupPathDescriber`), plus the hosts file's names from `WindowsHostsFileReader` (read when the page opens, kept in memory only); drawn by `MainWindow.LookupView.cs` |
| The card for signs of an organization or a VPN | `OrganizationManagementDescriber.DescribeHomeCard` |
| The result, and the progress shown on Home in the place of `Secure my DNS` | `DnsChangeCoordinator` (title, text, severity), `DnsChangeResultDescriber` (connection names, the check against what Windows reports, the words of a kept change with and without Quad9's test) |
| The sections "What this means" and "What you can do" on Details | `DnsExplainer` |
| Which changes the DNS options page offers ("In use", and whether Restore is shown) | `DnsChangeOffers` |
| Which DNS setting is in use, in words, and what the saved previous settings were | `DnsSettingDescriber` |
| What the one Quad9 card on the DNS options page says: one row with `Use Quad9`, or "In use" with the row `Malware blocking`, its value and its sentence | `Quad9CardDescriber` |
| Home's action and its reason | `HomeRecommendationDescriber` |
| The words around the link to Quad9's own check page | `Quad9CheckPage` (Core); the default browser's name from `DefaultBrowserName` (App) |
| The card that offers Start with Windows once | `MainWindow.ShowOneHomeCard`, `AppPreferences.HasOfferedStartWithWindows` |
| History rows and the day headings | `DnsConfigurationChangeDescriber.DescribeForList`, `HomeDescriber.DescribeDayHeading` |
| Tray tooltip and the first item of the tray menu | `DnsProtectionDescriber.DescribeForTooltip`, `DescribeStateLine` |
| Which action item the tray menu holds, its label and the tooltips of the menu's items | `NotificationAreaMenu` |
| Where the window goes when opened from the tray icon | `NotificationAreaWindowPlacement` |
| Notifications | `ProtectionNotificationPolicy` |

Rules the window keeps:

- **Focus never lands on a button that changes DNS.** Home takes focus on `Check again`, a
  page on Back.
- **`Secure my DNS` is on Home only when it would change the state**, and is the accent action
  only when no sign of an organization or a VPN was found. No other button on Home
  changes DNS, except `Use Windows Defaults` without Internet access when servers are set
  by hand.
- **There is no Exit in the window.** The notification-area menu is the one way to exit.
- **A change shows its progress and its result on Home**, next to the state Windows
  reports. The progress stands in the place of `Secure my DNS`; the result is a card, or one line after a kept change. No result is drawn as a success.
- **The state is always in words.** The mark, its color, and the style of Home's line
  repeat it. A screen reader gets the line as one sentence. The marks are images written by `build/New-StateIcons.ps1`, painted in a
  theme brush; in a contrast theme they take the text color.
- **Links are underlined**, because their color follows the Windows accent color.
- **Home's action is centered under the path in Home's card**, with its reason in one line
  above the button (`MainWindow.ShowHomeActions`).
- **A focus rectangle is drawn only when the keyboard is in use** (`MainWindow.MoveFocusTo`).
- **Home is one column that scrolls when it does not fit**, with large text or a small
  window. Nothing is drawn over anything.

`preferences.json` holds seven values that only decide what is shown, offered or notified:
`ShowNotifications`, `HasSeenIntroduction`, `HasOfferedStartWithWindows`,
`HasSaidAppKeepsRunning`, `KeptChange`, `IsKeptChangeNoteStarted` and, only while a change waits for its check, `ChangeAwaitingItsCheck`. The elevated helper does not read it. Preview builds 0.1.1077.0 to
0.1.1082.0 also kept `HasPreviousSettingsToRestore`, and builds up to 0.1.1090.0 kept
`KeepDnsSettingsBetweenRuns` and `LastAppliedProfileId`; a file that holds any of them is
still read, and the values are dropped the next time the file is saved.

### A tunnel drawn as encrypted (request 16)

Home's strip draws a VPN's stretch in the color of an encrypted stretch in one case
only: Windows reports that the adapter's device is run by WireGuard's own kernel driver.

- **What is read.** `WireGuardDriverReader` (Windows layer) asks the configuration
  manager (`CM_Locate_DevNodeW`, `CM_Get_DevNode_PropertyW`) for the driver service of
  the device `SWD\WireGuard\{adapter GUID}`, and accepts only the service `WireGuard`.
  Read-only and unelevated. On the development PC (2026-12-10) the WireGuard tunnel's
  device is exactly that, with `wireguard.sys` as its driver.
- **Without administrator rights: established.** Build 0.1.1124.0, started from the
  Start menu and running with a limited token (not elevated; checked with
  `GetTokenInformation`, `TokenElevation` 0, elevation type "limited"), read the
  driver of the connected WireGuard tunnel and drew its line as encrypted. If Windows
  ever refuses the reading, or the device is not found, the answer is "no": the line
  and pill are neutral and the sentence is "DNS Guardian cannot see inside this VPN."
  The app never claims encryption it could not read.
- **Why that driver.** WireGuard's transport packets are always sealed with
  ChaCha20-Poly1305, and the protocol has no message for unencrypted data
  (https://www.wireguard.com/protocol/, read 2026-12-10). WireGuardNT is "an
  implementation of WireGuard, for the NT Kernel" (https://git.zx2c4.com/wireguard-nt/about/).
- **What is not accepted.** The driver's publisher is not the test. Wintun
  (`wintun.sys`, service `wintun`) is published by the same "WireGuard LLC" and is "a
  very simple and minimal TUN driver" that "provides userspace programs with a simple
  network adapter for reading and writing packets" (https://www.wintun.net/): whether
  anything is encrypted is up to the program behind it. The Tailscale tunnel on the
  development PC is a Wintun adapter and stays neutral. No product or adapter name is
  matched.
- **What follows from it.** A color and a sentence on Home. The row still ends in the
  neutral DNS plate, because nothing is known of what happens beyond the tunnel, and
  the state, the notifications and every DNS change are untouched by it.

### Screenshots of states the PC is not in

A developer's own build can show Home in a state the PC is not in, so that screens can be
captured without changing DNS on that PC. The code is in `ScreenshotStates.cs` and is
compiled only when the build is run with the environment variable
`DNSGUARDIAN_SCREENSHOT_STATES=true`. CI never sets it, so no package given to anyone
contains it. In such a build, a file `screenshot-state.txt` in the app's data folder names
the state; the observation is rewritten before it is shown, and is then never compared,
recorded or notified about. Nothing in it reads or changes Windows.

`build/New-ScreenshotPictures.ps1` takes pictures from such a build: it registers the
unpacked package for the current user under a name of the checkout's own, writes the state
file for each scene, pictures only the copy's window, puts the Text size and contrast theme
back and removes the copy. Registering a folder leaves it owned by SYSTEM, so the script
grants itself access to the files inside, deletes them and then the empty folder, which
needs no administrator (measured on Windows 11, build 26320).

Three guards (owner decision 90):

- While anything is simulated, the title bar says "Simulated" where it otherwise says
  "Preview", and the About page of such a build carries a warning in the first line of
  its `Build` card.
- CI refuses it twice: the app project fails to compile when the variable is set in CI,
  and `build/New-TestPackage.ps1` looks inside the package it built and fails when
  `ScreenshotStates` is in it, however it got there.
- Outside CI, `build/New-TestPackage.ps1` refuses a package that contains it unless the
  build number is below 1000. CI builds start at 1001, so a CI package always installs
  over a screenshot build.
