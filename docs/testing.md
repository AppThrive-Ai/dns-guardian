# Testing Strategy

## State tests

- Windows InternetAccess + verified secure DNS => DNS Secured
- Windows InternetAccess + insecure DNS => DNS Not Secured
- Windows InternetAccess + inconclusive security verification => DNS Not Secured
- Windows non-Internet connectivity => No Internet regardless of stored provider preference

## Safe change transaction tests

- No baseline Internet => no automatic DNS mutation
- Baseline Internet + successful switch + verified DNS => commit
- Baseline Internet + connection lost after switch => rollback
- Rollback => observe Windows connectivity again
- Failed/unverified rollback => high-severity result
- UAC rejection => no mutation and no false success

## Environment tests

Ethernet, Wi-Fi, both active, network switching, sleep/resume, DHCP/static DNS, IPv4-only, dual stack, nonworking IPv6, VPN transitions, Hyper-V, WSL, captive portals, DoH unavailable, fallback allowed/forbidden, reboot, upgrade, uninstall, domain join, Entra-managed state, and policy-managed networking where environments are available.

## Native connectivity rule

Tests should mock/adapt the Windows connectivity abstraction for unit tests. Production code must not introduce a separate general-purpose Internet connectivity probe to make tests easier.

## Captive portal tests

- Newly joined Wi-Fi + Windows constrained connectivity => No Internet
- Constrained connectivity => no automatic secure-DNS enforcement
- Explicit temporary network-DNS action => snapshot/mutation/verification rules still apply
- Portal completion + Windows InternetAccess => debounced DNS-security reevaluation
- Portal completion + insecure/network DNS => DNS Not Secured, single meaningful notification
- Portal completion => no silent reapplication of Quad9
- Repeated network events during portal flow => debounced, no notification storm

## Network-change event tests

- Network event + unchanged secure state => UI remains DNS Secured, no notification
- Network event + secure to insecure => DNS Not Secured, one notification
- Network event + insecure to secure => DNS Secured, optional single recovery notification
- Network event + Internet lost => No Internet, no false DNS-security alarm
- No Internet + portal completion + InternetAccess => DNS reevaluation occurs
- Event burst => one debounced evaluation rather than repeated evaluations/alerts
- Network event alone => no DNS mutation

## DNS drift and attribution tests

- Observed DNS changes from secured to insecure => DNS Not Secured + one notification
- Observed DNS changes but still satisfies policy => state remains DNS Secured, no unnecessary alert
- DNS Guardian transaction => attribution confirmed as DNS Guardian
- External change with no reliable attribution evidence => Source unknown
- Concurrent VPN/process activity without direct evidence => never claim specific-process attribution
- External drift => no automatic revert solely because drift occurred
- Local configuration history => records old/new resolver and encryption metadata without query/domain data
- Repeated observation of same configuration => no duplicate change-history event

## How the automated tests are organized

- `tests/DnsGuardian.Core.Tests` - OS-independent rules: connectivity interpretation, helper
  request validation, message format.
- `tests/DnsGuardian.Windows.Tests` - runs against the real Windows network stack of the
  machine: connectivity read, adapter and DoH discovery, change notification, and the
  elevated helper's request handling over a real named pipe.

The Windows tests are read-only. No automated test changes DNS, shows a UAC prompt, or needs
administrator rights. The change-notification test uses a private per-user registry key, not
network configuration.

What automated tests cannot cover is listed under "Not tested" in
`docs/feasibility-report.md` and in `docs/owner-acceptance-testing.md`.

## Milestone 1 tests (read-only observation)

New tests in `tests/DnsGuardian.Core.Tests`. They run on any machine and never touch the
real network.

- `AdapterPolicyTests` - only an active hardware Wi-Fi or Ethernet adapter is a management
  candidate. A disconnected one is not. Loopback, tunnel, point-to-point, Bluetooth, mobile
  broadband, and software adapters are left alone even when active. An adapter Windows could
  not describe is left alone. A display name alone never makes an adapter a candidate.
- `ObservationDebouncerTests` - a burst of signals produces one callback after the signals
  stop; separate bursts each produce one; signals that never stop cannot postpone the
  callback beyond the maximum delay; nothing happens without a signal or after disposal.
  These tests use a controllable fake clock (`FakeTimeProvider`), so they test 2-second and
  10-second timing without waiting.
