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
| What kind of adapter this is (added in Milestone 1) | `GetIfEntry2` with `MIB_IF_ROW2` | No |
| DNS change hint | `RegNotifyChangeKeyValue` on the Tcpip, Tcpip6, and Dnscache interface keys | No |
| Writing DNS and DoH (Milestone 5) | `SetInterfaceDnsSettings` with `DNS_INTERFACE_SETTINGS3` | Yes. Called only by the elevated helper |
| Which executable a process runs (helper's caller check) | `QueryFullProcessImageName` | No |

Rules that follow from the findings:

- Read and write DoH only through the documented API. The registry is watched for change
  hints and never parsed or written.
- Each write call sets the server list and the DoH properties of one address family (IPv4
  or IPv6) on one adapter, and nothing else: suffixes and registration are left untouched.
  The per-network-profile servers are written only by the Wi-Fi form described below. An empty server list means the adapter takes its servers from
  the network. Every write is read back with `GetInterfaceDnsSettings`.
- `DnsQueryRaw` (dnsapi.dll, exported from build 10.0.22621.2361) reports in its result how one
  lookup left the PC: UDP, TCP, DNS over HTTPS, DNS over TLS, or an answer made inside Windows.
  DNS Guardian uses it only for the lookup of Quad9's test name, and only to say how that one
  lookup left. There is no API that reports the transport of every lookup, so the app still
  verifies configuration. Encryption is only guaranteed when plaintext fallback is not allowed.
  Where dnsapi.dll lacks the function, the app makes the same lookup as before and leaves the sentence out.
- DNS over TLS has no documented per-adapter API and is out of scope for V1.

Details and sources: `docs/feasibility-report.md`.

## Discovery of Designated Resolvers (DDR), reported only

- Windows 11 22H2 (build 22621) added DDR (RFC 9462): Windows asks an unencrypted DNS server for
  `_dns.resolver.arpa` and uses the encrypted service it names only if the service proves it belongs
  to the server. Below build 22621 Windows has no such setting and the app says so.
- Per connection: `GetInterfaceDnsSettings` version 4, `EncryptedDnsAdapterFlags` (1 on, 2 allow
  fallback, 4 non-blocking). Computer-wide: `GetDnsSettings` version 2, `DNS_ENABLE_DDR` (0x40) in
  `SettingFlags`. Both are read without administrator rights.
- Measured on a disposable Windows 11 guest (build 26300): with the connection's DDR on and no fallback,
  lookups failed 4 of 4 at a private-address DNS server; with fallback they resolved 4 of 4; with the
  computer-wide setting off, Windows sent no lookups at all (0 of 4). Windows already upgrades 9.9.9.9 from its built-in list.
- DNS Guardian therefore does not turn DDR on. An earlier plan to switch it on under Windows defaults was
  dropped after the measurement; the elevated helper is unchanged.
- How one test lookup left, measured with `DnsQueryRaw` on the same guest: a plain server, UDP; 9.9.9.9,
  DNS over HTTPS; 9.9.9.11 with DDR and fallback, DNS over HTTPS. With port 443 to Quad9 blocked the
  request returned error 9002 and no protocol, so no sentence is shown. Not measured: other Windows builds.

## Adapter classification

Added in Milestone 1. DNS Guardian decides what kind of adapter it is looking at from facts
the network driver reports through Windows. It never decides from the adapter's display
name, because a user or any program can rename an adapter.

The facts are read with the documented IP Helper function `GetIfEntry2`, which fills in a
`MIB_IF_ROW2` record for one adapter. The adapter is looked up by its interface GUID
(`ConvertInterfaceGuidToLuid`). The read needs no administrator rights and changes nothing.
Four facts are used:

- **Interface type** (`Type`): Ethernet, Wi-Fi, mobile broadband, point-to-point, tunnel,
  loopback, or something else.
- **Hardware flag** (`HardwareInterface`): the driver says the adapter is backed by real
  hardware, not software.
- **Physical-connector flag** (`ConnectorPresent`): the driver says the adapter has a
  physical connection point, such as a socket or a radio.
- **Bluetooth medium** (`PhysicalMediumType`): the adapter communicates over Bluetooth.

Only an active hardware Wi-Fi or Ethernet adapter is a *management candidate*: one of the
connections DNS Guardian reports on the main page and would later offer to manage. Being a
candidate is not permission to change anything. Every other adapter is left alone, and the
diagnostics list states the reason.

The checks run in the order of this table. The first match wins, so a Bluetooth adapter that
presents itself as Ethernet is not treated as wired Ethernet.

| Category | How it is recognised | Candidate? |
|---|---|---|
| Unknown | Windows could not report the facts for this adapter | No. Left alone |
| Loopback | Interface type is loopback (only reaches this computer) | No. Left alone |
| VPN or tunnel | Interface type is tunnel or point-to-point (PPP), as many VPN connections use | No. Left alone; its DNS belongs to the VPN |
| Bluetooth | Physical medium is Bluetooth, whatever the interface type | No. Left alone |
| Mobile broadband | Interface type is cellular (WWAN) | No. Left alone; only Wi-Fi and Ethernet are managed |
| Virtual | The hardware flag or the physical-connector flag is off. This is how adapters created by Hyper-V, WSL, VPN clients, and virtual machine products appear, even though most call themselves Ethernet | No. Left alone |
| Ethernet | Interface type is Ethernet, hardware flag on, connector flag on | Yes when active. "Not in use" when disconnected or disabled |
| Wi-Fi | Interface type is Wi-Fi (IEEE 802.11), hardware flag on, connector flag on | Yes when active. "Not in use" when disconnected or disabled |
| Unknown | Real hardware of any other interface type | No. Left alone |

The VPN indication on the main page uses the same categories. It appears when an active
"VPN or tunnel" or "Virtual" adapter has DNS servers of its own. It is worded as a
possibility because such an adapter does not prove a VPN is in use: Hyper-V and WSL adapters
can match too.

Known limitations:

- The classification has been verified on one PC only. Other drivers may report the flags
  differently. A misclassified adapter is a defect to report, with the adapter's text from
  the diagnostics list.
- A VPN product that installs an adapter reporting itself as real hardware with a physical
  connector would be classified as Ethernet. None has been observed, but it has not been
  ruled out.
- Classification covers the kind of adapter only. Signs that an organization manages DNS
  are read separately; see "Signs of an organization or VPN" below.

## Computer-wide DNS over HTTPS policy

The Group Policy setting "Configure DNS over HTTPS (DoH) name resolution" is stored as
`DoHPolicy` under `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient`
(1 = prohibit, 2 = allow, 3 = require). It overrides per-connection settings. DNS Guardian
reads it, unelevated, on every observation. "Prohibit" makes the state `DNS Not Secured`;
an unrecognized value does too, because its effect is unknown.

Known limitation: when a connection is set to use Windows' own list of known DNS over HTTPS
servers, DNS Guardian does not see which address Windows will use. For the server of a
recognized provider it trusts that list to hold the provider's entry; an administrator can
edit the list. For any other server it does not trust the list, and the state is
`DNS Not Secured` with "could not confirm". Reading the list is planned with the provider
work in Milestone 4.

## Writing DNS settings (Milestone 5)

`InterfaceDnsSettingsWriter` is the only code that calls `SetInterfaceDnsSettings`. It is
reached only from the elevated helper, after the previous settings were saved.

Known limitations:

- **Per-network DNS on Wi-Fi.** Windows lets a DNS server be set for one Wi-Fi network (a
  network profile, `DNS_SETTING_PROFILE_NAMESERVER` and `DNS_SETTING_DOH_PROFILE`) as well as
  for the adapter, which covers every network. For a Wi-Fi adapter DNS Guardian writes
  Quad9 to the connected network's own setting and leaves the adapter setting automatic
  (empty); a wired adapter keeps the adapter setting. The reader reads both lists with one
  `GetInterfaceDnsSettings` call and judges the one Windows uses: the adapter's when it
  holds servers, otherwise the network's. The helper verifies every write by reading it
  back and rolls back on a mismatch.
- **Assumption, not yet measured on Wi-Fi.** This relies on four behaviors that the
  crew's PC, which has no Wi-Fi, could not measure: the profile write lands on the
  connected network; DNS over HTTPS with no fallback holds there; another Wi-Fi network
  uses its own servers; and the adapter setting overrides the network's when it has servers.
  `build/Measure-WifiNetworkDns.ps1` measures all four and restores the settings; it is an
  owner acceptance step (docs/owner-acceptance-testing.md). If a measurement disagrees,
  the product changes, not the measurement.
- **Restore on its own network.** A snapshot entry for a Wi-Fi adapter holds the network
  setting together with a digest of the network that was connected when it was taken (never
  its name). `Restore previous settings` writes the entry only while that network is
  connected, and only then writes both of its parts. On another network it writes nothing for
  that adapter, keeps the entry, and the app says the saved setting belongs to a different
  Wi-Fi network and to connect to that network (`RestoreWaitsForTheOtherNetwork`), naming it when
  the helper finds its saved name among the networks Windows keeps (looked up by digest, shown once, never stored); wired adapters are put back as usual. The saved
  entry is the one from the most recent change: a change on a second network replaces it.
  When Windows names no network, an entry saved without a digest is restored as before, and
  one with a digest waits. The automatic rollback inside a change does not check, because it
  runs seconds after the write.
- **Use Windows Defaults on Wi-Fi.** It sets automatic DNS for the connected network and for
  the adapter. Other networks where Quad9 was chosen keep it until DNS Guardian is used on them.
- **What a restore reproduces.** The servers, whether each uses DNS over HTTPS, the
  DNS-over-HTTPS address or Windows' own list, and whether unencrypted fallback is allowed.
  Other per-server options Windows may hold are not captured.
- **Where it has run.** The write path is exercised by two tests on the CI virtual machine
  only (Windows Server, wired virtual adapter). It has not yet run on a Windows 11 PC with
  Wi-Fi; the owner's Milestone 5 acceptance round is the first time.
- Windows documentation does not say how to clear an adapter's manual servers. An empty
  server list is used; the read-back after the write is what confirms it worked.

## Signs of an organization or VPN (Milestone 7)

`WindowsManagedEnvironmentReader` reads these without administrator rights and without
contacting anything on the network. It keeps yes, no, a count, or unknown, never a name.

| Signal | Windows interface or registry key | Notes |
|---|---|---|
| Active Directory domain membership | `NetGetJoinInformation` | A domain name status means joined. A workgroup or "unjoined" means not joined. Anything else, or a failed call, is unknown. The name buffer is freed unread. |
| Microsoft Entra ID join | `NetGetAadJoinInformation` | Device join means the PC is joined. Workplace join means a work or school account was added. Success with no information means not joined. A failed call is unknown. |
| Device management enrollment | `IsDeviceRegisteredWithManagement` | Called with no buffer for the account name. A failed call is unknown. |
| Name-resolution rules set by policy | `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient\DnsPolicyConfig` | The number of subkeys. |
| Name-resolution rules set locally | `HKLM\SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig` | The number of subkeys. VPN products add these too. |
| DNS servers or suffixes set by policy | `NameServer`, `SearchList`, `PrimaryDnsSuffix` under `HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient` | Present when any is a non-empty text value. |
| DNS over HTTPS policy | `DoHPolicy` under the same key | Already read on every observation (see above). Any value counts as a sign. |
| Active VPN or virtual adapter with DNS servers | The adapter observation | See the classification table above. |

Known limitations: none of the first three has been exercised on a PC that is actually
joined or enrolled; a registry key that cannot be read counts as absent.
