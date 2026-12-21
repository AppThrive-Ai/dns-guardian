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
        IPInterfaceProperties interfaceProperties = networkInterface.GetIPProperties();
        IPAddressCollection effectiveDnsServers = interfaceProperties.DnsAddresses;

        InterfaceDnsSettings? ipv4Settings = InterfaceDnsSettingsReader.TryRead(adapterId, AddressFamily.InterNetwork);
        InterfaceDnsSettings? ipv6Settings = InterfaceDnsSettingsReader.TryRead(adapterId, AddressFamily.InterNetworkV6);

        // The settings Windows uses are the ones judged: the adapter's own list while it is
        // set, otherwise the connected network's list.
        InterfaceDnsSettings? ipv4SettingInUse = SelectSettingInUse(ipv4Settings, out ManualSettingScope ipv4Scope);
        InterfaceDnsSettings? ipv6SettingInUse = SelectSettingInUse(ipv6Settings, out ManualSettingScope ipv6Scope);

        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = [];
        dnsOverHttpsServerSettings.AddRange(ipv4SettingInUse?.DnsOverHttpsServerSettings ?? []);
        dnsOverHttpsServerSettings.AddRange(ipv6SettingInUse?.DnsOverHttpsServerSettings ?? []);

        return new NetworkAdapterDnsConfiguration(
            adapterId,
            networkInterface.Name,
            networkInterface.Description,
            networkInterface.NetworkInterfaceType.ToString(),
            networkInterface.OperationalStatus == OperationalStatus.Up,
            SelectAddressFamily(effectiveDnsServers, AddressFamily.InterNetwork),
            SelectAddressFamily(effectiveDnsServers, AddressFamily.InterNetworkV6),
            DetermineDnsServerSource(ipv4SettingInUse),
            DetermineDnsServerSource(ipv6SettingInUse),
            dnsOverHttpsServerSettings,
            InterfaceHardwareFactsReader.TryRead(adapterId))
        {
            Ipv4ManualSettingScope = ipv4Scope,
            Ipv6ManualSettingScope = ipv6Scope,
            Ipv4InterfaceMetric = InterfaceMetricReader.TryRead(adapterId, AddressFamily.InterNetwork),
            Ipv6InterfaceMetric = InterfaceMetricReader.TryRead(adapterId, AddressFamily.InterNetworkV6),
            DesignatedResolverDiscovery = InterfaceDnsSettingsReader.TryReadDesignatedResolverDiscovery(adapterId),
            IsComputerWideDesignatedResolverDiscoveryOn = ComputerWideDnsSettingsReader.TryReadIsDesignatedResolverDiscoveryOn(),
            IsMadeByWireGuardDriver = WireGuardDriverReader.IsMadeByWireGuardDriver(adapterId),
            Ipv4DefaultGateways = SelectDefaultGateways(interfaceProperties.GatewayAddresses, AddressFamily.InterNetwork),
            Ipv6DefaultGateways = SelectDefaultGateways(interfaceProperties.GatewayAddresses, AddressFamily.InterNetworkV6),
        };
    }

    /// <summary>
    /// The adapter's default gateways of one address family, as Windows lists them with
    /// the adapter's other addresses. The gateway only: no address of this PC is read
    /// here. The unspecified address (0.0.0.0, ::), which Windows lists for a route
    /// that has no gateway, is left out.
    /// </summary>
    private static List<IPAddress> SelectDefaultGateways(GatewayIPAddressInformationCollection gateways, AddressFamily addressFamily)
    {
        return gateways
            .Select(gateway => gateway.Address)
            .Where(address => address.AddressFamily == addressFamily && !address.Equals(IPAddress.Any) && !address.Equals(IPAddress.IPv6Any))
            .ToList();
    }

    /// <summary>
    /// The setting Windows uses for one address family: the adapter's own list when it has
    /// one, because that list applies to every network and wins, otherwise the list of the
    /// network the adapter is connected to, otherwise none. Both are set by hand, so both
    /// read as manually configured; <paramref name="scope"/> says for whom.
    /// </summary>
    /// <remarks>
    /// Relies on the design assumption recorded in docs/product-decisions.md that the
    /// adapter's list overrides the network's list while it is set.
    /// </remarks>
    internal static InterfaceDnsSettings? SelectSettingInUse(InterfaceDnsSettings? interfaceDnsSettings, out ManualSettingScope scope)
    {
        if (interfaceDnsSettings is null || interfaceDnsSettings.ManuallyConfiguredDnsServers.Count > 0)
        {
            scope = interfaceDnsSettings is null ? ManualSettingScope.NotSet : ManualSettingScope.AllNetworks;
            return interfaceDnsSettings;
        }

        if (interfaceDnsSettings.NetworkProfile is { ManuallyConfiguredDnsServers.Count: > 0 } networkProfile)
        {
            scope = ManualSettingScope.ConnectedNetworkOnly;
            return networkProfile;
        }

        scope = ManualSettingScope.NotSet;
        return interfaceDnsSettings;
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
