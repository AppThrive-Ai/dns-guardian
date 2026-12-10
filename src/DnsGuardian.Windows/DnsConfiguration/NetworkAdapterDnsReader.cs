using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Windows.Interop;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Reads the DNS configuration of every network adapter Windows reports.
/// </summary>
/// <remarks>
/// Read-only. Needs no elevation. Adapter enumeration uses the .NET
/// <see cref="NetworkInterface"/> API (which wraps the Windows <c>GetAdaptersAddresses</c>
/// function); manual-versus-automatic source and DoH settings come from
/// <c>GetInterfaceDnsSettings</c>.
/// </remarks>
public static class NetworkAdapterDnsReader
{
    /// <summary>Reads the current DNS configuration of all adapters.</summary>
    public static IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters()
    {
        List<NetworkAdapterDnsConfiguration> adapterConfigurations = [];

        foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            // The Id of a Windows network interface is its interface GUID, the stable
            // identity. An adapter without a parseable GUID cannot be tracked reliably.
            if (!Guid.TryParse(networkInterface.Id, out Guid adapterId))
            {
                continue;
            }

            adapterConfigurations.Add(ReadAdapter(networkInterface, adapterId));
        }

        return adapterConfigurations;
    }

    private static NetworkAdapterDnsConfiguration ReadAdapter(NetworkInterface networkInterface, Guid adapterId)
    {
        IPAddressCollection effectiveDnsServers = networkInterface.GetIPProperties().DnsAddresses;

        InterfaceDnsSettings? ipv4Settings = InterfaceDnsSettingsReader.TryRead(adapterId, AddressFamily.InterNetwork);
        InterfaceDnsSettings? ipv6Settings = InterfaceDnsSettingsReader.TryRead(adapterId, AddressFamily.InterNetworkV6);

        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = [];
        dnsOverHttpsServerSettings.AddRange(ipv4Settings?.DnsOverHttpsServerSettings ?? []);
        dnsOverHttpsServerSettings.AddRange(ipv6Settings?.DnsOverHttpsServerSettings ?? []);

        return new NetworkAdapterDnsConfiguration(
            adapterId,
            networkInterface.Name,
            networkInterface.Description,
            networkInterface.NetworkInterfaceType.ToString(),
            networkInterface.OperationalStatus == OperationalStatus.Up,
            SelectAddressFamily(effectiveDnsServers, AddressFamily.InterNetwork),
            SelectAddressFamily(effectiveDnsServers, AddressFamily.InterNetworkV6),
            DetermineDnsServerSource(ipv4Settings),
            DetermineDnsServerSource(ipv6Settings),
            dnsOverHttpsServerSettings,
            InterfaceHardwareFactsReader.TryRead(adapterId))
        {
            Ipv4InterfaceMetric = InterfaceMetricReader.TryRead(adapterId, AddressFamily.InterNetwork),
            Ipv6InterfaceMetric = InterfaceMetricReader.TryRead(adapterId, AddressFamily.InterNetworkV6),
            IsMadeByWireGuardDriver = WireGuardDriverReader.IsMadeByWireGuardDriver(adapterId),
        };
    }

    /// <summary>
    /// An adapter with at least one manually configured server is manual; one with none uses
    /// what the network provides. When Windows could not report settings the source is
    /// unknown, and is reported as such rather than assumed.
    /// </summary>
    internal static DnsServerSource DetermineDnsServerSource(InterfaceDnsSettings? interfaceDnsSettings)
    {
        if (interfaceDnsSettings is null)
        {
            return DnsServerSource.Unknown;
        }

        return interfaceDnsSettings.ManuallyConfiguredDnsServers.Count > 0
            ? DnsServerSource.ManuallyConfigured
            : DnsServerSource.AutomaticFromNetwork;
    }

    private static List<IPAddress> SelectAddressFamily(IPAddressCollection addresses, AddressFamily addressFamily)
    {
        return addresses.Where(address => address.AddressFamily == addressFamily).ToList();
    }
}

/// <summary>
/// The <see cref="DnsGuardian.Core.Observation.INetworkAdapterDnsReader"/> backed by Windows. Read-only; needs no elevation.
/// </summary>
public sealed class WindowsNetworkAdapterDnsReader : DnsGuardian.Core.Observation.INetworkAdapterDnsReader
{
    /// <inheritdoc />
    public IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters() => NetworkAdapterDnsReader.ReadAllAdapters();
}
