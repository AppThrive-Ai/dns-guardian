using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.ElevatedHelper;

/// <summary>
/// Everything outside the helper process that the DNS-changing code touches: the adapters,
/// their DNS settings, and the snapshot file.
/// </summary>
/// <remarks>
/// This interface exists because it is the operating-system boundary of the privileged code.
/// Tests replace it so the rollback rules can be exercised without changing a real adapter.
/// </remarks>
internal interface IPrivilegedDnsEnvironment
{
    /// <summary>Reads every adapter Windows reports.</summary>
    IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters();

    /// <summary>
    /// Reads one adapter's manually entered DNS settings, or null when Windows cannot report
    /// them. With <paramref name="includeNetworkProfile"/> the setting Windows keeps for the
    /// connected Wi-Fi network is read too, as <see cref="AdapterDnsSettings.NetworkProfile"/>.
    /// </summary>
    AdapterDnsSettings? TryReadSettings(Guid adapterId, bool includeNetworkProfile);

    /// <summary>
    /// Writes one adapter's DNS settings, and the connected network's when the settings have
    /// a network part. Returns null on success, otherwise what failed.
    /// </summary>
    string? TryWriteSettings(Guid adapterId, AdapterDnsSettings settings);

    /// <summary>
    /// A digest (<see cref="Core.Connectivity.NetworkNameDigest"/>) of the Wi-Fi network
    /// connected on one adapter, or null when Windows names none.
    /// </summary>
    string? TryReadConnectedNetworkDigest(Guid adapterId);

    /// <summary>
    /// The saved name of the Wi-Fi network whose name gives this digest, among the networks
    /// Windows keeps, or null when there is none.
    /// </summary>
    string? TryFindSavedNetworkName(string networkNameDigest);

    /// <summary>Loads the stored snapshot: empty when there is none, null when it cannot be trusted.</summary>
    DnsSettingsSnapshot? TryLoadSnapshot();

    /// <summary>Stores the snapshot. False when it is not safely on disk.</summary>
    bool TrySaveSnapshot(DnsSettingsSnapshot snapshot);

    /// <summary>The current time.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>This build's version, recorded in each snapshot entry.</summary>
    string AppVersion { get; }
}

/// <summary>A change that was applied and has not yet been kept or rolled back.</summary>
/// <param name="ChangedAdapters">What each changed adapter was set to before.</param>
/// <param name="StoredSnapshotBeforeChange">The snapshot file's content before this change, put back if the change is rolled back.</param>
internal sealed record AppliedDnsChange(
    IReadOnlyList<AdapterDnsSnapshot> ChangedAdapters,
    DnsSettingsSnapshot StoredSnapshotBeforeChange);

/// <summary>The result of one step of the privileged code.</summary>
/// <param name="Outcome">What to tell the app.</param>
/// <param name="Detail">A diagnostic sentence. Never contains anything about DNS lookups.</param>
/// <param name="AppliedChange">Present only when the outcome is <see cref="ElevatedHelperOutcome.ChangeAppliedAwaitingDecision"/>.</param>
/// <param name="WaitingForNetworkName">Present only when a restore waits for one Wi-Fi network whose saved name Windows still keeps.</param>
internal sealed record PrivilegedDnsChangeResult(
    ElevatedHelperOutcome Outcome,
    string Detail,
    AppliedDnsChange? AppliedChange = null,
    string? WaitingForNetworkName = null);

/// <summary>
/// The only code in the product that changes DNS settings.
/// </summary>
/// <remarks>
/// <para>
/// SECURITY BOUNDARY: runs with administrator rights. It is deliberately plain. The caller
/// cannot choose adapters: this class changes the active hardware Wi-Fi and Ethernet
/// adapters only (<see cref="AdapterPolicy"/>). The caller cannot supply settings: they come
/// from an approved profile, from "automatic", or from the snapshot this class saved
/// itself.
/// </para>
/// <para>
/// WI-FI SCOPE: on a Wi-Fi adapter the approved settings go to the setting Windows keeps for
/// the connected network, and the adapter's own list, which applies to every network, is left
/// automatic. A wired adapter gets the approved settings on the adapter, as before. The
/// snapshot, the read-back and the rollback hold both lists of a Wi-Fi adapter.
/// </para>
/// <para>
/// ROLLBACK RULE: no adapter is changed until its current settings are in the snapshot file
/// on disk. Every write is read back. If any step of a change fails, every adapter touched
/// so far is put back before the helper answers.
/// </para>
/// </remarks>
internal sealed class PrivilegedDnsChanger
{
    private readonly IPrivilegedDnsEnvironment environment;

