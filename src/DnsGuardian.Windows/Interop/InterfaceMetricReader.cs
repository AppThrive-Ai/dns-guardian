using System.Net.Sockets;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.NetworkManagement.Ndis;
using Windows.Win32.Networking.WinSock;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Reads the interface metric Windows holds for an adapter, using the documented IP
/// Helper function <c>GetIpInterfaceEntry</c>. Read-only; needs no elevation.
/// </summary>
/// <remarks>
/// Windows puts the DNS servers of the adapter with the lowest interface metric first
/// (what <c>Get-NetIPInterface</c> shows as InterfaceMetric). DNS Guardian reads it only
/// to say which connection's DNS servers come first. It never sets a metric.
/// </remarks>
internal static class InterfaceMetricReader
{
    /// <summary>Reads one adapter's interface metric for IPv4 or IPv6.</summary>
    /// <param name="adapterId">The adapter's interface GUID.</param>
    /// <param name="addressFamily"><see cref="AddressFamily.InterNetwork"/> or <see cref="AddressFamily.InterNetworkV6"/>.</param>
    /// <returns>The metric, or null when Windows could not report it, as for a family the adapter does not carry.</returns>
    internal static uint? TryRead(Guid adapterId, AddressFamily addressFamily)
    {
        if (PInvoke.ConvertInterfaceGuidToLuid(adapterId, out NET_LUID_LH interfaceLuid) != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        MIB_IPINTERFACE_ROW interfaceRow = new()
        {
            Family = addressFamily == AddressFamily.InterNetworkV6 ? ADDRESS_FAMILY.AF_INET6 : ADDRESS_FAMILY.AF_INET,
            InterfaceLuid = interfaceLuid,
        };

        return PInvoke.GetIpInterfaceEntry(ref interfaceRow) == WIN32_ERROR.NO_ERROR ? interfaceRow.Metric : null;
    }
}
