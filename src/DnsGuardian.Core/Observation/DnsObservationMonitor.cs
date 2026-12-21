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

    /// <summary>
    /// Reads the name-resolution rules in effect that send names to DNS servers, from
    /// policy or, when policy sets none, from this PC. A reader that cannot tell
    /// returns none: nothing is then said about rules.
    /// </summary>
    IReadOnlyList<NameResolutionRule> ReadNameResolutionRules() => [];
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
/// Strictly read-only. A change signal causes fresh observations and nothing else. Nothing
/// here can change DNS, and a change signal is never treated as permission to (AGENTS.md,
/// "Network-change event rule").
/// </para>
/// <para>
/// A burst of signals leads to two reads. The first signal is followed at once by an early
/// read, raised as <see cref="EarlyObservationMade"/>, so that what the user sees is
/// current within a moment. Windows writes one change in several steps, so an early read
/// can catch settings half-written: it is for display only. Once the signals have been
/// quiet for the settle interval a second read is raised as <see cref="ObservationMade"/>.
/// Only that one may be compared, recorded, or lead to a notification.
/// </para>
/// <para>
/// The monitor does not own the three sources passed to it and does not dispose them.
/// </para>
/// </remarks>
public sealed class DnsObservationMonitor : IDisposable
{
    /// <summary>How long change signals must be quiet before the system is read again.</summary>
    public static readonly TimeSpan DefaultSettleInterval = TimeSpan.FromSeconds(1);

    /// <summary>The longest a continuous stream of signals may postpone the next read.</summary>
    public static readonly TimeSpan DefaultMaximumDelay = TimeSpan.FromSeconds(4);

    private readonly IWindowsConnectivityMonitor windowsConnectivityMonitor;
    private readonly INetworkAdapterDnsReader networkAdapterDnsReader;
    private readonly ISystemDnsPolicyReader systemDnsPolicyReader;
    private readonly IDnsConfigurationChangeNotifier dnsConfigurationChangeNotifier;
    private readonly TimeProvider timeProvider;
    private readonly ObservationDebouncer debouncer;

    // Runs the early read off the thread that delivered the signal: that thread belongs to
    // Windows' notification, and reading connectivity from inside its own callback is not safe.
    private readonly ITimer earlyObservationTimer;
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
        earlyObservationTimer = timeProvider.CreateTimer(_ => ObserveEarly(), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

        windowsConnectivityMonitor.WindowsNetworkStatusChanged += OnWindowsNetworkStatusChanged;
        dnsConfigurationChangeNotifier.DnsConfigurationMayHaveChanged += OnDnsConfigurationMayHaveChanged;
    }

    /// <summary>
    /// Raised after every observation that may be relied on: one asked for directly, or the
    /// one made after change signals settled. Raised on the thread that made it (a timer
    /// thread for observations caused by change signals).
    /// </summary>
    public event EventHandler<DnsObservation>? ObservationMade;

    /// <summary>
    /// Raised on a timer thread directly after the first change signal of a burst.
    /// For display only: the settings may be half-written. An <see cref="ObservationMade"/>
    /// always follows once the signals settle.
    /// </summary>
    public event EventHandler<DnsObservation>? EarlyObservationMade;

    /// <summary>The number of Windows network status change signals received.</summary>
    public int WindowsNetworkStatusChangeCount { get; private set; }

    /// <summary>The number of DNS configuration change signals received.</summary>
    public int DnsConfigurationChangeSignalCount { get; private set; }

    /// <summary>Reads Windows now and raises <see cref="ObservationMade"/>.</summary>
    /// <param name="trigger">Why the observation is being made.</param>
    public DnsObservation ObserveNow(ObservationTrigger trigger)
    {
        DnsObservation observation = ReadWindows(trigger);
        ObservationMade?.Invoke(this, observation);
        return observation;
    }

