using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.ElevatedHelper;

namespace DnsGuardian.Windows.Tests;

/// <summary>Which member of <see cref="IPrivilegedDnsEnvironment"/> was called.</summary>
internal enum FakeEnvironmentCallKind
{
    ReadAllAdapters,
    ReadSettings,
    WriteSettings,
    LoadSnapshot,
    SaveSnapshot,
}

/// <summary>One call the privileged code made, in the order it was made.</summary>
/// <param name="Kind">Which member was called.</param>
/// <param name="AdapterId">The adapter read or written, for the two per-adapter calls.</param>
/// <param name="IncludedNetworkProfile">For a read: whether the connected network's setting was asked for.</param>
/// <param name="Settings">The settings the caller asked to write.</param>
/// <param name="Snapshot">The snapshot the caller asked to save.</param>
internal sealed record FakeEnvironmentCall(
    FakeEnvironmentCallKind Kind,
    Guid? AdapterId = null,
    AdapterDnsSettings? Settings = null,
    DnsSettingsSnapshot? Snapshot = null,
    bool IncludedNetworkProfile = false);

/// <summary>
/// An in-memory stand-in for Windows' adapters, their DNS settings, and the snapshot file.
/// </summary>
/// <remarks>
/// SAFETY: this is the only <see cref="IPrivilegedDnsEnvironment"/> tests may use. It touches
/// no real adapter and no real file, so the rollback rules can be exercised, including their
/// failure paths, without changing any setting of the machine the tests run on.
/// </remarks>
internal sealed class FakePrivilegedDnsEnvironment : IPrivilegedDnsEnvironment
{
    // The helper session runs on thread-pool threads while the test thread inspects the fake.
    private readonly Lock stateLock = new();

    private readonly List<NetworkAdapterDnsConfiguration> adapters = [];
    private readonly Dictionary<Guid, AdapterDnsSettings> currentSettingsByAdapterId = [];
    private readonly List<FakeEnvironmentCall> callLog = [];

    private readonly HashSet<Guid> adaptersWithUnreadableSettings = [];
    private readonly HashSet<Guid> adaptersRefusingEveryWrite = [];
    private readonly Dictionary<Guid, HashSet<int>> refusedWriteNumbersByAdapterId = [];
    private readonly HashSet<Guid> adaptersIgnoringAcceptedWrites = [];
    private readonly Dictionary<Guid, int> writeAttemptCountByAdapterId = [];
    private readonly HashSet<Guid> adaptersKeepingTheirNetworkPartOnWrites = [];

    private DnsSettingsSnapshot storedSnapshot = DnsSettingsSnapshot.Empty;
    private DateTimeOffset utcNow = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The message a refused write returns, so tests can recognize it in a result's detail.</summary>
    internal const string RefusedWriteMessage = "The fake adapter refused the settings.";

    /// <summary>When false, loading the snapshot returns null, as an untrusted or unreadable file does.</summary>
    internal bool CanSnapshotBeLoaded { get; set; } = true;

    /// <summary>When false, saving the snapshot returns false and the stored snapshot stays as it was.</summary>
    internal bool CanSnapshotBeSaved { get; set; } = true;

    /// <inheritdoc />
    public string AppVersion => "0.1.0-test";

    /// <inheritdoc />
    public DateTimeOffset UtcNow
    {
        get
        {
            lock (stateLock)
            {
                return utcNow;
            }
        }
    }

    /// <summary>The content of the fake snapshot file.</summary>
    internal DnsSettingsSnapshot StoredSnapshot
    {
        get
        {
            lock (stateLock)
            {
                return storedSnapshot;
            }
        }

        set
        {
            lock (stateLock)
            {
                storedSnapshot = value;
            }
        }
    }

    /// <summary>Every call made so far, oldest first.</summary>
    internal IReadOnlyList<FakeEnvironmentCall> CallLog
    {
        get
        {
            lock (stateLock)
            {
                return callLog.ToList();
            }
        }
    }

