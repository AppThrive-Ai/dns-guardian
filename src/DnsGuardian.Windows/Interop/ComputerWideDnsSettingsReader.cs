using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Reads Windows' computer-wide DNS settings with <c>GetDnsSettings</c>. Needs no
/// administrator rights and changes nothing.
/// </summary>
internal static class ComputerWideDnsSettingsReader
{
    /// <summary>
    /// Reads Windows' computer-wide DDR setting: one switch for the whole PC, which
    /// measurement showed must be on for a connection's own DDR setting to have any effect.
    /// </summary>
    /// <returns>True or false as Windows reports it; null when this Windows has no DDR or could not report it.</returns>
    internal static unsafe bool? TryReadIsDesignatedResolverDiscoveryOn()
    {
        if (!DesignatedResolverDiscoveryAvailability.IsAvailableOnThisWindows)
        {
            return null;
        }

        DNS_SETTINGS2 nativeSettings = new() { Version = PInvoke.DNS_SETTINGS_VERSION2 };
        if (PInvoke.GetDnsSettings((DNS_SETTINGS*)&nativeSettings) != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        try
        {
            return (nativeSettings.SettingFlags & PInvoke.DNS_ENABLE_DDR) != 0;
        }
        finally
        {
            PInvoke.FreeDnsSettings((DNS_SETTINGS*)&nativeSettings);
        }
    }
}