    internal PrivilegedDnsChanger(IPrivilegedDnsEnvironment environment)
    {
        this.environment = environment;
    }

    /// <summary>
    /// Captures the current settings of the active Wi-Fi and Ethernet adapters and sets them
    /// to <paramref name="targetSettings"/>.
    /// </summary>
    internal PrivilegedDnsChangeResult Apply(AdapterDnsSettings targetSettings)
    {
        string? targetProblem = targetSettings.FindProblem();
        if (targetProblem is not null)
        {
            return Failed("The requested settings are not valid. Nothing was changed. " + targetProblem);
        }

        List<NetworkAdapterDnsConfiguration> adaptersToManage = environment.ReadAllAdapters()
            .Where(adapter => AdapterPolicy.Assess(adapter).IsManagementCandidate)
            .ToList();
        if (adaptersToManage.Count == 0)
        {
            return Failed("Windows reports no active Wi-Fi or Ethernet adapter. Nothing was changed.");
        }

        // Step 1: read everything first. If any adapter cannot be read, or its settings
        // could not be written back faithfully later, nothing at all is changed.
        List<AdapterDnsSnapshot> adaptersToChange = [];
        Dictionary<Guid, AdapterDnsSettings> targetByAdapterId = [];
        foreach (NetworkAdapterDnsConfiguration adapter in adaptersToManage)
        {
            bool isWifi = AdapterPolicy.Assess(adapter).Category == AdapterCategory.PhysicalWifi;
            AdapterDnsSettings targetForAdapter = isWifi ? targetSettings.ForConnectedNetworkOnly() : targetSettings;
            AdapterDnsSettings? currentSettings = environment.TryReadSettings(adapter.AdapterId, includeNetworkProfile: isWifi);
            if (currentSettings is null)
            {
                return Failed($"Windows could not report the current DNS settings of \"{adapter.AdapterDisplayName}\". Nothing was changed.");
            }

            AdapterDnsSettings targetForAdapter = ResolveTargetForAdapter(currentSettings, targetSettings);
            if (currentSettings.HasSameSettingsAs(targetForAdapter))
            {
                continue;
            }

            targetByAdapterId[adapter.AdapterId] = targetForAdapter;

            if (currentSettings.FindProblem() is not null)
            {
                return Failed($"The current DNS settings of \"{adapter.AdapterDisplayName}\" are in a form DNS Guardian could not put back exactly. Nothing was changed.");
            }

            adaptersToChange.Add(new AdapterDnsSnapshot(
                adapter.AdapterId,
                adapter.AdapterDisplayName,
                adapter.AdapterDescription,
                currentSettings,
                environment.UtcNow,
                environment.AppVersion));
            targetByAdapterId.Add(adapter.AdapterId, targetForAdapter);
        }

        if (adaptersToChange.Count == 0)
        {
            return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.NoChangeNeeded, "Every active Wi-Fi and Ethernet adapter already has these settings.");
        }

        // Step 2: the rollback state must be on disk before the first write.
        DnsSettingsSnapshot? storedSnapshotBeforeChange = environment.TryLoadSnapshot();
        if (storedSnapshotBeforeChange is null)
        {
            return Failed("The place where previous settings are kept could not be read or is not protected. Nothing was changed.");
        }

        if (!environment.TrySaveSnapshot(storedSnapshotBeforeChange.WithReplaced(adaptersToChange)))
        {
            return Failed("The current settings could not be saved for later restoration. Nothing was changed.");
        }

        AppliedDnsChange appliedChange = new(adaptersToChange, storedSnapshotBeforeChange);

        // Step 3: write, and read back each write.
        foreach (AdapterDnsSnapshot adapterToChange in adaptersToChange)
        {
            string? writeProblem = WriteAndConfirm(adapterToChange.AdapterId, targetByAdapterId[adapterToChange.AdapterId]);
            if (writeProblem is not null)
            {
                PrivilegedDnsChangeResult rollbackResult = RollBack(appliedChange);
                string whatFailed = $"The new settings could not be set on \"{adapterToChange.AdapterDisplayName}\": {writeProblem}";

                return rollbackResult.Outcome == ElevatedHelperOutcome.RolledBack
                    ? Failed(whatFailed + " The previous settings were put back.")
                    : new PrivilegedDnsChangeResult(ElevatedHelperOutcome.RollbackFailed, whatFailed + " " + rollbackResult.Detail);
            }
        }

