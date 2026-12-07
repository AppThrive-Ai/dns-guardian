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
    /// Reads the manually entered servers and DNS-over-HTTPS settings of one adapter.
    /// Read-only; needs no elevation.
    /// </summary>
    /// <returns>The settings, or null when Windows could not report them for IPv4 or for IPv6.</returns>
    public static AdapterDnsSettings? TryRead(Guid adapterId)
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

        return new AdapterDnsSettings(
            ipv4Settings.ManuallyConfiguredDnsServers,
            ipv6Settings.ManuallyConfiguredDnsServers,
            dnsOverHttpsServerSettings);
    }

    /// <summary>
    /// Writes the servers and DNS-over-HTTPS settings of one adapter, IPv4 then IPv6.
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

        uint ipv4Result = InterfaceDnsSettingsWriter.Write(adapterId, AddressFamily.InterNetwork, settings.Ipv4Servers, settings.DnsOverHttpsServerSettings);
        if (ipv4Result != 0)
        {
            return $"Windows refused the IPv4 DNS settings (error {ipv4Result}).";
        }

        uint ipv6Result = InterfaceDnsSettingsWriter.Write(adapterId, AddressFamily.InterNetworkV6, settings.Ipv6Servers, settings.DnsOverHttpsServerSettings);
        if (ipv6Result != 0)
        {
            return $"Windows accepted the IPv4 DNS settings and refused the IPv6 DNS settings (error {ipv6Result}).";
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
