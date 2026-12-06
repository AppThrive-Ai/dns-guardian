# Architecture

## Principle

DNS Guardian is a Windows DNS observer/configurator, not part of the DNS traffic path.

## Components

### DnsGuardian.App
WinUI 3 UI, tray integration, lifecycle, presentation, and orchestration. Runs unelevated.

### DnsGuardian.Core
Provider profiles, three-state evaluation, explanations, adapter policy, snapshots, and safe-change transaction logic. Keep OS-independent where practical.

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
2. `DnsNotSecured` when Windows reports Internet access but DNS policy verification fails or is insufficient.
3. `DnsSecured` only when Windows reports Internet access and all required DNS-security checks pass.

Detailed diagnostic state remains orthogonal.

## No duplicate connectivity stack

DNS Guardian does not maintain a second generic Internet reachability engine. It listens to and reads native Windows connectivity state. DNS resolution and DNS-security verification remain separate checks.

## Captive portal lifecycle

Native Windows connectivity state is authoritative for recognizing constrained/no-Internet transitions. DNS Guardian does not implement a second captive-portal detection service.

On a network change: debounce, observe Windows state, update the three-state model, and reevaluate DNS security only when normal Internet access is available. Network change never authorizes automatic DNS mutation.

If a captive/guest network requires network-provided DNS, DNS Guardian favors restoring automatic DNS through an explicit safe user action rather than fighting the network. After portal completion, reevaluate and report `DNS Not Secured` if appropriate; do not silently force the preferred resolver back on.

## Network-change reevaluation pipeline

The Windows network-status event is the canonical trigger for reevaluation while the application is active. The pipeline is:

`Windows event -> debounce -> read native connectivity -> evaluate DNS security when Internet is available -> calculate three-state result -> update UI -> notify only on material state transition`

The event does not grant permission to mutate DNS. Captive portal, VPN, corporate, and guest-network safety rules still apply.

## DNS configuration observation

Maintain a last-observed DNS configuration per managed adapter and compare it with newly observed state after relevant Windows/network/DNS change signals. Drift detection is required; process attribution is opportunistic and evidence-based.

The domain model must distinguish `change detected` from `change attributed`. Unknown attribution is valid. DNS Guardian-originated mutations are confirmed through its own transaction identifiers/state rather than guessed from surrounding processes.

## Observation pipeline (Milestone 1)

Milestone 1 is the read-only build. It shows what Windows reports and gives no "secured" or
"not secured" verdict; that evaluation arrives in Milestone 2.

An *observation* is one read-only snapshot (`DnsObservation`). It holds:

- the time and the reason for the read (startup, `Verify now`, or a change signal);
- the connectivity state as Windows reports it;
- every adapter Windows reports, each with an assessment: its category, whether it is a
  management candidate, and a plain-language reason (see "Adapter classification" in
  `docs/windows-dns.md`);
- each adapter's DNS servers for IPv4 and IPv6, each paired with the encryption Windows is
  *configured* to use for that server.

The flow is:

`Windows change signal -> debounce -> read connectivity -> read adapters and DNS -> assess each adapter -> observation -> describe as text -> window and tray tooltip`

1. **Signals.** Two signals from Windows start the flow: "network status changed" and "DNS
   configuration may have changed". Neither says what changed. The first read at startup and
   the `Verify now` button skip the wait and read at once.
2. **Debounce.** Windows raises several signals in quick succession when a network changes.
   `ObservationDebouncer` waits until the signals have been quiet for 2 seconds, then asks for
   one read. A stream of signals that never stops cannot postpone the read by more than
   10 seconds after the first signal.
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
- No notifications (Milestone 6).
- No corporate or managed-DNS indication (Milestone 7).
- No DNS drift history. Each observation replaces the one before it on screen; the old and
  new configurations are not yet compared or recorded.

## State evaluation (Milestone 2)

`DnsProtectionEvaluator` (in `DnsGuardian.Core`) turns one observation into one of the three
states and a list of findings. It is a pure function: it reads an observation and a policy
and has no access to the system.

Order of decisions:

1. **Connectivity first.** If Windows does not report normal Internet access the state is
   `No Internet` and DNS is not judged at all.
2. **Computer-wide policy.** If a Windows policy forbids DNS over HTTPS, or has a value DNS
   Guardian does not recognize, a finding is raised.
3. **Each active Wi-Fi or Ethernet connection.** Every DNS server must be one of the
   policy's servers, have DNS over HTTPS configured through the policy's address, and (for
   an Encryption Required policy) not be allowed to fall back to unencrypted DNS. Windows
   may use any server on the list, so one failing server is enough.
4. **Every other active adapter with its own DNS.** A VPN or virtual adapter, a tethered
   phone, or an adapter Windows could not classify may be answering lookups. If its servers
   do not meet the policy a finding is raised, worded without blaming the VPN. If its
   settings could not be read, that is what the finding says.

The rule that keeps the result honest: **the state is `DNS Secured` only when there are no
findings.** Anything missing, unreadable or not understood raises a finding. An inconclusive
check therefore cannot come out as Secured.

What "Secured" means, precisely: Windows is *configured* to send lookups only to the
policy's servers over DNS over HTTPS with no unencrypted fallback. Windows offers no way to
observe individual lookups. This configuration is the one in which Windows fails a lookup
rather than send it unencrypted, which is why it is the condition for Secured.

Until provider profiles exist (Milestone 4) the policy is the built-in `Quad9 Secure`. A PC
that uses another encrypted DNS service is shown as `DNS Not Secured`, with the reason that
its servers are not the policy's. The text says this does not mean they are unsafe.

`DnsProtectionDescriber` produces the wording. The app shows the state as text in the
window and the tray tooltip. The tray icon differs by symbol as well as color (check mark,
exclamation mark, bar), so color is never the only signal.

Not in this milestone: notifications (M6), "Explain my DNS" (M3), choosing a provider (M4),
changing DNS (M5), organization and VPN safety signals beyond the above (M7).
