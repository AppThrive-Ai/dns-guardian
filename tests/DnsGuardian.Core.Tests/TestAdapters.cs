using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Tests;

/// <summary>Builds adapter observations for tests, with only the facts a test cares about.</summary>
internal static class TestAdapters
{
    internal static readonly NetworkAdapterHardwareFacts HardwareEthernet =
        new(AdapterInterfaceKind.Ethernet, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    internal static readonly NetworkAdapterHardwareFacts SoftwareEthernet =
        new(AdapterInterfaceKind.Ethernet, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);

    internal static NetworkAdapterDnsConfiguration Create(
        bool isOperational,
        NetworkAdapterHardwareFacts? hardwareFacts,
        string displayName = "Test adapter",
        IReadOnlyList<IPAddress>? ipv4DnsServers = null,
        IReadOnlyList<IPAddress>? ipv6DnsServers = null,
        IReadOnlyList<DnsOverHttpsServerSetting>? dnsOverHttpsServerSettings = null,
        DnsServerSource ipv4DnsServerSource = DnsServerSource.AutomaticFromNetwork,
        DnsServerSource ipv6DnsServerSource = DnsServerSource.AutomaticFromNetwork)
    {
        return new NetworkAdapterDnsConfiguration(
            Guid.NewGuid(),
            displayName,
            "Test adapter description",
            "Ethernet",
            isOperational,
            ipv4DnsServers ?? [],
            ipv6DnsServers ?? [],
            ipv4DnsServerSource,
            ipv6DnsServerSource,
            dnsOverHttpsServerSettings ?? [],
            hardwareFacts);
    }
}
