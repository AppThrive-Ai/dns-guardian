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
            // Windows lists saved profiles "active or otherwise", so the first one for an
            // adapter may be a network that is not connected. The connected one is the one
            // with the best connectivity level, as WindowsConnectivityMonitor chooses.
            string? digestOfBestProfile = null;
            WindowsConnectivityLevel bestLevel = WindowsConnectivityLevel.None;
            foreach (ConnectionProfile connectionProfile in NetworkInformation.GetConnectionProfiles())
            {
                if (connectionProfile.NetworkAdapter?.NetworkAdapterId != adapterId)
                {
                    continue;
                }

                WindowsConnectivityLevel level = WindowsConnectivityMonitor.ConvertConnectivityLevel(connectionProfile.GetNetworkConnectivityLevel());
                if (level > bestLevel)
                {
                    bestLevel = level;
                    digestOfBestProfile = NetworkNameDigest.TryCompute(connectionProfile.ProfileName);
                }
            }

            return digestOfBestProfile;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>
    /// The saved name of the network whose name gives <paramref name="networkNameDigest"/>,
    /// looked up among the profiles Windows keeps, or null when Windows keeps none that does.
    /// Reads Windows' connection profiles only. The name is for one message and is never stored.
    /// </summary>
    /// <param name="networkNameDigest">A digest made by <see cref="NetworkNameDigest"/>.</param>
    public static string? TryFindSavedName(string networkNameDigest)
    {
        try
        {
            foreach (ConnectionProfile connectionProfile in NetworkInformation.GetConnectionProfiles())
            {
                if (NetworkNameDigest.TryCompute(connectionProfile.ProfileName) == networkNameDigest)
                {
                    return connectionProfile.ProfileName;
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
