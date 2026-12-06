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
