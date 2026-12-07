using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Observation;

/// <summary>
/// Reads the DNS configuration of the network adapters Windows reports.
/// </summary>
/// <remarks>
/// A real operating-system boundary, replaced by a test double in unit tests.
/// Implementations are read-only and need no elevation.
/// </remarks>
public interface INetworkAdapterDnsReader
{
    /// <summary>Reads the current DNS configuration of all adapters.</summary>
    IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters();
}

/// <summary>
/// Reads computer-wide Windows policy settings that affect DNS.
/// </summary>
/// <remarks>A real operating-system boundary. Implementations are read-only and need no elevation.</remarks>
public interface ISystemDnsPolicyReader
{
    /// <summary>Reads the computer-wide policy setting for DNS over HTTPS.</summary>
    DnsOverHttpsSystemPolicy ReadDnsOverHttpsSystemPolicy();
}

/// <summary>
/// Signals that Windows DNS configuration may have changed.
/// </summary>
/// <remarks>
/// A real operating-system boundary. The signal is a hint to read again; it carries no
/// information about what changed and never authorizes a DNS change.
/// </remarks>
public interface IDnsConfigurationChangeNotifier
{
    /// <summary>Raised, possibly on a background thread and possibly in bursts, after a possible change.</summary>
    event EventHandler? DnsConfigurationMayHaveChanged;
}

/// <summary>
/// Observes Windows connectivity and DNS configuration, and observes again when Windows
/// signals a change.
/// </summary>
/// <remarks>
/// <para>
/// Strictly read-only. A change signal causes a fresh observation and nothing else. Nothing
/// here can change DNS, and a change signal is never treated as permission to (AGENTS.md,
/// "Network-change event rule").
/// </para>
/// <para>
/// The monitor does not own the three sources passed to it and does not dispose them.
/// </para>
/// </remarks>
public sealed class DnsObservationMonitor : IDisposable
{
    /// <summary>How long change signals must be quiet before the system is read again.</summary>
    public static readonly TimeSpan DefaultSettleInterval = TimeSpan.FromSeconds(2);

    /// <summary>The longest a continuous stream of signals may postpone the next read.</summary>
    public static readonly TimeSpan DefaultMaximumDelay = TimeSpan.FromSeconds(10);

    private readonly IWindowsConnectivityMonitor windowsConnectivityMonitor;
    private readonly INetworkAdapterDnsReader networkAdapterDnsReader;
    private readonly ISystemDnsPolicyReader systemDnsPolicyReader;
    private readonly IDnsConfigurationChangeNotifier dnsConfigurationChangeNotifier;
    private readonly TimeProvider timeProvider;
    private readonly ObservationDebouncer debouncer;
    private readonly Lock observationLock = new();
    private ObservationTrigger pendingTrigger;
    private bool hasPendingTrigger;

    /// <summary>Creates the monitor and starts listening for change signals.</summary>
    /// <param name="windowsConnectivityMonitor">The source of the connectivity state Windows reports.</param>
    /// <param name="networkAdapterDnsReader">Reads adapter DNS configuration.</param>
    /// <param name="systemDnsPolicyReader">Reads computer-wide DNS policy settings.</param>
    /// <param name="dnsConfigurationChangeNotifier">Signals possible DNS configuration changes.</param>
    /// <param name="timeProvider">The clock and timer source.</param>
    /// <param name="settleInterval">How long signals must be quiet before reading again.</param>
    /// <param name="maximumDelay">The longest a stream of signals may postpone reading again.</param>
    public DnsObservationMonitor(
        IWindowsConnectivityMonitor windowsConnectivityMonitor,
        INetworkAdapterDnsReader networkAdapterDnsReader,
        ISystemDnsPolicyReader systemDnsPolicyReader,
        IDnsConfigurationChangeNotifier dnsConfigurationChangeNotifier,
        TimeProvider timeProvider,
        TimeSpan settleInterval,
        TimeSpan maximumDelay)
    {
        ArgumentNullException.ThrowIfNull(windowsConnectivityMonitor);
        ArgumentNullException.ThrowIfNull(networkAdapterDnsReader);
        ArgumentNullException.ThrowIfNull(systemDnsPolicyReader);
        ArgumentNullException.ThrowIfNull(dnsConfigurationChangeNotifier);
        ArgumentNullException.ThrowIfNull(timeProvider);

        this.windowsConnectivityMonitor = windowsConnectivityMonitor;
        this.networkAdapterDnsReader = networkAdapterDnsReader;
        this.systemDnsPolicyReader = systemDnsPolicyReader;
        this.dnsConfigurationChangeNotifier = dnsConfigurationChangeNotifier;
        this.timeProvider = timeProvider;
        debouncer = new ObservationDebouncer(timeProvider, settleInterval, maximumDelay, ObserveAfterSignalsSettled);

        windowsConnectivityMonitor.WindowsNetworkStatusChanged += OnWindowsNetworkStatusChanged;
        dnsConfigurationChangeNotifier.DnsConfigurationMayHaveChanged += OnDnsConfigurationMayHaveChanged;
    }

