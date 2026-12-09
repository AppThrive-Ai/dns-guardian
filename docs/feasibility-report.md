# Milestone 0 - Platform Feasibility Report

**Date:** 2026-12-05
**Branch:** `milestone/0-platform-feasibility`
**Scope:** PRD section 39, M0. Nothing in this milestone changes DNS.

## Summary

The PRD's architecture is technically feasible on the chosen stack. Every capability M0 asked
about was built as running code and exercised, with two exceptions that need a person at the
keyboard (approving a UAC prompt, and looking at the tray icon). The owner has since done
both on the installed test package, and they work.

One finding needed an owner decision, which has been made (option 1 below):

> Microsoft's MSIX guidance says Store apps that "require elevation for any part of their
> functionality won't be accepted", while Microsoft's own Store-distributed Windows Terminal
> elevates on demand through an in-package helper, the same pattern DNS Guardian uses.
> See [Open decision: Microsoft Store and elevation](#open-decision-microsoft-store-and-elevation).

## Results at a glance

"Verified" means it ran on the test machine and the result was observed. "Documented" means
Microsoft documentation says so but it was not exercised here.

| Capability | Result | How it was checked |
|---|---|---|
| .NET 11 + WinUI 3 + Windows App SDK build | Verified | Solution builds with zero warnings (warnings are errors) |
| MSIX packaging | Verified | Signed `.msix` produced by `build/New-TestPackage.ps1` |
| Install, launch, uninstall | Verified | Installed the signed package, launched from the Start menu entry, uninstalled, checked for leftovers |
| App runs unelevated with package identity | Verified | App reports its package name and "running without administrator rights" |
| Tray lifecycle: close hides to tray, process stays | Verified | Closed the window; process still running |
| Tray icon and menu visible and usable | Verified by owner | Left click, right click and double-click behave as designed on the installed package |
| Single instance | Verified | Second launch reused the same process and showed the window |
| Start with Windows (opt-in) | Verified (toggle) | Windows reported Disabled, then Enabled, then Disabled. Launch at sign-in itself not yet observed |
| Native connectivity state | Verified | Windows reported `InternetAccess`; all four levels are mapped and tested |
| Read-only DNS discovery, unelevated | Verified | 36 tests passed in a medium-integrity process |
| DoH configuration discovery, unelevated | Verified | An adapter with a Quad9 DoH setting was read correctly |
| DNS change notification without polling | Verified by owner | The signal fired for a DNS edit made in Windows Settings |
| Elevated helper: protocol, validation, caller check | Verified in-process | Real named pipe, inside the test process |
| Elevated helper started with UAC from the installed package | Verified by owner | Owner approved the prompt and the helper responded. Declining the prompt was not reported |
| Writing DNS and DoH settings | Documented | Deliberately not run. Planned for M5 |
| Process attribution of DNS changes | Not feasible within constraints | See below |

## Toolchain

| Item | Version |
|---|---|
| .NET SDK | 11.0.100 (pinned in `global.json`) |
| Target framework | `net11.0-windows10.0.26100.0` |
| Windows App SDK | 2.7.0 (stable) |
| Windows SDK build tools | NuGet `Microsoft.Windows.SDK.BuildTools` 10.0.28000.3231 |
| P/Invoke generation | `Microsoft.Windows.CsWin32` 0.3.371 (build time only) |
| Tests | xunit.v3 4.0.4 on Microsoft.Testing.Platform |
| CI runner | `windows-2025` |

No Visual Studio workload or separately installed Windows SDK is needed: `makeappx` and
`signtool` come from NuGet. Microsoft's documentation does not state that Windows App SDK 2.7
supports .NET 11; the build, the packaged app, and the tests are the evidence that it works.

### Minimum Windows version

The package manifest declares Windows 11 21H2 (build 22000) as the minimum. This is the
floor the APIs allow, not a tested claim.

**Tested on exactly one machine: Windows 11 26H2, build 26320, x64.** No other release has
been tested, so no other release is claimed as supported (PRD section 7).

## Native connectivity

`WindowsConnectivityMonitor` wraps `Windows.Networking.Connectivity.NetworkInformation`:

- `GetInternetConnectionProfile()` and `GetNetworkConnectivityLevel()` give `None`,
  `LocalAccess`, `ConstrainedInternetAccess`, or `InternetAccess`. All four are preserved.
- `NetworkStatusChanged` is the change notification.
- No package capability is needed. `internetClient` applies only to sandboxed apps.
- No pings, probes, or AppThrive endpoints exist anywhere in the code.

Caveats from Microsoft's documentation that later milestones must respect:

- `ConstrainedInternetAccess` is "possibly due to a captive portal", not proof of one. The UI
  should say the network "may require sign-in", never that a portal was detected.
- The reported status is "only a hint". This reinforces the PRD rule that connectivity alone
  never means `DNS Secured`.
- `INetworkListManager` exposes an explicit captive-portal flag (`NLM_INTERNET_CONNECTIVITY_WEBHIJACK`).
  It is native Windows state, not a second detector, and is a candidate for better captive
  wording in M6. Not built in M0.
- An unrecognized future level is mapped to `None`, so it can never count as Internet access.

Debouncing is not implemented yet. It belongs to M1/M6.

## Read-only DNS and DoH discovery

- Adapters: `System.Net.NetworkInformation.NetworkInterface` (wraps `GetAdaptersAddresses`).
  The interface GUID is the stable identity.
- Manual-versus-automatic source and DoH: `GetInterfaceDnsSettings` with
  `DNS_INTERFACE_SETTINGS3`, the same supported API Windows Settings uses. IPv4 and IPv6 are
  separate calls.
- Per-server DoH properties give the template, whether Windows uses its own known-server
  template, and whether fallback to plaintext is allowed.

Observed on the test machine: physical Ethernet, Tailscale, Hyper-V, loopback, and about 20
hidden adapters. Many hidden adapters return no settings; they are reported as `Unknown`, not
guessed. This confirms the adapter policy in PRD section 15 is necessary.

Findings that shape later milestones:

- **There is no API that reports whether DNS is actually encrypted on the wire.** Microsoft's
  own verification advice is a packet capture. DNS Guardian can verify *configuration* only.
  The one configuration that guarantees encryption is DoH with plaintext fallback not
  allowed, because Windows then fails rather than downgrades. This fits the PRD's
  "Encryption Required" policy and its "Configured is not Verified" rule, and it constrains
  what `DNS Secured` may honestly mean. M2 must define "verified" in these terms.
- Group Policy can override local DoH settings (`DoHPolicy` under
  `HKLM\Software\Policies\Microsoft\Windows NT\DNSClient`). M7 must read it; a "Prohibit DoH"
  policy makes a local DoH setting ineffective.
- DNS over TLS has no documented per-adapter API. V1 scope is DoH.
- The registry locations of DoH settings are undocumented. DNS Guardian reads and (later)
  writes DoH only through the documented API, never the registry.
- Quad9's addresses are already in Windows' built-in known-server list, so applying Quad9
  does not require touching the system-wide list.

## DNS configuration change detection

No documented Windows notification is specified to fire when only an adapter's DNS servers or
DoH settings change. Microsoft support staff have confirmed that the IP Helper notifications
(`NotifyIpInterfaceChange` and relatives) do not fire for a DNS-only edit.

The approach built in M0 (`WindowsDnsConfigurationChangeNotifier`):

- `RegNotifyChangeKeyValue` on the three registry keys where Windows persists per-adapter
  DNS configuration. Read-only, unelevated, event-driven.
- The notification is only a *hint to re-read*. The truth always comes from
  `GetInterfaceDnsSettings`, and drift is decided by comparing with the last observation.
  The registry is never parsed.

Remaining risk: the registry layout is an implementation detail, not a contract. If a future
Windows build moves it, the hint stops arriving. Mitigation for M6: also re-read on every
network-status change and when the window opens. Those are local reads, not connectivity
probes.

Still to observe on a real machine: that the hint fires for edits made through Windows
Settings, `netsh`, PowerShell, DHCP renewal, and VPN connect. The diagnostics page shows a
live counter for this.

## Process attribution

**Conclusion: reliable process attribution is not available within the product's constraints.
V1 should ship attribution as `DNS Guardian`, `System/network context`, or `Unknown`.**
This is the outcome the PRD anticipated, so it is not an escalation.

| Mechanism | Why it is ruled out |
|---|---|
| Registry auditing (SACL + Security event 4657) | Needs a persistent machine-wide audit-policy change, administrator rights to read, and is hard to remove cleanly |
| ETW kernel registry tracing | Needs an always-running elevated collector, which is a persistent service by another name |
| Sysmon | Separate product with a kernel driver |
| DNS Client event log | No documented event identifies the process that changed configuration |

Even where these work, they usually name a broker (`svchost`, `netsh`, the Settings helper),
not the program that asked for the change. Displaying that would be technically true and
misleading. `DNS Guardian` attribution is exact, because the app knows its own transactions.

## Privilege model and elevation

Built as specified in PRD section 18:

- The app never runs elevated and warns on its diagnostics page if it does.
- Installing needs no elevation (Store) and triggers no UAC prompt.
- UAC appears only when the user starts a DNS change. The app starts
  `DnsGuardian.ElevatedHelper.exe` with the `runas` verb, sends one request over a one-time
  named pipe, reads one response, and the helper exits.
- `allowElevation` is **not** declared. Nothing auto-elevates.

Properties of the helper channel. Request validation and the helper's refusals are covered
by tests; the launcher's pipe access rules and peer check are not yet (see the security
review below):