        return new PrivilegedDnsChangeResult(
            ElevatedHelperOutcome.ChangeAppliedAwaitingDecision,
            $"The settings of {adaptersToChange.Count} adapter(s) were changed. Waiting to be told whether to keep them.",
            appliedChange);
    }

    /// <summary>
    /// The settings one adapter is changed to: the requested settings, with the adapter's
    /// DDR setting handled so that DNS Guardian never touches DDR where it should not.
    /// </summary>
    /// <remarks>
    /// An adapter that reports no DDR setting (a Windows without DDR) is given none, so
    /// nothing about DDR is written there. A request that names no DDR setting, such as
    /// one for a Quad9 profile, leaves the adapter's own DDR setting as it is.
    /// </remarks>
    private static AdapterDnsSettings ResolveTargetForAdapter(AdapterDnsSettings currentSettings, AdapterDnsSettings requestedSettings)
    {
        if (requestedSettings.DesignatedResolverDiscovery is null)
        {
            return requestedSettings with { DesignatedResolverDiscovery = currentSettings.DesignatedResolverDiscovery };
        }

        return currentSettings.DesignatedResolverDiscovery is null
            ? requestedSettings with { DesignatedResolverDiscovery = null }
            : requestedSettings;
    }

    /// <summary>Confirms an applied change. Nothing more is written: the snapshot stays for a later restore.</summary>
    internal static PrivilegedDnsChangeResult Keep(AppliedDnsChange appliedChange)
    {
        return new PrivilegedDnsChangeResult(
            ElevatedHelperOutcome.Succeeded,
            $"The new settings of {appliedChange.ChangedAdapters.Count} adapter(s) were kept. The previous settings are saved and can be restored.");
    }

    /// <summary>Puts every adapter of an applied change back to what it was, and confirms it by reading back.</summary>
    internal PrivilegedDnsChangeResult RollBack(AppliedDnsChange appliedChange)
    {
        List<string> adaptersNotRestored = [];
        foreach (AdapterDnsSnapshot changedAdapter in appliedChange.ChangedAdapters)
        {
            string? restoreProblem = RestoreAndConfirm(changedAdapter.AdapterId, changedAdapter.SettingsBeforeChange);
            if (restoreProblem is not null)
            {
                adaptersNotRestored.Add($"\"{changedAdapter.AdapterDisplayName}\" ({restoreProblem})");
            }
        }

        if (adaptersNotRestored.Count > 0)
        {
            // The snapshot file is left as it is, so "Restore previous settings" can retry.
            return new PrivilegedDnsChangeResult(
                ElevatedHelperOutcome.RollbackFailed,
                "The previous settings could not be confirmed on: " + string.Join("; ", adaptersNotRestored) + ".");
        }

        // The adapters are as they were, so the snapshot file goes back to what it was too.
        // If that fails the file merely describes settings that are already in place.
        TrySaveSnapshotAfterWrites(appliedChange.StoredSnapshotBeforeChange);

        return new PrivilegedDnsChangeResult(
            ElevatedHelperOutcome.RolledBack,
            $"The previous settings of {appliedChange.ChangedAdapters.Count} adapter(s) were put back and confirmed.");
    }

    /// <summary>
    /// Puts back the settings saved before the most recent change, for every saved adapter
    /// that is still present.
    /// </summary>
    internal PrivilegedDnsChangeResult RestorePrevious()
    {
        DnsSettingsSnapshot? storedSnapshot = environment.TryLoadSnapshot();
        if (storedSnapshot is null)
        {
            return Failed("The saved previous settings could not be read or are not protected. Nothing was changed.");
        }

        HashSet<Guid> presentAdapterIds = environment.ReadAllAdapters().Select(adapter => adapter.AdapterId).ToHashSet();
        List<AdapterDnsSnapshot> adaptersToRestore = storedSnapshot.Adapters
            .Where(savedAdapter => presentAdapterIds.Contains(savedAdapter.AdapterId))
            .ToList();
        if (adaptersToRestore.Count == 0)
        {
            return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.NoChangeNeeded, "There are no saved previous settings for an adapter that is present.");
        }

        List<Guid> restoredAdapterIds = [];
        List<string> adaptersNotRestored = [];
        int adaptersWaitingForTheirNetwork = 0;
        HashSet<string> digestsOfNetworksWaitedFor = [];
        foreach (AdapterDnsSnapshot savedAdapter in adaptersToRestore)
        {
            // The network part belongs to the network that was connected when it was saved.
            // Written to another one it would replace that network's own setting, which
            // nothing has a copy of. The whole entry then waits, so that both parts go back
            // together on the right network. Windows giving no name now counts as a
            // different network: nothing can then show where the write would land.
            if (savedAdapter.NetworkNameDigest is not null
                && savedAdapter.SettingsBeforeChange.NetworkProfile is not null
                && environment.TryReadConnectedNetworkDigest(savedAdapter.AdapterId) != savedAdapter.NetworkNameDigest)
            {
                adaptersWaitingForTheirNetwork++;
                digestsOfNetworksWaitedFor.Add(savedAdapter.NetworkNameDigest);
                continue;
            }

            string? restoreProblem = WriteAndConfirm(savedAdapter.AdapterId, savedAdapter.SettingsBeforeChange);
            if (restoreProblem is null)
            {
                restoredAdapterIds.Add(savedAdapter.AdapterId);
            }
            else
            {
                adaptersNotRestored.Add($"\"{savedAdapter.AdapterDisplayName}\" ({restoreProblem})");
            }
        }

        // Entries that were restored are used up. Entries that failed stay for another try.
        TrySaveSnapshotAfterWrites(storedSnapshot.Without(restoredAdapterIds));

        if (adaptersNotRestored.Count > 0)
        {
            return Failed("The previous settings could not be confirmed on: " + string.Join("; ", adaptersNotRestored) + ".");
        }

        return adaptersWaitingForTheirNetwork > 0
            ? new PrivilegedDnsChangeResult(
                ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork,
                $"{adaptersWaitingForTheirNetwork} Wi-Fi adapter(s) hold settings for a network that is not connected, and were left as they are. {restoredAdapterIds.Count} adapter(s) were put back and confirmed.",
                // Named only when one network is waited for: with two, no one name is right.
                WaitingForNetworkName: digestsOfNetworksWaitedFor.Count == 1 ? environment.TryFindSavedNetworkName(digestsOfNetworksWaitedFor.First()) : null)
            : new PrivilegedDnsChangeResult(ElevatedHelperOutcome.Succeeded, $"The previous settings of {restoredAdapterIds.Count} adapter(s) were put back and confirmed.");
    }

    /// <summary>Writes settings to one adapter and reads them back. Returns null when they are confirmed.</summary>
    /// <remarks>
    /// Never throws. Once the first adapter has been written, the helper must reach the code
    /// that puts adapters back whatever goes wrong, so an unexpected error here is reported
    /// as a failed write like any other.
    /// </remarks>
    private string? WriteAndConfirm(Guid adapterId, AdapterDnsSettings settings)
    {
        try
        {
            string? writeProblem = environment.TryWriteSettings(adapterId, settings);
            if (writeProblem is not null)
            {
                return writeProblem;
            }

            // The network's list is read back whenever it was written, and only then: a
            // setting without a network part says nothing about it.
            AdapterDnsSettings? settingsReadBack = environment.TryReadSettings(adapterId, settings.NetworkProfile is not null);
            return settings.HasSameSettingsAs(settingsReadBack)
                ? null
                : "Windows accepted the settings but does not report them as set.";
        }
#pragma warning disable CA1031 // See the remarks: any failure must lead to the rollback path.
        catch (Exception unexpectedException)
#pragma warning restore CA1031
        {
            return $"An unexpected error occurred ({unexpectedException.GetType().Name}).";
        }
    }

    /// <summary>
    /// Puts one adapter back to earlier settings. An adapter that already has them is left
    /// alone, so an adapter that was never changed, or that refuses every write, is not
    /// reported as a failed restore. Never throws.
    /// </summary>
    private string? RestoreAndConfirm(Guid adapterId, AdapterDnsSettings settingsBeforeChange)
    {
        try
        {
            if (settingsBeforeChange.HasSameSettingsAs(environment.TryReadSettings(adapterId, settingsBeforeChange.NetworkProfile is not null)))
            {
                return null;
            }
        }
#pragma warning disable CA1031 // A failed read is not a reason to skip the restore; the write below decides.
        catch (Exception)
#pragma warning restore CA1031
        {
        }

        return WriteAndConfirm(adapterId, settingsBeforeChange);
    }

    /// <summary>Saves the snapshot after adapters were written. Never throws, for the same reason as <see cref="WriteAndConfirm"/>.</summary>
    private bool TrySaveSnapshotAfterWrites(DnsSettingsSnapshot snapshot)
    {
        try
        {
            return environment.TrySaveSnapshot(snapshot);
        }
#pragma warning disable CA1031 // The adapters are already in their final state; a failed save must not turn into a crash.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    private static PrivilegedDnsChangeResult Failed(string detail)
    {
        return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.Failed, detail);
    }
}
