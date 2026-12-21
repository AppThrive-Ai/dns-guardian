using DnsGuardian.Core.Connectivity;
using Windows.Networking.Connectivity;

namespace DnsGuardian.Windows.Connectivity;

/// <summary>
/// Relays the connectivity state that Windows reports, using the native
/// <c>Windows.Networking.Connectivity.NetworkInformation</c> API and its change notification.
/// </summary>
/// <remarks>
/// This class deliberately contains no reachability logic of its own: no pings, no HTTP
/// probes, no DNS lookups. Windows already decides whether the machine has Internet access
/// (including captive-portal detection) and DNS Guardian must not compete with it
/// (PRD sections 3, 5 and 6A). Reading this state needs no elevation.
/// </remarks>
public sealed class WindowsConnectivityMonitor : IWindowsConnectivityMonitor, IDisposable
{
    private bool isDisposed;

    /// <summary>Starts listening for Windows network status changes.</summary>
    public WindowsConnectivityMonitor()
    {
        NetworkInformation.NetworkStatusChanged += OnWindowsNetworkStatusChanged;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Windows raises this on a thread-pool thread and often several times for one physical
    /// change. Callers are responsible for debouncing and for marshalling to the UI thread.
    /// </remarks>
    public event EventHandler? WindowsNetworkStatusChanged;

    /// <inheritdoc />
    public WindowsConnectivityState ReadCurrentConnectivityState()
    {
        // GetInternetConnectionProfile returns null when no connection currently provides
        // (or could provide) Internet access. Windows documents that case as "no connectivity".
        ConnectionProfile? internetConnectionProfile = NetworkInformation.GetInternetConnectionProfile();

        WindowsConnectivityLevel connectivityLevel = internetConnectionProfile is null
            ? WindowsConnectivityLevel.None
            : ConvertConnectivityLevel(internetConnectionProfile.GetNetworkConnectivityLevel());

        return new WindowsConnectivityState(connectivityLevel, DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    /// <remarks>
    /// From the same Windows report as the state of the PC as a whole: one connection
    /// profile per connected network, each with the level Windows worked out for it.
    /// Nothing is sent anywhere to find it out. When Windows cannot list the profiles
    /// the result is empty, and every connection is then shown as "not reported".
    /// </remarks>
    public IReadOnlyList<AdapterConnectivityReport> ReadAdapterConnectivity()
    {
        try
        {
            Guid? preferredAdapterId = NetworkInformation.GetInternetConnectionProfile()?.NetworkAdapter?.NetworkAdapterId;

            Dictionary<Guid, (WindowsConnectivityLevel Level, string? NameDigest)> connectionByAdapter = [];
            foreach (ConnectionProfile connectionProfile in NetworkInformation.GetConnectionProfiles())
            {
                Guid? adapterId = connectionProfile.NetworkAdapter?.NetworkAdapterId;
                if (adapterId is null)
                {
                    continue;
                }

                // Should Windows list two profiles for one adapter, the better level is
                // the one the connection has.
                WindowsConnectivityLevel level = ConvertConnectivityLevel(connectionProfile.GetNetworkConnectivityLevel());
                if (!connectionByAdapter.TryGetValue(adapterId.Value, out (WindowsConnectivityLevel Level, string? NameDigest) known) || level > known.Level)
                {
                    connectionByAdapter[adapterId.Value] = (level, NetworkNameDigest.TryCompute(connectionProfile.ProfileName));
                }
            }

            return connectionByAdapter
                .Select(entry => new AdapterConnectivityReport(entry.Key, entry.Value.Level, entry.Key == preferredAdapterId, entry.Value.NameDigest))
                .ToList();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return [];
        }
    }

    /// <summary>Stops listening for Windows network status changes.</summary>
    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }

        NetworkInformation.NetworkStatusChanged -= OnWindowsNetworkStatusChanged;
        isDisposed = true;
    }

    /// <summary>
    /// Maps the Windows enumeration to the Core enumeration by name. A value Windows adds in
    /// the future is treated as <see cref="WindowsConnectivityLevel.None"/> so that an
    /// unrecognized state can never be mistaken for normal Internet access.
    /// </summary>
    internal static WindowsConnectivityLevel ConvertConnectivityLevel(NetworkConnectivityLevel windowsConnectivityLevel)
    {
        return windowsConnectivityLevel switch
        {
            NetworkConnectivityLevel.InternetAccess => WindowsConnectivityLevel.InternetAccess,
            NetworkConnectivityLevel.ConstrainedInternetAccess => WindowsConnectivityLevel.ConstrainedInternetAccess,
            NetworkConnectivityLevel.LocalAccess => WindowsConnectivityLevel.LocalAccess,
            _ => WindowsConnectivityLevel.None,
        };
    }

    private void OnWindowsNetworkStatusChanged(object? sender)
    {
        WindowsNetworkStatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