- Operations are a closed enumeration. There is no command, script, path, or registry input.
  M0 has one operation, `ReportHelperStatus`, which changes nothing.
- Requests with unknown members, unknown operations, a wrong protocol version, or an
  out-of-range length are rejected.
- The helper checks that its caller is the `DnsGuardian.App.exe` installed next to it. This
  deters casual misuse only; it is not a boundary against a program running as the same user
  approves the familiar prompt.
- The app accepts a connection only from the process it just started.
- The helper connects with anonymous impersonation level, so the unelevated side can never
  borrow its administrator identity.
- The helper refuses to act if it finds itself not elevated.

### Security review

An independent review of the helper channel was done at the end of M0. Nothing is
exploitable in this build, because the helper's only operation changes nothing. Two findings
must be resolved before the helper can change DNS, and are recorded as release gates in
`docs/security-model.md`:

- **The caller check is not a security boundary.** Code running as the same user can inject
  into the genuine app or falsify the path the helper reads. The helper must therefore treat
  every request as hostile: profiles by identifier from a table compiled into the helper,
  and rollback snapshots captured and kept by the helper itself, never supplied by the app.
  This corrects the earlier plan to send snapshots over the pipe.
- **A .NET helper can load code named by per-user environment variables**, a known way to
  turn an approved elevation prompt into someone else's code running as administrator. The
  helper must be compiled ahead of time (Native AOT) before M5. Not yet verified at runtime.

