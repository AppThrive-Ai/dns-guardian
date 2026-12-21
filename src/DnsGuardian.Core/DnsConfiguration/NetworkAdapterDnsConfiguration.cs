using System.Net;
using DnsGuardian.Core.Adapters;

namespace DnsGuardian.Core.DnsConfiguration;

/// <summary>
/// A read-only observation of one network adapter's DNS configuration.
/// </summary>
/// <remarks>
/// Contains configuration metadata only. It never contains DNS queries or domain names
/// the user visited (PRD section 23).
/// </remarks>
/// <param name="AdapterId">
/// The adapter's interface GUID. This is the stable identity: the interface index and the
/// display name can both change and must not be used to identify an adapter (PRD section 20).
/// </param>
/// <param name="AdapterDisplayName">The user-visible connection name, for display only.</param>
/// <param name="AdapterDescription">The hardware or driver description, for diagnostics.</param>
/// <param name="AdapterTypeName">The interface type Windows reports (for example Ethernet or Wireless80211).</param>
/// <param name="IsOperational">True when Windows reports the adapter as up.</param>
/// <param name="EffectiveIpv4DnsServers">The IPv4 DNS servers Windows currently uses for this adapter.</param>
/// <param name="EffectiveIpv6DnsServers">The IPv6 DNS servers Windows currently uses for this adapter.</param>
/// <param name="Ipv4DnsServerSource">Whether the IPv4 servers are manual or network-provided.</param>
/// <param name="Ipv6DnsServerSource">Whether the IPv6 servers are manual or network-provided.</param>
/// <param name="DnsOverHttpsServerSettings">Per-server DoH settings configured on this adapter.</param>
/// <param name="HardwareFacts">What Windows reports the adapter physically is, or null when Windows could not say.</param>
public sealed record NetworkAdapterDnsConfiguration(
    Guid AdapterId,
    string AdapterDisplayName,
    string AdapterDescription,
    string AdapterTypeName,
    bool IsOperational,
    IReadOnlyList<IPAddress> EffectiveIpv4DnsServers,
    IReadOnlyList<IPAddress> EffectiveIpv6DnsServers,
    DnsServerSource Ipv4DnsServerSource,
    DnsServerSource Ipv6DnsServerSource,
    IReadOnlyList<DnsOverHttpsServerSetting> DnsOverHttpsServerSettings,
    NetworkAdapterHardwareFacts? HardwareFacts)
{
    /// <summary>
    /// For whom the IPv4 servers that are set by hand were set. The servers, their source
    /// and <see cref="DnsOverHttpsServerSettings"/> are those of the setting Windows uses:
    /// the adapter's own list while it is set, otherwise the connected network's list.
    /// </summary>
    public ManualSettingScope Ipv4ManualSettingScope { get; init; }

    /// <summary>The same for the IPv6 servers.</summary>
    public ManualSettingScope Ipv6ManualSettingScope { get; init; }

    /// <summary>
    /// The interface metric Windows holds for this adapter's IPv4 side, or null when
    /// Windows did not report one. Windows puts the DNS servers of the adapter with
    /// the lowest metric first.
    /// </summary>
    public uint? Ipv4InterfaceMetric { get; init; }

    /// <summary>The same for the adapter's IPv6 side.</summary>
    public uint? Ipv6InterfaceMetric { get; init; }

    /// <summary>
    /// Windows' DDR setting for this adapter, or null when Windows reports none (a Windows
    /// version without DDR, or a read that failed). A setting says how Windows is
    /// configured; it is never evidence that a lookup was encrypted.
    /// </summary>
    public DesignatedResolverDiscoverySetting? DesignatedResolverDiscovery { get; init; }

    /// <summary>
    /// Windows' computer-wide DDR setting (one for the whole PC, the same on every adapter),
    /// or null when Windows reports none. Measured: with an adapter's DDR on and this off,
    /// Windows sent no lookups at all.
    /// </summary>
    public bool? IsComputerWideDesignatedResolverDiscoveryOn { get; init; }

    /// <summary>
    /// True when Windows reports that the adapter's device is run by WireGuard's own
    /// kernel driver, which carries nothing unencrypted. False for every other adapter,
    /// also one made by another driver of the same publisher, and when Windows reports
    /// nothing. It lets Home draw the tunnel's stretch as encrypted, and decides nothing.
    /// </summary>
    public bool IsMadeByWireGuardDriver { get; init; }

    /// <summary>
    /// The addresses of the adapter's IPv4 default gateway as Windows holds them:
    /// usually one, the router. Empty when the adapter has none. The gateway only,
    /// never an address of this PC.
    /// </summary>
    /// <remarks>
    /// Read to tell whether a DNS server is the router, and to name the first stop on
    /// the network where no DNS server is on it (owner, 2026-12-13). Shown on Details
    /// and in Home's strip. Not stored: no file the app writes holds it, and it is in
    /// History or a notification only where the same address is there already as a
    /// DNS server.
    /// </remarks>
    public IReadOnlyList<IPAddress> Ipv4DefaultGateways { get; init; } = [];

    /// <summary>The same for the adapter's IPv6 side: usually the router's link-local address.</summary>
    public IReadOnlyList<IPAddress> Ipv6DefaultGateways { get; init; } = [];
}