    /// <summary>The adapters a write was attempted on, in order, whether or not the write was accepted.</summary>
    internal IReadOnlyList<Guid> AdapterIdsOfWriteAttempts => CallLog
        .Where(call => call.Kind == FakeEnvironmentCallKind.WriteSettings)
        .Select(call => call.AdapterId!.Value)
        .ToList();

    /// <summary>Every snapshot the caller asked to save, in order, whether or not saving worked.</summary>
    internal IReadOnlyList<DnsSettingsSnapshot> SnapshotsOfSaveAttempts => CallLog
        .Where(call => call.Kind == FakeEnvironmentCallKind.SaveSnapshot)
        .Select(call => call.Snapshot!)
        .ToList();

    /// <summary>An active hardware Wi-Fi adapter: a management candidate.</summary>
    internal Guid AddActiveHardwareWifiAdapter(string adapterDisplayName, AdapterDnsSettings currentSettings)
    {
        NetworkAdapterHardwareFacts hardwareFacts = new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

        // Windows always has a setting for the connected network of a Wi-Fi adapter, if only
        // an empty one, so a Wi-Fi adapter without one given starts with an empty one.
        return AddAdapter(adapterDisplayName, hardwareFacts, isOperational: true, currentSettings with { NetworkProfile = currentSettings.NetworkProfile ?? AdapterDnsSettings.Automatic });
    }

    /// <summary>An active hardware Ethernet adapter: a management candidate.</summary>
    internal Guid AddActiveHardwareEthernetAdapter(string adapterDisplayName, AdapterDnsSettings currentSettings)
    {
        NetworkAdapterHardwareFacts hardwareFacts = new(AdapterInterfaceKind.Ethernet, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);
        return AddAdapter(adapterDisplayName, hardwareFacts, isOperational: true, currentSettings);
    }

    /// <summary>A hardware Ethernet adapter with no cable: not a management candidate.</summary>
    internal Guid AddDisconnectedHardwareEthernetAdapter(string adapterDisplayName, AdapterDnsSettings currentSettings)
    {
        NetworkAdapterHardwareFacts hardwareFacts = new(AdapterInterfaceKind.Ethernet, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);
        return AddAdapter(adapterDisplayName, hardwareFacts, isOperational: false, currentSettings);
    }

    /// <summary>An active tunnel adapter, as a VPN creates: not a management candidate.</summary>
    internal Guid AddActiveVpnTunnelAdapter(string adapterDisplayName, AdapterDnsSettings currentSettings)
    {
        NetworkAdapterHardwareFacts hardwareFacts = new(AdapterInterfaceKind.Tunnel, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);
        return AddAdapter(adapterDisplayName, hardwareFacts, isOperational: true, currentSettings);
    }

    /// <summary>
    /// An active software adapter that calls itself Ethernet, as Hyper-V and WSL create: not
    /// a management candidate.
    /// </summary>
    internal Guid AddActiveVirtualEthernetAdapter(string adapterDisplayName, AdapterDnsSettings currentSettings)
    {
        NetworkAdapterHardwareFacts hardwareFacts = new(AdapterInterfaceKind.Ethernet, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);
        return AddAdapter(adapterDisplayName, hardwareFacts, isOperational: true, currentSettings);
    }

    /// <summary>Adds an adapter with the given facts and returns its identifier.</summary>
    internal Guid AddAdapter(string adapterDisplayName, NetworkAdapterHardwareFacts? hardwareFacts, bool isOperational, AdapterDnsSettings currentSettings)
    {
        Guid adapterId = Guid.NewGuid();
        NetworkAdapterDnsConfiguration adapter = new(
            adapterId,
            adapterDisplayName,
            AdapterDescription: adapterDisplayName + " (fake adapter)",
            AdapterTypeName: hardwareFacts?.InterfaceKind.ToString() ?? "Unknown",
            isOperational,
            currentSettings.Ipv4Servers,
            currentSettings.Ipv6Servers,
            DescribeSource(currentSettings.Ipv4Servers.Count),
            DescribeSource(currentSettings.Ipv6Servers.Count),
            currentSettings.DnsOverHttpsServerSettings,
            hardwareFacts);

        lock (stateLock)
        {
            adapters.Add(adapter);
            currentSettingsByAdapterId[adapterId] = currentSettings;
        }

        return adapterId;
    }