Fixed during M0 as a result of the review: enumeration values written as numbers, duplicate
members, missing members and nulls are now rejected; a lost registry notification no longer
ends the app and is reported; a malformed server list is reported as unknown instead of
attaching DoH settings to the wrong server; a property that does not enable DoH is no longer
reported as DoH; another program connecting to the pipe first no longer blocks the helper;
fork pull requests no longer produce an installable package; the install script elevates
only the certificate step.

### Lessons taken from the Kilter project

- **Administrator Protection.** With this Windows 11 feature on, `runas` starts the helper as
  a separate system-managed administrator account with its own profile. The helper therefore
  must never read the user's profile or per-user app data. Rollback snapshots in M5 are
  kept by the helper in a machine location only administrators can write. The pipe grants access to the
  Administrators group for this reason. **Not tested here: the feature is off on the test
  machine.** The caller check (reading another account's process path) is the part most
  likely to need adjustment; the helper's exit code is reported so a failure is diagnosable.
- **Tray menu.** Dedicated hidden top-level owner window, foreground claimed at click time,
  then `TrackPopupMenuEx` and `WM_NULL`. In the feasibility build a left or right click
  opened the menu and a double-click opened the app. Since 2026-12-09 a left click opens
  the window at once and only a right click shows the menu (docs/ux-brief.md, section 6,
  decision 38).
- **Signing.** For real releases, sign our own executables before packing, not only the
  package, or Defender reputation starts from zero for every build.

## Packaging, install, uninstall

- Single-project MSIX. Only `runFullTrust` is declared.
- The app is self-contained (the Store supplies no .NET runtime). The helper shares the
  app's runtime folder. Trimming is off so the helper's runtime code cannot be trimmed away.
  Package size is about 80 MB; reducing it is future work.
- Test packages are signed by a certificate that is created, used, and destroyed inside the
  build script. The private key is never exported, committed, or stored as a secret.
- Uninstall left nothing behind in Milestone 0 (since Milestone 5 the folder `C:\ProgramData\AppThrive DNS Guardian` with the saved previous settings remains; see `docs/privacy.md`): package, process, app data, certificate, and startup entry
  were all gone.

**MSIX cannot run code at uninstall.** DNS settings DNS Guardian applies will remain after
the app is removed. They keep working, so networking is not broken, but the PRD's exit
criterion 13 ("without leaving unexplained broken networking") and Store policy 10.2.7
(clean uninstall) mean this must be explained. Plan for M5/M9:

- State in the app, at the moment of applying a profile, that the setting stays until
  restored.
- Keep "Restore previous settings" and "Use automatic DNS" prominent.
- Document manual recovery through Windows Settings.

Default MSIX data virtualization is kept, so app data is removed on uninstall. Written
before Milestone 5: "rollback snapshots do not survive an uninstall". As built, the saved
previous settings are kept by the elevated helper under the computer-wide program data
folder, outside the package's data, and stay after uninstall (`docs/privacy.md`).

## Open decision: Microsoft Store and elevation

This matches escalation condition 2 in `AUTONOMOUS-DEVELOPMENT.md`.

**The blocking fact.** Microsoft's "Prepare to package a desktop application" page states:
"If you plan on publishing your app to the Microsoft Store, apps that require elevation for
any part of their functionality won't be accepted into the Store."

**Evidence that it may not apply to this design.**

- Store Policies 7.20 contain no rule about elevation or UAC.
- Windows Terminal is a Store MSIX app. It declares no `allowElevation` and starts elevated
  windows on demand through an in-package helper using `ShellExecute`, the same pattern.
- DNS Guardian is fully useful unelevated: observing, explaining, and monitoring need no
  elevation. Only the optional "change my DNS" actions do.
- Policy 10.2.8 requires supported APIs and user consent to change Windows settings. The
  design satisfies both.

**Impact.** Unknown until Microsoft answers or a submission is certified. Engineering through
M4 is unaffected. M5 builds the same helper regardless of the answer.

**Options.**

1. **Keep the design; ask Microsoft before submitting (recommended).** Continue as planned.
   Before M9, send a pre-submission question describing on-demand elevation for a
   user-requested settings change. Costs nothing now and preserves every PRD goal.
2. **Store edition observes only; changing DNS hands off to Windows Settings.** The Store
   build would deep-link to the Windows DNS settings page and then verify the result. Safe
   for certification, but removes transactional switching and automatic rollback from the
   Store edition, which is a PRD change.
3. **Ship MSIX outside the Store first** (GitHub with `.appinstaller` updates), and treat the
   Store as a later goal. Unblocks release if Microsoft says no, at the cost of the Store's
   reach and trust.

**Decision (owner, 2026-12-05): option 1.** Work continues on the current architecture, and
the Store question is raised with Microsoft before release hardening (M9).

## Not tested

- Any Windows release other than 26H2 build 26320. ARM64.
- Wi-Fi of any kind, captive portals, VPN connect and disconnect, sleep and resume.
- Declining the UAC prompt from the installed package.
- Administrator Protection on. Standard-user account entering another administrator's
  credentials.
- The tray icon after Explorer restarts.
- Launch at sign-in through the startup task.
- The registry change hint for edits made by `netsh`, PowerShell, DHCP renewal, and VPN connect.
- Domain-joined, Entra-joined, and policy-managed machines.
- Writing DNS or DoH settings (by design, until M5).

## Changes this milestone suggests to later milestones

None of these change PRD behavior. They are constraints on how it is implemented.

- **M2:** define "verified" as verified configuration, with plaintext fallback not allowed
  as the condition for `DNS Secured` under Encryption Required.
- **M5:** complete the release gates in `docs/security-model.md` first (Native AOT helper,
  hostile-request rules, helper-owned snapshots); the helper never reads user data. Tell the user
  that applied settings persist after uninstall.
- **M6:** re-read DNS on network-status change and window open as a backstop to the
  registry hint.
- **M7:** read the DoH Group Policy value.
- **M9:** raise the Store elevation question with Microsoft; sign inner executables.
