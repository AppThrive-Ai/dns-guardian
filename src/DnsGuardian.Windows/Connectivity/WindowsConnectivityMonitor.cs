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