    /// <summary>Removes an adapter, as when a USB network adapter is unplugged.</summary>
    internal void RemoveAdapter(Guid adapterId)
    {
        lock (stateLock)
        {
            adapters.RemoveAll(adapter => adapter.AdapterId == adapterId);
            currentSettingsByAdapterId.Remove(adapterId);
        }
    }

    /// <summary>What the adapter is set to right now.</summary>
    internal AdapterDnsSettings GetCurrentSettings(Guid adapterId)
    {
        lock (stateLock)
        {
            return currentSettingsByAdapterId[adapterId];
        }
    }

    /// <summary>Moves the fake clock forward, so that later snapshot entries are newer.</summary>
    internal void AdvanceClock(TimeSpan duration)
    {
        lock (stateLock)
        {
            utcNow += duration;
        }
    }

    /// <summary>Reading this adapter's settings returns null from now on.</summary>
    internal void MakeSettingsUnreadable(Guid adapterId)
    {
        lock (stateLock)
        {
            adaptersWithUnreadableSettings.Add(adapterId);
        }
    }

    /// <summary>Every write to this adapter is refused from now on, and changes nothing.</summary>
    internal void RefuseEveryWrite(Guid adapterId)
    {
        lock (stateLock)
        {
            adaptersRefusingEveryWrite.Add(adapterId);
        }
    }

    /// <summary>
    /// Only the given write to this adapter is refused. Writes are counted per adapter from 1
    /// over the lifetime of the fake, so a later rollback write can be chosen to fail.
    /// </summary>
    internal void RefuseWriteNumber(Guid adapterId, int oneBasedWriteNumber)
    {
        lock (stateLock)
        {
            if (!refusedWriteNumbersByAdapterId.TryGetValue(adapterId, out HashSet<int>? refusedWriteNumbers))
            {
                refusedWriteNumbers = [];
                refusedWriteNumbersByAdapterId[adapterId] = refusedWriteNumbers;
            }

            refusedWriteNumbers.Add(oneBasedWriteNumber);
        }
    }

    /// <summary>
    /// Writes to this adapter report success from now on but the settings stay as they are,
    /// which only reading back can detect.
    /// </summary>
    internal void AcceptWritesWithoutApplyingThem(Guid adapterId)
    {
        lock (stateLock)
        {
            adaptersIgnoringAcceptedWrites.Add(adapterId);
        }
    }

    /// <summary>
    /// Writes to this adapter change its own list but report success without changing the
    /// connected network's list, which only reading the network's list back can detect.
    /// </summary>
    internal void AcceptWritesWithoutApplyingTheNetworkPart(Guid adapterId)
    {
        lock (stateLock)
        {
            adaptersKeepingTheirNetworkPartOnWrites.Add(adapterId);
        }
    }

    /// <summary>The digest of the Wi-Fi network every Wi-Fi adapter is connected to; null when Windows names none.</summary>
    internal string? ConnectedNetworkDigest { get; set; }

    /// <summary>The saved Wi-Fi network names Windows keeps, by the digest of each.</summary>
    internal Dictionary<string, string> SavedNetworkNamesByDigest { get; } = [];

    /// <inheritdoc />
    public string? TryFindSavedNetworkName(string networkNameDigest)
    {
        lock (stateLock)
        {
            return SavedNetworkNamesByDigest.GetValueOrDefault(networkNameDigest);
        }
    }

