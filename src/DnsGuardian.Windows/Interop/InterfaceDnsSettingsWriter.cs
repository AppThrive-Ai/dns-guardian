using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using DnsGuardian.Core.DnsConfiguration;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Writes per-adapter DNS settings with the IP Helper function <c>SetInterfaceDnsSettings</c>.
/// </summary>
/// <remarks>
/// <para>
/// SIDE EFFECT AND PRIVILEGE: this changes how the computer resolves names and requires
/// administrator rights. It is called only by the elevated helper, only with settings that
/// passed <see cref="DnsGuardian.Core.DnsChange.AdapterDnsSettings.FindProblem"/>, and only
/// after the previous settings were captured.
/// </para>
/// <para>
/// This is the same supported API Windows Settings uses. Only the server list and the
/// DNS-over-HTTPS properties of one address family are written, either the adapter's own
/// (for every network) or the connected network's (the profile name server and profile
/// properties). Every other DNS setting (suffixes, registration, the other of those two
/// lists) is left untouched, because its flag is not set. The registry is never written directly.
/// </para>
/// </remarks>
internal static class InterfaceDnsSettingsWriter
{
    /// <summary>
    /// Replaces the manually entered DNS servers of one adapter and one address family,
    /// together with their DNS-over-HTTPS settings. An empty server list makes the adapter
    /// take its servers from the network.
    /// </summary>
    /// <param name="adapterId">The adapter's interface GUID.</param>
    /// <param name="addressFamily">IPv4 or IPv6.</param>
    /// <param name="servers">The servers, all of the given address family.</param>
    /// <param name="dnsOverHttpsServerSettings">Settings for servers in <paramref name="servers"/>; settings for other servers are ignored.</param>
    /// <returns>Zero on success, otherwise the Windows error code.</returns>
    internal static uint Write(
        Guid adapterId,
        AddressFamily addressFamily,
        IReadOnlyList<IPAddress> servers,
        IReadOnlyList<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings)
    {
        return Write(adapterId, addressFamily, servers, dnsOverHttpsServerSettings, forConnectedNetwork: false);
    }

    /// <summary>
    /// Replaces the servers Windows keeps for the network the adapter is connected to, for one
    /// address family, together with their DNS-over-HTTPS settings. An empty list removes them.
    /// The adapter's own list is not touched.
    /// </summary>
    /// <returns>Zero on success, otherwise the Windows error code.</returns>
    internal static uint WriteForConnectedNetwork(
        Guid adapterId,
        AddressFamily addressFamily,
        IReadOnlyList<IPAddress> servers,
        IReadOnlyList<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings)
    {
        return Write(adapterId, addressFamily, servers, dnsOverHttpsServerSettings, forConnectedNetwork: true);
    }

