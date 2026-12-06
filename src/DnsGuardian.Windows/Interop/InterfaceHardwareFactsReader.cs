using DnsGuardian.Core.Adapters;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.NetworkManagement.Ndis;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Reads what Windows reports an adapter physically is, using the documented IP Helper
/// function <c>GetIfEntry2</c>. Read-only; needs no elevation.
/// </summary>
internal static class InterfaceHardwareFactsReader
{
    /// <summary>Reads the hardware facts of one adapter.</summary>
    /// <param name="adapterId">The adapter's interface GUID.</param>
    /// <returns>The facts, or null when Windows could not report them.</returns>
    internal static NetworkAdapterHardwareFacts? TryRead(Guid adapterId)
    {
        if (PInvoke.ConvertInterfaceGuidToLuid(adapterId, out NET_LUID_LH interfaceLuid) != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        MIB_IF_ROW2 interfaceRow = new() { InterfaceLuid = interfaceLuid };
        if (PInvoke.GetIfEntry2(ref interfaceRow) != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        return new NetworkAdapterHardwareFacts(
            ConvertInterfaceType(interfaceRow.Type),
            interfaceRow.InterfaceAndOperStatusFlags.HardwareInterface,
            interfaceRow.InterfaceAndOperStatusFlags.ConnectorPresent,
            interfaceRow.PhysicalMediumType == NDIS_PHYSICAL_MEDIUM.NdisPhysicalMediumBluetooth);
    }

    /// <summary>Maps the interface type number Windows reports to the kinds DNS Guardian distinguishes.</summary>
    internal static AdapterInterfaceKind ConvertInterfaceType(uint interfaceType)
    {
        return interfaceType switch
        {
            PInvoke.IF_TYPE_ETHERNET_CSMACD => AdapterInterfaceKind.Ethernet,
            PInvoke.IF_TYPE_IEEE80211 => AdapterInterfaceKind.Wifi,
            PInvoke.IF_TYPE_WWANPP or PInvoke.IF_TYPE_WWANPP2 => AdapterInterfaceKind.MobileBroadband,
            PInvoke.IF_TYPE_PPP => AdapterInterfaceKind.PointToPoint,
            PInvoke.IF_TYPE_TUNNEL => AdapterInterfaceKind.Tunnel,
            PInvoke.IF_TYPE_SOFTWARE_LOOPBACK => AdapterInterfaceKind.Loopback,
            _ => AdapterInterfaceKind.Other,
        };
    }
}
