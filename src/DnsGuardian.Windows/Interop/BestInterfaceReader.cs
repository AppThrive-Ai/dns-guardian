using System.Net;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.Ndis;
using Windows.Win32.Networking.WinSock;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Asks Windows which adapter it would use to reach an address, with the documented IP
/// Helper function <c>GetBestInterfaceEx</c>. Read-only; needs no elevation; sends nothing.
/// </summary>
/// <remarks>
/// Used to tie a name-resolution rule to a connection: the rule names DNS servers, and
/// this says through which adapter Windows reaches them. Windows answers from its
/// routing table. For an address no tunnel claims it answers with the default
/// connection, which is the truth and is taken as such.
/// </remarks>
internal static class BestInterfaceReader
{
    /// <summary>Finds the adapter Windows would use to reach an address.</summary>
    /// <param name="address">An IPv4 or IPv6 address.</param>
    /// <returns>The adapter's interface GUID, or null when Windows gave no usable answer.</returns>
    internal static unsafe Guid? TryFindAdapterId(IPAddress address)
    {
        // The address in the form Windows' socket functions take it, built by .NET.
        SocketAddress socketAddress = new IPEndPoint(address, 0).Serialize();
        uint interfaceIndex;
        // Passed by reference, so Windows reads the whole address behind it, also the
        // longer IPv6 form.
        fixed (byte* socketAddressBytes = socketAddress.Buffer.Span)
        {
            if (PInvoke.GetBestInterfaceEx(in *(SOCKADDR*)socketAddressBytes, out interfaceIndex) != (uint)WIN32_ERROR.NO_ERROR)
            {
                return null;
            }
        }

        if (PInvoke.ConvertInterfaceIndexToLuid(interfaceIndex, out NET_LUID_LH interfaceLuid) != WIN32_ERROR.NO_ERROR
            || PInvoke.ConvertInterfaceLuidToGuid(interfaceLuid, out Guid adapterId) != WIN32_ERROR.NO_ERROR)
        {
            return null;
        }

        return adapterId;
    }
}