- `DnsObservationMonitorTests` - connectivity is read before DNS configuration; a burst of
  change signals causes one observation; a change signal only causes reads; each DNS server
  is paired with its configured encryption; an active virtual adapter with its own DNS is
  reported as a VPN indication. Test doubles stand in for Windows: one fake object plays the
  connectivity monitor, the adapter reader, and the change notifier, and records the order
  of calls.
- `DnsObservationDescriberTests` - the wording rules. Connectivity is described as Windows
  reports it. A constrained network is not called a captive portal. The text never claims
  that queries are encrypted. The VPN indication is worded as a possibility. The diagnostics
  list names every adapter with the reason for its treatment.

`tests/DnsGuardian.Windows.Tests/NetworkAdapterDnsReaderTests.cs` reads the real adapters of
the machine running the tests. Each adapter it returns now also carries the hardware facts
read with `GetIfEntry2`. Its tests confirm that Windows reports those facts, that the
loopback adapter is never treated as one of your connections, and that the interface type
numbers Windows uses map to the kinds DNS Guardian distinguishes.

What these tests cannot cover:

- **Other PCs' adapters.** The Windows tests see only the adapters of the machine they run
  on. Adapter classification has been verified on one PC only. CI machines have no Wi-Fi and
  usually no VPN.
- **Real change signals from the network.** No automated test changes a DNS server,
  disconnects a network, or connects a VPN, because the tests are read-only. Whether the
  page updates by itself after such a change is an owner check.
- **The window and the tray.** There are no automated UI tests. What the page shows, the
  tray tooltip, `Verify now`, and start with Windows are owner checks.
- **Proof that nothing changes DNS.** The tests show that the monitor only calls read
  methods on its test doubles. That the installed app leaves DNS untouched is also confirmed
  by the owner comparing with Windows Settings.
- **Things Milestone 1 did not have.** (Notifications and the change history were added in Milestone 6; see "Milestone 6 tests".) The secured/not-secured verdict (Milestone 2),
  notifications (Milestone 6), corporate or managed-DNS indication (added in Milestone 7), and DNS
  drift history are not built, so the state, notification, and drift tests listed earlier in
  this document do not exist yet.

The owner checks are in `docs/owner-acceptance-testing.md`, section "Milestone 1 read-only
build".

## Milestone 2 tests (state evaluation)

`DnsProtectionEvaluatorTests` covers all four states, every finding, IPv4 and IPv6, the
Windows placeholder addresses, VPN and other unmanaged adapters, the computer-wide policy,
provider naming, and the invariants: the state is Secured exactly when there are no
findings, and nothing inconclusive is ever Secured or Partly Secured.
`DnsProtectionDescriberTests` covers the wording, including that the app does not speak of
policies and never calls an unrecognized provider unsafe.
`WindowsSystemDnsPolicyReaderTests` covers how the policy value is interpreted and reads the
real value on the test machine.

Not covered by automated tests: the window and tray icon themselves, and a PC that really
is configured for encrypted DNS (the owner checklist covers that by hand).

## Milestone 3 tests (Explain my DNS)

`DnsExplainerTests` covers that the explanation is deterministic, each of the four states,
the suggestions for every kind of finding, how the provider or router is described, which
addresses count as local-network, the technical details, and wording guards (nothing
alarmist, no claim that anything is changed automatically, no unrecognized provider called
unsafe).

Not covered by automated tests: the button and panel in the window.

## Milestone 4 tests (provider profiles)

`DnsProfileTests` covers the built-in Quad9 profile and that a user-added provider is named
by the evaluator. `DnsProfileValidatorTests` covers what is accepted and every rejection
(names, addresses of each unusable kind, addresses and names that belong to a known
provider, DNS-over-HTTPS addresses that are not https, identifiers). `UserDnsProfileStoreTests`
covers saving and loading, and that a damaged or hand-edited file is refused or filtered
without the app failing.

Not covered by automated tests: the DNS providers section of the window.

## Milestone 5 tests (transactional DNS change)

**Core tests** (no Windows calls):

- The settings model: what is written for Quad9 (explicit DNS-over-HTTPS address, no
  unencrypted fallback), when two sets of settings count as the same, and every reason
  settings are refused before a write.
- The snapshot: it survives saving and loading unchanged, and a file that is damaged,
  hand-edited, oversized, or carries anything unexpected is refused as a whole.
