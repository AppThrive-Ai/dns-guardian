namespace DnsGuardian.Core.Connectivity;

/// <summary>
/// Exposes the connectivity state that Windows itself reports.
/// </summary>
/// <remarks>
/// This interface exists because it is a real operating-system boundary: unit tests replace
/// it with a test double. Implementations must only relay what Windows reports and must not
/// probe the Internet themselves.
/// </remarks>
public interface IWindowsConnectivityMonitor
{
    /// <summary>
    /// Raised when Windows signals that network status changed. The event carries no state:
    /// handlers must call <see cref="ReadCurrentConnectivityState"/> to observe the new state.
    /// A change event is a trigger to observe and reevaluate. It never authorizes a DNS change.
    /// </summary>
    event EventHandler? WindowsNetworkStatusChanged;

    /// <summary>Reads the connectivity state Windows reports right now.</summary>
    WindowsConnectivityState ReadCurrentConnectivityState();

    /// <summary>
    /// Reads what Windows reports for each connection separately: its connectivity level,
    /// and which one Windows prefers for Internet traffic. An adapter Windows gives no
    /// answer for is simply not in the list. The default is an empty list: nothing
    /// reported.
    /// </summary>
    IReadOnlyList<AdapterConnectivityReport> ReadAdapterConnectivity() => [];
}
