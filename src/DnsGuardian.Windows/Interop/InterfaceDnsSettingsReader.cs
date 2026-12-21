using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// The manually configured DNS settings Windows holds for one adapter and one address family.
/// </summary>
/// <param name="ManuallyConfiguredDnsServers">Empty when the adapter has no list of its own.</param>
/// <param name="DnsOverHttpsServerSettings">DoH settings attached to the manual servers.</param>
internal sealed record InterfaceDnsSettings(
    IReadOnlyList<IPAddress> ManuallyConfiguredDnsServers,
    IReadOnlyList<DnsOverHttpsServerSetting> DnsOverHttpsServerSettings)
{
    /// <summary>
    /// The servers and DoH settings Windows keeps for the network the adapter is connected
    /// to. Empty lists when the network has none; its own network part is always null.
    /// </summary>
    public InterfaceDnsSettings? NetworkProfile { get; init; }
}

/// <summary>
/// Reads per-adapter DNS settings with the IP Helper function <c>GetInterfaceDnsSettings</c>.
/// </summary>
/// <remarks>
/// This is the same supported API Windows Settings uses. Reading does not require elevation
/// and changes nothing. All unsafe pointer handling for this API is confined to this class.
/// </remarks>
internal static class InterfaceDnsSettingsReader
{
    /// <summary>
    /// Reads the settings for one adapter and one address family.
    /// </summary>
    /// <returns>The settings, or null when Windows could not provide them for this adapter.</returns>
    internal static unsafe InterfaceDnsSettings? TryRead(Guid adapterId, AddressFamily addressFamily)
    {
        // Version 3 of the structure is the first that carries per-server DoH properties.
        // On input, Flags selects the address family; Windows fills in the rest.
        DNS_INTERFACE_SETTINGS3 nativeSettings = new()
        {
            Version = PInvoke.DNS_INTERFACE_SETTINGS_VERSION3,
            Flags = addressFamily == AddressFamily.InterNetworkV6 ? PInvoke.DNS_SETTING_IPV6 : 0,
        };

        // The API is declared against the version 1 structure; the Version field tells
        // Windows how large the caller's structure really is.
        DNS_INTERFACE_SETTINGS* nativeSettingsPointer = (DNS_INTERFACE_SETTINGS*)&nativeSettings;

        WIN32_ERROR result = PInvoke.GetInterfaceDnsSettings(adapterId, nativeSettingsPointer);
        if (result != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        try
        {
            IReadOnlyList<IPAddress>? manuallyConfiguredDnsServers = ParseServerList(nativeSettings.NameServer.ToString());
            if (manuallyConfiguredDnsServers is null)
            {
                return null;
            }

            IReadOnlyList<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = ReadDnsOverHttpsServerSettings(
                nativeSettings.ServerProperties, nativeSettings.cServerProperties, manuallyConfiguredDnsServers);

            // The connected network's own list. A network whose list cannot be parsed makes the
            // whole reading untrustworthy, as for the adapter's list.
            IReadOnlyList<IPAddress>? networkServers = ParseServerList(nativeSettings.ProfileNameServer.ToString());
            if (networkServers is null)
            {
                return null;
            }

            InterfaceDnsSettings networkProfile = new(
                networkServers,
                ReadDnsOverHttpsServerSettings(nativeSettings.ProfileServerProperties, nativeSettings.cProfileServerProperties, networkServers));

            return new InterfaceDnsSettings(manuallyConfiguredDnsServers, dnsOverHttpsServerSettings) { NetworkProfile = networkProfile };
        }
        finally
        {
            // Windows allocated the strings and arrays inside the structure and must free them.
            PInvoke.FreeInterfaceDnsSettings(nativeSettingsPointer);
        }
    }

    /// <summary>
    /// Reads the adapter's DDR setting with structure version 4, the first that carries it.
    /// </summary>
    /// <returns>
    /// The setting, or null when this Windows has no DDR or could not report it. Null is
    /// never read as "off": the helper writes nothing on an adapter that reports none.
    /// </returns>
    internal static unsafe DesignatedResolverDiscoverySetting? TryReadDesignatedResolverDiscovery(Guid adapterId)
    {
        if (!DesignatedResolverDiscoveryAvailability.IsAvailableOnThisWindows)
        {
            return null;
        }

        DNS_INTERFACE_SETTINGS4 nativeSettings = new()
        {
            Version = PInvoke.DNS_INTERFACE_SETTINGS_VERSION4,
        };
        DNS_INTERFACE_SETTINGS* nativeSettingsPointer = (DNS_INTERFACE_SETTINGS*)&nativeSettings;

        if (PInvoke.GetInterfaceDnsSettings(adapterId, nativeSettingsPointer) != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        try
        {
            return new DesignatedResolverDiscoverySetting(nativeSettings.EncryptedDnsAdapterFlags);
        }
        finally
        {
            PInvoke.FreeInterfaceDnsSettings(nativeSettingsPointer);
        }
    }

    /// <summary>
    /// Parses the server list Windows returns. Windows separates addresses with commas or
    /// spaces.
    /// </summary>
    /// <returns>
    /// The servers in order, or null when any entry is not an IP address. The whole list is
    /// rejected in that case because DoH settings refer to servers by their position in it:
    /// dropping one entry would attach every later DoH setting to the wrong server.
    /// </returns>
    internal static IReadOnlyList<IPAddress>? ParseServerList(string? serverListText)
    {
        if (string.IsNullOrWhiteSpace(serverListText))
        {
            return [];
        }

        List<IPAddress> servers = [];
        string[] serverTexts = serverListText.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string serverText in serverTexts)
        {
            if (!IPAddress.TryParse(serverText, out IPAddress? serverAddress))
            {
                return null;
            }

            servers.Add(serverAddress);
        }

        return servers;
    }

    /// <summary>Converts the native DoH flags into the facts DNS Guardian evaluates.</summary>
    /// <remarks>
    /// A property can exist without turning DoH on (for example one that only carries
    /// resolver-discovery flags). Only the two enable flags mean DoH is configured.
    /// </remarks>
    internal static (bool IsDnsOverHttpsEnabled, bool UsesWindowsKnownServerTemplate, bool AllowsFallbackToPlaintext) InterpretDnsOverHttpsFlags(ulong nativeFlags)
    {
        bool usesWindowsKnownServerTemplate = (nativeFlags & PInvoke.DNS_DOH_SERVER_SETTINGS_ENABLE_AUTO) != 0;
        bool usesExplicitTemplate = (nativeFlags & PInvoke.DNS_DOH_SERVER_SETTINGS_ENABLE) != 0;
        bool allowsFallbackToPlaintext = (nativeFlags & PInvoke.DNS_DOH_SERVER_SETTINGS_FALLBACK_TO_UDP) != 0;
        return (usesWindowsKnownServerTemplate || usesExplicitTemplate, usesWindowsKnownServerTemplate, allowsFallbackToPlaintext);
    }

    private static unsafe List<DnsOverHttpsServerSetting> ReadDnsOverHttpsServerSettings(
        DNS_SERVER_PROPERTY* serverProperties,
        uint serverPropertyCount,
        IReadOnlyList<IPAddress> manuallyConfiguredDnsServers)
    {
        if (serverPropertyCount == 0 || serverProperties is null)
        {
            return [];
        }

        List<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings = [];
        for (uint propertyIndex = 0; propertyIndex < serverPropertyCount; propertyIndex++)
        {
            DNS_SERVER_PROPERTY serverProperty = serverProperties[propertyIndex];

            bool isDnsOverHttpsProperty =
                serverProperty.Type == DNS_SERVER_PROPERTY_TYPE.DnsServerDohProperty
                && serverProperty.Property.DohSettings is not null;

            // ServerIndex refers to a position in the NameServer list. An index outside the
            // list would mean the two no longer agree, so the property is skipped.
            if (!isDnsOverHttpsProperty || serverProperty.ServerIndex >= manuallyConfiguredDnsServers.Count)
            {
                continue;
            }

            DNS_DOH_SERVER_SETTINGS nativeDohSettings = *serverProperty.Property.DohSettings;
            (bool isDnsOverHttpsEnabled, bool usesWindowsKnownServerTemplate, bool allowsFallbackToPlaintext) =
                InterpretDnsOverHttpsFlags(nativeDohSettings.Flags);

            // A property that does not enable DoH must not be reported as DoH configured.
            if (!isDnsOverHttpsEnabled)
            {
                continue;
            }

            string? template = nativeDohSettings.Template.ToString();

            dnsOverHttpsServerSettings.Add(new DnsOverHttpsServerSetting(
                manuallyConfiguredDnsServers[(int)serverProperty.ServerIndex],
                string.IsNullOrWhiteSpace(template) ? null : template,
                usesWindowsKnownServerTemplate,
                allowsFallbackToPlaintext));
        }

        return dnsOverHttpsServerSettings;
    }
}
