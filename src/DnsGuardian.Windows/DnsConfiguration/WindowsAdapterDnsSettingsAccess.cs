using System.Net.Sockets;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Windows.Interop;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Reads and writes the DNS settings a person can set on one adapter, through the supported
/// Windows API (<c>GetInterfaceDnsSettings</c> and <c>SetInterfaceDnsSettings</c>).
/// </summary>
public static class WindowsAdapterDnsSettingsAccess
{
    /// <summary>
    /// Reads the manually entered servers and DNS-over-HTTPS settings of one adapter and,
    /// when asked, the ones Windows keeps for the network it is connected to.
    /// Read-only; needs no elevation.
    /// </summary>
    /// <param name="adapterId">The adapter's interface GUID.</param>
    /// <param name="includeNetworkProfile">True for a Wi-Fi adapter, whose per-network setting DNS Guardian manages.</param>
    /// <returns>The settings, or null when Windows could not report them for IPv4 or for IPv6.</returns>
    public static AdapterDnsSettings? TryRead(Guid adapterId, bool includeNetworkProfile = false)
    {
        InterfaceDnsSettings? ipv4Settings = InterfaceDnsSettingsReader.TryRead(adapterId, AddressFamily.InterNetwork);
        InterfaceDnsSettings? ipv6Settings = InterfaceDnsSettingsReader.TryRead(adapterId, AddressFamily.InterNetworkV6);
        if (ipv4Settings is null || ipv6Settings is null)
        {
            return null;
        }

        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = ipv4Settings.DnsOverHttpsServerSettings
            .Concat(ipv6Settings.DnsOverHttpsServerSettings)
            .Select(NormalizeKnownServerSetting)
            .ToList();

        AdapterDnsSettings adapterSettings = new(
            ipv4Settings.ManuallyConfiguredDnsServers,
            ipv6Settings.ManuallyConfiguredDnsServers,
            dnsOverHttpsServerSettings,
            InterfaceDnsSettingsReader.TryReadDesignatedResolverDiscovery(adapterId));
    }

    /// <summary>
    /// Writes the servers and DNS-over-HTTPS settings of one adapter, IPv4 then IPv6. When
    /// the settings have a <see cref="AdapterDnsSettings.NetworkProfile"/>, the connected
    /// network's list is written too.
    /// </summary>
    /// <remarks>
    /// SIDE EFFECT AND PRIVILEGE: changes how the computer resolves names and requires
    /// administrator rights. Only the elevated helper calls this, after capturing the
    /// previous settings. Settings that fail <see cref="AdapterDnsSettings.FindProblem"/>
    /// are refused without touching Windows.
    /// </remarks>
    /// <returns>Null on success, otherwise a description of what failed.</returns>
    public static string? TryWrite(Guid adapterId, AdapterDnsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string? problem = settings.FindProblem();
        if (problem is not null)
        {
            return "The settings were refused before anything was changed: " + problem;
        }

        // The part that holds servers is written first, so that moving protection from one
        // list to the other never leaves a moment with neither: Quad9 appears in its new
        // place before it leaves the old one.
        AdapterDnsSettings? networkSettings = settings.NetworkProfile;
        bool networkPartFirst = networkSettings is not null
            && (networkSettings.Ipv4Servers.Count > 0 || networkSettings.Ipv6Servers.Count > 0);

        if (networkPartFirst)
        {
            string? networkProblemFirst = TryWriteList(adapterId, networkSettings!, forConnectedNetwork: true);
            if (networkProblemFirst is not null)
            {
                return networkProblemFirst;
            }
        }

        string? adapterProblem = TryWriteList(adapterId, settings, forConnectedNetwork: false);
        if (adapterProblem is not null)
        {
            return adapterProblem;
        }

        return networkSettings is not null && !networkPartFirst
            ? TryWriteList(adapterId, networkSettings, forConnectedNetwork: true)
            : null;
    }

    private static string? TryWriteList(Guid adapterId, AdapterDnsSettings settings, bool forConnectedNetwork)
    {
        string scope = forConnectedNetwork ? "network's " : string.Empty;

        uint ipv4Result = forConnectedNetwork
            ? InterfaceDnsSettingsWriter.WriteForConnectedNetwork(adapterId, AddressFamily.InterNetwork, settings.Ipv4Servers, settings.DnsOverHttpsServerSettings)
            : InterfaceDnsSettingsWriter.Write(adapterId, AddressFamily.InterNetwork, settings.Ipv4Servers, settings.DnsOverHttpsServerSettings);
        if (ipv4Result != 0)
        {
            return $"Windows refused the {scope}IPv4 DNS settings (error {ipv4Result}).";
        }

        uint ipv6Result = forConnectedNetwork
            ? InterfaceDnsSettingsWriter.WriteForConnectedNetwork(adapterId, AddressFamily.InterNetworkV6, settings.Ipv6Servers, settings.DnsOverHttpsServerSettings)
            : InterfaceDnsSettingsWriter.Write(adapterId, AddressFamily.InterNetworkV6, settings.Ipv6Servers, settings.DnsOverHttpsServerSettings);
        if (ipv6Result != 0)
        {
            return $"Windows accepted the {scope}IPv4 DNS settings and refused the {scope}IPv6 DNS settings (error {ipv6Result}).";
        }

        if (settings.DesignatedResolverDiscovery is not null)
        {
            // A Windows without DDR is never written to: the setting is then absent from
            // what the helper read, and the helper carries absence over to the target.
            if (!DesignatedResolverDiscoveryAvailability.IsAvailableOnThisWindows)
            {
                return "This version of Windows has no DDR setting to write.";
            }

            uint discoveryResult = InterfaceDnsSettingsWriter.WriteDesignatedResolverDiscovery(adapterId, settings.DesignatedResolverDiscovery);
            if (discoveryResult != 0)
            {
                return $"Windows accepted the DNS servers and refused the DDR setting (error {discoveryResult}).";
            }
        }

        return null;
    }

    /// <summary>
    /// When Windows' own known-server list supplies the address, any address Windows reports
    /// alongside is dropped: it is not part of the setting and may not be written back.
    /// </summary>
    private static DnsOverHttpsServerSetting NormalizeKnownServerSetting(DnsOverHttpsServerSetting setting)
    {
        return setting.UsesWindowsKnownServerTemplate
            ? setting with { DnsOverHttpsTemplate = null }
            : setting;
    }
}