    private DnsObservation ReadWindows(ObservationTrigger trigger)
    {
        DnsObservation observation;
        lock (observationLock)
        {
            // Connectivity is read first: it is the fact that decides how the rest is to be
            // interpreted (AGENTS.md, "Re-read Windows connectivity first").
            WindowsConnectivityState connectivityState = windowsConnectivityMonitor.ReadCurrentConnectivityState();

            // What Windows says about each connection separately. An adapter it gives
            // no answer for stays "not reported": nothing is guessed from the others.
            IReadOnlyList<AdapterConnectivityReport> adapterConnectivityReports = windowsConnectivityMonitor.ReadAdapterConnectivity();

            List<ObservedNetworkAdapter> observedAdapters = [];
            foreach (NetworkAdapterDnsConfiguration adapterConfiguration in networkAdapterDnsReader.ReadAllAdapters())
            {
                AdapterConnectivityReport? connectivityReport = adapterConnectivityReports
                    .FirstOrDefault(report => report.AdapterId == adapterConfiguration.AdapterId);
                AdapterInternetAccess internetAccess = connectivityReport?.ConnectivityLevel switch
                {
                    null => AdapterInternetAccess.NotReported,
                    WindowsConnectivityLevel.InternetAccess => AdapterInternetAccess.InternetAccess,
                    WindowsConnectivityLevel.ConstrainedInternetAccess => AdapterInternetAccess.LimitedInternetAccess,
                    _ => AdapterInternetAccess.NoInternetAccess,
                };

                observedAdapters.Add(new ObservedNetworkAdapter(
                    adapterConfiguration,
                    AdapterPolicy.Assess(adapterConfiguration),
                    internetAccess,
                    connectivityReport?.IsPreferredForInternet ?? false)
                {
                    NetworkNameDigest = connectivityReport?.NetworkNameDigest,
                });
            }

            observation = new DnsObservation(
                timeProvider.GetUtcNow(),
                trigger,
                connectivityState,
                observedAdapters,
                systemDnsPolicyReader.ReadDnsOverHttpsSystemPolicy())
            {
                NameResolutionRules = systemDnsPolicyReader.ReadNameResolutionRules(),
            };
        }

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
        OnSignal(trigger);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        windowsConnectivityMonitor.WindowsNetworkStatusChanged -= OnWindowsNetworkStatusChanged;
        dnsConfigurationChangeNotifier.DnsConfigurationMayHaveChanged -= OnDnsConfigurationMayHaveChanged;
        debouncer.Dispose();
        earlyObservationTimer.Dispose();
    }

    private void OnWindowsNetworkStatusChanged(object? sender, EventArgs eventArguments)
    {
        lock (observationLock)
        {
            WindowsNetworkStatusChangeCount++;
        }

        OnSignal(ObservationTrigger.WindowsNetworkStatusChanged);
    }

    private void OnDnsConfigurationMayHaveChanged(object? sender, EventArgs eventArguments)
    {
        lock (observationLock)
        {
            DnsConfigurationChangeSignalCount++;
        }

        OnSignal(ObservationTrigger.DnsConfigurationChangeSignal);
    }

    /// <summary>
    /// The first signal of a burst names the trigger for the observations that follow and
    /// starts the early read. Every signal postpones the settled read.
    /// </summary>
    private void OnSignal(ObservationTrigger trigger)
    {
        bool isFirstSignalOfBurst;
        lock (observationLock)
        {
            isFirstSignalOfBurst = !hasPendingTrigger;
            if (isFirstSignalOfBurst)
            {
                pendingTrigger = trigger;
                hasPendingTrigger = true;
            }
        }

        if (isFirstSignalOfBurst)
        {
            earlyObservationTimer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }

        debouncer.Signal();
    }

    private void ObserveEarly()
    {
        ObservationTrigger trigger;
        lock (observationLock)
        {
            // The settled read already happened: there is nothing early left to show.
            if (!hasPendingTrigger)
            {
                return;
            }

            trigger = pendingTrigger;
        }

        EarlyObservationMade?.Invoke(this, ReadWindows(trigger));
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
