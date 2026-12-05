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