    /// <inheritdoc />
    public string? TryReadConnectedNetworkDigest(Guid adapterId)
    {
        lock (stateLock)
        {
            return ConnectedNetworkDigest;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters()
    {
        lock (stateLock)
        {
            callLog.Add(new FakeEnvironmentCall(FakeEnvironmentCallKind.ReadAllAdapters));
            return adapters.ToList();
        }
    }

    /// <inheritdoc />
    public AdapterDnsSettings? TryReadSettings(Guid adapterId, bool includeNetworkProfile)
    {
        lock (stateLock)
        {
            callLog.Add(new FakeEnvironmentCall(FakeEnvironmentCallKind.ReadSettings, adapterId, IncludedNetworkProfile: includeNetworkProfile));

            if (adaptersWithUnreadableSettings.Contains(adapterId))
            {
                return null;
            }

            AdapterDnsSettings? currentSettings = currentSettingsByAdapterId.GetValueOrDefault(adapterId);
            return includeNetworkProfile || currentSettings is null ? currentSettings : currentSettings with { NetworkProfile = null };
        }
    }

    /// <inheritdoc />
    public string? TryWriteSettings(Guid adapterId, AdapterDnsSettings settings)
    {
        lock (stateLock)
        {
            callLog.Add(new FakeEnvironmentCall(FakeEnvironmentCallKind.WriteSettings, adapterId, settings));

            int writeNumber = writeAttemptCountByAdapterId.GetValueOrDefault(adapterId) + 1;
            writeAttemptCountByAdapterId[adapterId] = writeNumber;

            bool isThisWriteRefused =
                adaptersRefusingEveryWrite.Contains(adapterId)
                || (refusedWriteNumbersByAdapterId.TryGetValue(adapterId, out HashSet<int>? refusedWriteNumbers) && refusedWriteNumbers.Contains(writeNumber));
            if (isThisWriteRefused)
            {
                return RefusedWriteMessage;
            }

            if (!currentSettingsByAdapterId.TryGetValue(adapterId, out AdapterDnsSettings? settingsBeforeWrite))
            {
                return "The fake has no such adapter.";
            }

            // The real environment refuses malformed settings before calling Windows.
            string? settingsProblem = settings.FindProblem();
            if (settingsProblem is not null)
            {
                return "The settings were refused before anything was changed: " + settingsProblem;
            }

            if (!adaptersIgnoringAcceptedWrites.Contains(adapterId))
            {
                // As in Windows, settings without a network part leave the network's own
                // setting as it is, and a network part replaces it.
                currentSettingsByAdapterId[adapterId] = settings.NetworkProfile is null || adaptersKeepingTheirNetworkPartOnWrites.Contains(adapterId)
                    ? settings with { NetworkProfile = settingsBeforeWrite.NetworkProfile }
                    : settings;
            }

            return null;
        }
    }

    /// <inheritdoc />
    public DnsSettingsSnapshot? TryLoadSnapshot()
    {
        lock (stateLock)
        {
            callLog.Add(new FakeEnvironmentCall(FakeEnvironmentCallKind.LoadSnapshot));
            return CanSnapshotBeLoaded ? storedSnapshot : null;
        }
    }

    /// <inheritdoc />
    public bool TrySaveSnapshot(DnsSettingsSnapshot snapshot)
    {
        lock (stateLock)
        {
            callLog.Add(new FakeEnvironmentCall(FakeEnvironmentCallKind.SaveSnapshot, Snapshot: snapshot));
            if (!CanSnapshotBeSaved)
            {
                return false;
            }

            storedSnapshot = snapshot;
            return true;
        }
    }

    private static DnsServerSource DescribeSource(int manuallyConfiguredServerCount)
    {
        return manuallyConfiguredServerCount > 0 ? DnsServerSource.ManuallyConfigured : DnsServerSource.AutomaticFromNetwork;
    }
}