- The helper protocol: only `quad9-secure` is accepted as a built-in profile, and a request
  with any unknown member is rejected. For `ApplyUserAddedDnsProfile`
  (`ElevatedHelperRequestValidatorTests`): the provider's details are required, are checked
  with the same rules as when typed, cannot use the name or an address of a known provider,
  and are refused on every other operation.
- `DnsChangeCoordinator`, with a simulated helper and simulated Windows connectivity:
  nothing starts without Internet access; a provider the user added is sent with its
  details, and one whose details are not valid causes no prompt; an unconfirmed provider
  is reported as nothing changed; a change is not kept
  before 8 seconds; it is rolled back at 30 seconds without Internet access; `Use automatic
  DNS` works without Internet access; and no outcome other than success is ever worded as
  success.

- `AppPreferencesStoreTests`: preferences survive saving and loading, and a missing,
  damaged or hand-edited file gives the defaults, which offer nothing.
- `BetweenRunsDnsOfferTests`: nothing is offered while the user keeps settings between
  runs; the last provider is offered at start only with Internet access and only when it
  is not already in use; automatic DNS is offered on exit only when that provider is in use.

**Helper tests** (against a simulated system, `FakePrivilegedDnsEnvironment`; no real
setting is touched):

- Only active hardware Wi-Fi and Ethernet adapters are written.
- Nothing is written unless the snapshot was saved first.
- A write that fails, or is accepted but does not read back, puts back every adapter
  touched so far.
- Keep, roll back, and restore, including failures of the rollback itself.
- A provider the user added (`PrivilegedDnsChangerUserProfileTests`, and runs over the real pipe in `ElevatedHelperSessionDnsChangeTests`):
  nothing is written when the administrator answers No, when the list of confirmed
  providers cannot be trusted, or when the confirmation cannot be saved; a confirmed
  provider is not asked about again; the same name with different servers is asked about
  again.
- `AdministratorOnlyApprovedProviderFileTests`: the list of confirmed providers is refused
  in a folder an ordinary user can write to.
- The pipe exchange: keep, roll back, and every way a decision can be missing or wrong (the
  app closing its end, garbage, an unexpected message), each of which ends in a rollback.
- A helper that is not elevated, not compiled to native code, or not in a protected folder
  refuses every DNS-changing operation.
- The folder-protection rule, the snapshot file refusing a folder an ordinary user can
  write to, and the pipe's access rules.

**Real-write tests** (`RealAdapterDnsChangeTests`): these are the only tests
that change DNS settings. They set a real adapter's servers through Windows, read them
back, and put the original settings back. One case uses a DNS-over-HTTPS address Windows
has no entry of its own for, as a provider the user added does. They run only when the environment variable
`DNSGUARDIAN_RUN_DNS_CHANGE_TESTS` is `1`, which only the CI workflow sets, on a throwaway
virtual machine. Everywhere else, including a developer's PC, they are reported as skipped.

Not covered by automated tests, and so part of the owner checklist:

- The real elevation prompt and the installed native helper.
- A change on a real Windows 11 PC with Wi-Fi.
- Windows actually losing Internet access after a change, and the automatic rollback that
  follows.
- The helper's 60-second wait running out for real.
- Windows Administrator Protection, and a standard user elevating with another
  administrator's credentials. Not tested anywhere yet.
- The helper's confirmation window for a provider the user added. Tests replace it with a
  fixed answer; its text is not shown by any test.
- The question on exit and the offer at start, which are in the window.
- The `Change DNS` section of the window.

## Milestone 6 tests (monitoring, change history, notifications)

All of the logic is in `DnsGuardian.Core` and is tested there, with no Windows calls.

- `DnsConfigurationDriftDetectorTests`: a change of servers, of an encryption setting, of
  a DNS-over-HTTPS address, or of the fallback setting is found and recorded with what was
  there before; the first observation ever reports nothing; a disconnected adapter, a
  reconnection with the same settings, a renamed connection, the Windows placeholder
  addresses and an unreported source are not changes; a change is recorded without
  Internet access too; no more than 32 adapters are remembered. Attribution: DNS Guardian
  only for its own change on an adapter it changes; the network only when the network
  supplied the servers before and after; unknown otherwise.
