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

## APIs validated in Milestone 0

| Purpose | API | Needs elevation |
|---|---|---|
| Connectivity level | `Windows.Networking.Connectivity.NetworkInformation` | No |
| Connectivity change | `NetworkInformation.NetworkStatusChanged` | No |
| Adapter list and effective DNS servers | `System.Net.NetworkInformation.NetworkInterface` | No |
| Manual/automatic source, DoH settings | `GetInterfaceDnsSettings` with `DNS_INTERFACE_SETTINGS3` | No |
| DNS change hint | `RegNotifyChangeKeyValue` on the Tcpip, Tcpip6, and Dnscache interface keys | No |
| Writing DNS and DoH (planned, M5) | `SetInterfaceDnsSettings` | Yes (documentation is silent; to be confirmed in M5) |

Rules that follow from the findings:

- Read and write DoH only through the documented API. The registry is watched for change
  hints and never parsed or written.
- Windows has no API that reports the transport actually used for a query. DNS Guardian
  verifies configuration. Encryption is only guaranteed when plaintext fallback is not allowed.
- DNS over TLS has no documented per-adapter API and is out of scope for V1.

Details and sources: `docs/feasibility-report.md`.