    private static unsafe uint Write(
        Guid adapterId,
        AddressFamily addressFamily,
        IReadOnlyList<IPAddress> servers,
        IReadOnlyList<DnsOverHttpsServerSetting> dnsOverHttpsServerSettings,
        bool forConnectedNetwork)
    {
        List<(uint ServerIndex, DnsOverHttpsServerSetting Setting)> indexedSettings = [];
        for (int serverIndex = 0; serverIndex < servers.Count; serverIndex++)
        {
            DnsOverHttpsServerSetting? setting = dnsOverHttpsServerSettings
                .FirstOrDefault(candidate => candidate.ServerAddress.Equals(servers[serverIndex]));
            if (setting is not null)
            {
                indexedSettings.Add(((uint)serverIndex, setting));
            }
        }

        ulong flags = forConnectedNetwork ? PInvoke.DNS_SETTING_PROFILE_NAMESERVER : PInvoke.DNS_SETTING_NAMESERVER;
        if (addressFamily == AddressFamily.InterNetworkV6)
        {
            flags |= PInvoke.DNS_SETTING_IPV6;
        }

        // Windows accepts the DNS-over-HTTPS flag only together with a server list. It is
        // set whenever there are servers, even with no properties, so that properties left
        // from an earlier configuration of the same servers are replaced too.
        if (servers.Count > 0)
        {
            flags |= forConnectedNetwork ? PInvoke.DNS_SETTING_DOH_PROFILE : PInvoke.DNS_SETTING_DOH;
        }

        string serverListText = string.Join(',', servers.Select(server => server.ToString()));

        DNS_SERVER_PROPERTY* nativeProperties = null;
        DNS_DOH_SERVER_SETTINGS* nativeDohSettings = null;
        nint[] templatePointers = new nint[indexedSettings.Count];

        try
        {
            if (indexedSettings.Count > 0)
            {
                nativeProperties = (DNS_SERVER_PROPERTY*)NativeMemory.AllocZeroed((nuint)indexedSettings.Count, (nuint)sizeof(DNS_SERVER_PROPERTY));
                nativeDohSettings = (DNS_DOH_SERVER_SETTINGS*)NativeMemory.AllocZeroed((nuint)indexedSettings.Count, (nuint)sizeof(DNS_DOH_SERVER_SETTINGS));
            }

            for (int settingIndex = 0; settingIndex < indexedSettings.Count; settingIndex++)
            {
                (uint serverIndex, DnsOverHttpsServerSetting setting) = indexedSettings[settingIndex];

                // Windows requires no address when its own known-server list is used.
                if (!setting.UsesWindowsKnownServerTemplate)
                {
                    templatePointers[settingIndex] = Marshal.StringToCoTaskMemUni(setting.DnsOverHttpsTemplate);
                }

                nativeDohSettings[settingIndex].Template = new PWSTR((char*)templatePointers[settingIndex]);
                nativeDohSettings[settingIndex].Flags = ComposeDnsOverHttpsFlags(setting);

                nativeProperties[settingIndex].Version = PInvoke.DNS_SERVER_PROPERTY_VERSION1;
                nativeProperties[settingIndex].ServerIndex = serverIndex;
                nativeProperties[settingIndex].Type = DNS_SERVER_PROPERTY_TYPE.DnsServerDohProperty;
                nativeProperties[settingIndex].Property.DohSettings = &nativeDohSettings[settingIndex];
            }

            fixed (char* serverListPointer = serverListText)
            {
                // Every field without a flag stays zero, as the API requires: the list and
                // properties of the other scope are left out of the structure altogether.
                DNS_INTERFACE_SETTINGS3 nativeSettings = new()
                {
                    Version = PInvoke.DNS_INTERFACE_SETTINGS_VERSION3,
                    Flags = flags,
                };
                if (forConnectedNetwork)
                {
                    nativeSettings.ProfileNameServer = new PWSTR(serverListPointer);
                    nativeSettings.cProfileServerProperties = (uint)indexedSettings.Count;
                    nativeSettings.ProfileServerProperties = nativeProperties;
                }
                else
                {
                    nativeSettings.NameServer = new PWSTR(serverListPointer);
                    nativeSettings.cServerProperties = (uint)indexedSettings.Count;
                    nativeSettings.ServerProperties = nativeProperties;
                }

                // The API is declared against the version 1 structure; the Version field
                // tells Windows how large the caller's structure really is.
                WIN32_ERROR result = PInvoke.SetInterfaceDnsSettings(adapterId, (DNS_INTERFACE_SETTINGS*)&nativeSettings);
                return (uint)result;
            }
        }
        finally
        {
            foreach (nint templatePointer in templatePointers)
            {
                Marshal.FreeCoTaskMem(templatePointer);
            }

            NativeMemory.Free(nativeDohSettings);
            NativeMemory.Free(nativeProperties);
        }
    }

    /// <summary>
    /// Writes the adapter's DDR setting and nothing else: only the DDR flag is set in the
    /// structure, so servers, DNS-over-HTTPS properties and every other setting are left as
    /// they are.
    /// </summary>
    /// <returns>Zero on success, otherwise the Windows error code.</returns>
    internal static unsafe uint WriteDesignatedResolverDiscovery(Guid adapterId, DesignatedResolverDiscoverySetting setting)
    {
        DNS_INTERFACE_SETTINGS4 nativeSettings = new()
        {
            Version = PInvoke.DNS_INTERFACE_SETTINGS_VERSION4,
            Flags = PInvoke.DNS_SETTING_ENCRYPTED_DNS_ADAPTER_FLAGS,
            EncryptedDnsAdapterFlags = setting.Flags,
        };

        // The API is declared against the version 1 structure; the Version field tells
        // Windows how large the caller's structure really is.
        return (uint)PInvoke.SetInterfaceDnsSettings(adapterId, (DNS_INTERFACE_SETTINGS*)&nativeSettings);
    }

    /// <summary>Converts a setting into the native DNS-over-HTTPS flags.</summary>
    internal static ulong ComposeDnsOverHttpsFlags(DnsOverHttpsServerSetting setting)
    {
        ulong nativeFlags = setting.UsesWindowsKnownServerTemplate
            ? PInvoke.DNS_DOH_SERVER_SETTINGS_ENABLE_AUTO
            : PInvoke.DNS_DOH_SERVER_SETTINGS_ENABLE;

        // SECURITY: the fallback flag is what permits unencrypted lookups. It is set only
        // when the settings being written say so explicitly, never by default.
        if (setting.AllowsFallbackToPlaintext)
        {
            nativeFlags |= PInvoke.DNS_DOH_SERVER_SETTINGS_FALLBACK_TO_UDP;
        }

        return nativeFlags;
    }
}