- `ProtectionNotificationPolicyTests`: every material change of state is announced; an
  unchanged state, the first evaluation ever, and loss of Internet access are not; a
  different provider is announced only when DNS settings actually changed and DNS Guardian
  did not change them; every title and message fits what Windows shows.
- `DnsProtectionWatchTests`, over sequences of observations: one notification per change
  and none for repeats; losing and regaining the connection with protection intact is
  quiet; the hotel Wi-Fi sequence announces once that protection did not come back; DNS
  Guardian's own change is recorded as its own and not announced, including when the user
  turns protection off; roaming between networks is recorded and not announced; a change
  made while the app was not running is found at the next start; the history keeps only
  the 100 most recent changes.
- `DnsMonitoringStateStoreTests`: the file survives saving and loading; a missing, damaged,
  hand-edited or oversized file is not used at all; the file holds configuration only.
- `DnsConfigurationChangeDescriberTests`: the wording of a history entry, and that no
  program is blamed when DNS Guardian did not make the change.
- `DnsObservationMonitorTests` (added case): a request to observe after settling causes
  one observation with its trigger, and only reads.
- `AppPreferencesStoreTests` (added cases): notifications are on by default, turning them
  off is remembered, and a preferences file written before the setting existed is still read.

None of these can change DNS: the watch takes observations and returns what to remember
and show. That is the automated evidence that a noticed change never leads to a repair.

Not covered by automated tests, and so part of the owner checklist:

- The notification itself: that Windows shows it, how it looks, and that Do Not Disturb
  applies to it.
- Selecting a notification, which should open the window.
- A real change of DNS settings made outside DNS Guardian being noticed within seconds.
- Waking from sleep leading to a fresh check.
- The `Recent DNS changes` list, `Clear this list`, and the notification setting in the window.
- That an observation made while DNS Guardian's own change is running is not compared.
  That rule is in the window's code, not in the tested core.

The owner checks are in `docs/owner-acceptance-testing.md`, section "Milestone 6 monitoring
build".

## Milestone 7 tests (organization and VPN safety)

- `OrganizationManagementAssessorTests` (Core): a personal PC without a VPN shows no
  indication and gets no warning; each sign that an organization runs the PC or its DNS,
  and any DNS over HTTPS policy, makes it likely; a sign personal PCs also show is only
  ever a possibility, and all of them together still are; an active VPN is a possibility
  and the warning never calls it unsafe; signals Windows could not report count for
  nothing; the warning explains the risk, lists what was found and says how to go back;
  the wording says "appears" and "may", never that an organization does manage DNS; every
  sign has its own description. Two tests carry the scenario names of PRD section 31:
  `CorporateDnsConfiguration_IsNotAutomaticallyReplaced` and
  `VpnManagedAdapter_IsNotAutomaticallyModified`.
- `WindowsManagedEnvironmentReaderTests` (Windows): a domain is joined and a workgroup is
  not; a status Windows could not determine is unknown; a joined device and an added work
  account are told apart; reading the signals on the test machine succeeds without
  elevation and gives defined values.

Not tested automatically, and checked by hand or not at all so far:

- a PC that is really domain-joined, Entra-joined, or enrolled in Intune; the reader has
  only run on PCs that are none of these;
- policy-set name-resolution rules and policy-set DNS servers on a real PC;
- the warning dialog itself, its default button, and that `Cancel` changes nothing; this
  logic is in the window (`ConfirmChangeDespiteOrganizationOrVpnAsync`);
- that the signals are read again immediately before a provider is set.

## Milestone 8 and 9 tests (well-known providers, security review)

- `DnsProfileValidatorTests`: a well-known provider can be added only as itself; names are limited to plain English letters, digits and a few marks; a name containing a well-known provider's name needs that provider's own DNS over HTTPS domain; lookalike addresses are refused.
- `ElevatedHelperRequestValidatorTests`: one test lists the profiles applied without a confirmation window (the two Quad9 services) and fails if that list grows; one lists every helper operation and fails when an operation is added without the tables above it being extended.
- `PrivilegedDnsChangerUserProfileTests`: forgetting confirmed providers empties the list, writes no DNS setting, and makes the helper ask again; it fails without change when the list cannot be saved safely.

Not covered by automated tests: the helper's confirmation window itself (OK and Cancel, the Y key), every accessibility behavior (announcements, focus, scaling, contrast), the dialogs, and the tray menu. These are in `docs/owner-acceptance-testing.md`, "Milestone 9".
