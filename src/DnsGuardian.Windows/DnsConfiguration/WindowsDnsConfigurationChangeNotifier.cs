using DnsGuardian.Windows.Interop;
using Microsoft.Win32;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Signals that the Windows DNS client configuration may have changed.
/// </summary>
/// <remarks>
/// <para>
/// Windows network-status notifications do not fire when only the DNS servers or DoH settings
/// of a connected adapter are edited. Windows persists those settings under the registry keys
/// watched here, so a change notification on them is the event-driven (non-polling) trigger
/// for drift detection (PRD section 14B).
/// </para>
/// <para>
/// The signal is a hint, not a fact: unrelated values such as DHCP lease times live under the
/// same keys. Callers must re-read the configuration and compare it with the last observation
/// before concluding anything. The signal carries no information about who made the change,
/// and it never authorizes changing DNS.
/// </para>
/// <para>Runs unelevated: the keys are opened read-only.</para>
/// </remarks>
public sealed class WindowsDnsConfigurationChangeNotifier : DnsGuardian.Core.Observation.IDnsConfigurationChangeNotifier, IDisposable
{
    /// <summary>Registry keys (under HKEY_LOCAL_MACHINE) where Windows stores per-adapter DNS configuration and name-resolution rules.</summary>
    internal static readonly IReadOnlyList<string> WatchedRegistryKeyPaths =
    [
        @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces",
        @"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces",
        @"SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters",

        // The two places Windows keeps name-resolution rules, set on this PC and set by
        // policy, each watched at the key above its "DnsPolicyConfig": that key is absent
        // until a first rule exists, and a rule for every name changes who is asked
        // first, so its appearing must be noticed without Check again (request 12). The
        // policy key is itself absent on a PC without DNS policy; rules set by policy
        // are then noticed at the next network change, Check again or start.
        @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters",
        @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient",
    ];

    private readonly List<RegistryKeyChangeWatcher> registryWatchers = [];

    /// <summary>Starts watching the DNS configuration registry keys.</summary>
    public WindowsDnsConfigurationChangeNotifier()
    {
        foreach (string registryKeyPath in WatchedRegistryKeyPaths)
        {
            // A key can be absent (for example when IPv6 is not installed). That is not an
            // error; there is simply nothing to watch there.
            RegistryKey? registryKey = Registry.LocalMachine.OpenSubKey(registryKeyPath, writable: false);
            if (registryKey is null)
            {
                continue;
            }

            RegistryKeyChangeWatcher registryWatcher;
            try
            {
                registryWatcher = new RegistryKeyChangeWatcher(registryKey);
            }
            catch (InvalidOperationException)
            {
                // This key cannot be watched. The other keys still can; WatchedKeyCount and
                // HasLostNotifications tell the caller how much coverage remains.
                HasLostNotifications = true;
                continue;
            }

            registryWatcher.Changed += OnWatchedRegistryKeyChanged;
            registryWatcher.NotificationsLost += (_, _) => HasLostNotifications = true;
            registryWatchers.Add(registryWatcher);
        }
    }

    /// <summary>
    /// Raised on a thread-pool thread, possibly many times for one logical change.
    /// Callers debounce, then re-read and compare the configuration.
    /// </summary>
    public event EventHandler? DnsConfigurationMayHaveChanged;

    /// <summary>
    /// True when at least one watched key can no longer report changes. The change signal is
    /// then incomplete, and callers must re-read the configuration at other moments (network
    /// status changes, the window opening) rather than rely on it.
    /// </summary>
    public bool HasLostNotifications { get; private set; }

    /// <summary>The number of registry keys being watched. Zero means no change signal is available.</summary>
    public int WatchedKeyCount => registryWatchers.Count;

    /// <summary>Stops watching.</summary>
    public void Dispose()
    {
        foreach (RegistryKeyChangeWatcher registryWatcher in registryWatchers)
        {
            registryWatcher.Changed -= OnWatchedRegistryKeyChanged;
            registryWatcher.Dispose();
        }

        registryWatchers.Clear();
    }

    private void OnWatchedRegistryKeyChanged(object? sender, EventArgs eventArguments)
    {
        DnsConfigurationMayHaveChanged?.Invoke(this, EventArgs.Empty);
    }
}