    /// <summary>
    /// Raised after every observation, on the thread that made it (a timer thread for
    /// observations caused by change signals).
    /// </summary>
    public event EventHandler<DnsObservation>? ObservationMade;

    /// <summary>The number of Windows network status change signals received.</summary>
    public int WindowsNetworkStatusChangeCount { get; private set; }

    /// <summary>The number of DNS configuration change signals received.</summary>
    public int DnsConfigurationChangeSignalCount { get; private set; }

    /// <summary>Reads Windows now and raises <see cref="ObservationMade"/>.</summary>
    /// <param name="trigger">Why the observation is being made.</param>
    public DnsObservation ObserveNow(ObservationTrigger trigger)
    {
        DnsObservation observation;
        lock (observationLock)
        {
            // Connectivity is read first: it is the fact that decides how the rest is to be
            // interpreted (AGENTS.md, "Re-read Windows connectivity first").
            WindowsConnectivityState connectivityState = windowsConnectivityMonitor.ReadCurrentConnectivityState();

            List<ObservedNetworkAdapter> observedAdapters = [];
            foreach (NetworkAdapterDnsConfiguration adapterConfiguration in networkAdapterDnsReader.ReadAllAdapters())
            {
                observedAdapters.Add(new ObservedNetworkAdapter(adapterConfiguration, AdapterPolicy.Assess(adapterConfiguration)));
            }

            observation = new DnsObservation(
                timeProvider.GetUtcNow(),
                trigger,
                connectivityState,
                observedAdapters,
                systemDnsPolicyReader.ReadDnsOverHttpsSystemPolicy());
        }

        ObservationMade?.Invoke(this, observation);
        return observation;
    }

    /// <summary>
    /// Asks for an observation once things have settled, for a reason other than the two
    /// change signals the monitor listens to itself (for example the PC waking from sleep).
    /// Like every signal, this leads to a fresh read and nothing else. Safe to call from
    /// any thread.
    /// </summary>
    /// <param name="trigger">Why the observation is wanted.</param>
    public void ObserveAfterSettling(ObservationTrigger trigger)
    {
        lock (observationLock)
        {
            RememberTrigger(trigger);
        }

        debouncer.Signal();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        windowsConnectivityMonitor.WindowsNetworkStatusChanged -= OnWindowsNetworkStatusChanged;
        dnsConfigurationChangeNotifier.DnsConfigurationMayHaveChanged -= OnDnsConfigurationMayHaveChanged;
        debouncer.Dispose();
    }

    private void OnWindowsNetworkStatusChanged(object? sender, EventArgs eventArguments)
    {
        lock (observationLock)
        {
            WindowsNetworkStatusChangeCount++;
            RememberTrigger(ObservationTrigger.WindowsNetworkStatusChanged);
        }

        debouncer.Signal();
    }

    private void OnDnsConfigurationMayHaveChanged(object? sender, EventArgs eventArguments)
    {
        lock (observationLock)
        {
            DnsConfigurationChangeSignalCount++;
            RememberTrigger(ObservationTrigger.DnsConfigurationChangeSignal);
        }

        debouncer.Signal();
    }

    /// <summary>The first signal of a burst names the trigger for the observation that follows.</summary>
    private void RememberTrigger(ObservationTrigger trigger)
    {
        if (!hasPendingTrigger)
        {
            pendingTrigger = trigger;
            hasPendingTrigger = true;
        }
    }

    private void ObserveAfterSignalsSettled()
    {
        ObservationTrigger trigger;
        lock (observationLock)
        {
            trigger = pendingTrigger;
            hasPendingTrigger = false;
        }

        ObserveNow(trigger);
    }
}
