# Windows DNS Integration Notes

The implementation must favor Windows-native connectivity and DNS capabilities.

## Connectivity

`WindowsConnectivityMonitor` wraps the appropriate Windows connectivity APIs and events. It exposes Windows-reported connectivity to the rest of the application; it does not invent a second Internet-detection algorithm.

## DNS

Windows-specific code is responsible for discovering DNS servers, DoH configuration, adapter details, and applying validated configuration through the elevated helper.

Exact APIs and minimum Windows build must be validated during Milestone 0 against current Microsoft documentation and confirmed by tests.

## DNS change detection and attribution

Milestone 0 must identify the best supported Windows mechanism for observing DNS client configuration changes in addition to general network-status changes. The implementation should avoid polling where a supported event/notification mechanism is practical.

Process attribution is a separate feasibility question. Only expose a process name when the chosen Windows evidence is strong enough to support that claim. If not, expose `Unknown` or a broader system/network context. Do not introduce invasive auditing solely for attribution without explicit approval.
