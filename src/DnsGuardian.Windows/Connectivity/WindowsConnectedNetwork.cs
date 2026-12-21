using DnsGuardian.Core.Connectivity;
using Windows.Networking.Connectivity;

namespace DnsGuardian.Windows.Connectivity;

/// <summary>Which network Windows says an adapter is connected to.</summary>
public static class WindowsConnectedNetwork
{
    /// <summary>
    /// A digest of the saved name of the network connected on one adapter
    /// (<see cref="NetworkNameDigest"/>), or null when Windows lists no connection for it or
    /// gives no name. Reads Windows' connection profiles only; sends nothing.
    /// </summary>
    /// <param name="adapterId">The adapter's interface GUID.</param>
    public static string? TryReadDigest(Guid adapterId)
    {
        try
        {
            foreach (ConnectionProfile connectionProfile in NetworkInformation.GetConnectionProfiles())
            {
                if (connectionProfile.NetworkAdapter?.NetworkAdapterId == adapterId)
                {
                    return NetworkNameDigest.TryCompute(connectionProfile.ProfileName);
                }
            }

            return null;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
