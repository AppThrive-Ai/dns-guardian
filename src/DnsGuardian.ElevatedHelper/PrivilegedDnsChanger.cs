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

    /// <summary>Reads one adapter's manually entered DNS settings, or null when Windows cannot report them.</summary>
    AdapterDnsSettings? TryReadSettings(Guid adapterId);

    /// <summary>Writes one adapter's DNS settings. Returns null on success, otherwise what failed.</summary>
    string? TryWriteSettings(Guid adapterId, AdapterDnsSettings settings);

    /// <summary>Loads the stored snapshot: empty when there is none, null when it cannot be trusted.</summary>
    DnsSettingsSnapshot? TryLoadSnapshot();

    /// <summary>Stores the snapshot. False when it is not safely on disk.</summary>
    bool TrySaveSnapshot(DnsSettingsSnapshot snapshot);

    /// <summary>
    /// Loads the user-added providers an administrator confirmed on this PC: empty when
    /// there are none, null when the store cannot be trusted.
    /// </summary>
    IReadOnlyList<DnsProfile>? TryLoadConfirmedUserProfiles();

    /// <summary>Stores the confirmed user-added providers. False when they are not safely on disk.</summary>
    bool TrySaveConfirmedUserProfiles(IReadOnlyList<DnsProfile> confirmedProfiles);

    /// <summary>
    /// Shows the provider's servers to the administrator in the helper's own window and
    /// returns true only when the administrator explicitly agrees to use them.
    /// </summary>
    bool AskAdministratorToConfirm(DnsProfile profile);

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
internal sealed record PrivilegedDnsChangeResult(
    ElevatedHelperOutcome Outcome,
    string Detail,
    AppliedDnsChange? AppliedChange = null);

/// <summary>
/// The only code in the product that changes DNS settings.
/// </summary>
/// <remarks>
/// <para>
/// SECURITY BOUNDARY: runs with administrator rights. It is deliberately plain. The caller
/// cannot choose adapters: this class changes the active hardware Wi-Fi and Ethernet
/// adapters only (<see cref="AdapterPolicy"/>). The caller cannot supply settings: they come
/// from an approved profile, from "automatic", from the snapshot this class saved itself,
/// or from a user-added provider whose servers an administrator confirmed in the helper's
/// own window.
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
    /// Sets the active Wi-Fi and Ethernet adapters to a provider the user added, after
    /// making sure an administrator confirmed exactly its servers.
    /// </summary>
    /// <remarks>
    /// SECURITY BOUNDARY: <paramref name="userProfile"/> was built from untrusted text by
    /// <see cref="ElevatedHelperRequestValidator.TryReadUserProfile"/>. It is applied only
    /// when its servers and DNS-over-HTTPS address are already in the administrator-only
    /// list of confirmed providers, or when the administrator says yes in the helper's own
    /// window now. The name is not part of the comparison: a request cannot reuse an
    /// earlier confirmation for different servers by repeating a name.
    /// </remarks>
    internal PrivilegedDnsChangeResult ApplyUserAddedProfile(DnsProfile userProfile)
    {
        if (userProfile.IsBuiltIn || userProfile.EncryptionBehavior != ProfileEncryptionBehavior.EncryptionRequired)
        {
            return Failed("The provider's details are not valid. Nothing was changed.");
        }

        IReadOnlyList<DnsProfile>? confirmedProfiles = environment.TryLoadConfirmedUserProfiles();
        if (confirmedProfiles is null)
        {
            return Failed("The list of confirmed providers cannot be trusted: its folder can be changed by someone other than an administrator. Nothing was changed.");
        }

        if (!confirmedProfiles.Any(confirmedProfile => confirmedProfile.HasSameServersAs(userProfile)))
        {
            if (!environment.AskAdministratorToConfirm(userProfile))
            {
                return new PrivilegedDnsChangeResult(
                    ElevatedHelperOutcome.NotConfirmedByAdministrator,
                    "The provider's servers were not confirmed. Nothing was changed.");
            }

            if (!environment.TrySaveConfirmedUserProfiles(ComposeConfirmedProfiles(userProfile, confirmedProfiles)))
            {
                return Failed("The confirmation could not be saved safely. Nothing was changed.");
            }
        }

        return Apply(AdapterDnsSettings.ForProfile(userProfile));
    }

    /// <summary>
    /// The new list of confirmed providers: the one just confirmed, then the earlier ones
    /// that can still stand beside it. An earlier entry that shares its name, identifier or
    /// an address with the new one is dropped, because the list would refuse it when read back.
    /// </summary>
    private static List<DnsProfile> ComposeConfirmedProfiles(DnsProfile newlyConfirmedProfile, IReadOnlyList<DnsProfile> earlierConfirmedProfiles)
    {
        List<DnsProfile> confirmedProfiles = [newlyConfirmedProfile];
        foreach (DnsProfile earlierProfile in earlierConfirmedProfiles)
        {
            if (confirmedProfiles.Count >= UserDnsProfileStore.MaximumProfileCount)
            {
                break;
            }

            DnsProfile? stillValidProfile = DnsProfileValidator.Validate(
                earlierProfile.ProfileId,
                earlierProfile.DisplayName,
                earlierProfile.Ipv4Resolvers.Select(address => address.ToString()),
                earlierProfile.Ipv6Resolvers.Select(address => address.ToString()),
                earlierProfile.DnsOverHttpsTemplate,
                [.. DnsProfile.BuiltIn, .. confirmedProfiles]).Profile;
            if (stillValidProfile is not null)
            {
                confirmedProfiles.Add(stillValidProfile);
            }
        }

        return confirmedProfiles;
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
        foreach (NetworkAdapterDnsConfiguration adapter in adaptersToManage)
        {
            AdapterDnsSettings? currentSettings = environment.TryReadSettings(adapter.AdapterId);
            if (currentSettings is null)
            {
                return Failed($"Windows could not report the current DNS settings of \"{adapter.AdapterDisplayName}\". Nothing was changed.");
            }

            if (currentSettings.HasSameSettingsAs(targetSettings))
            {
                continue;
            }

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
            string? writeProblem = WriteAndConfirm(adapterToChange.AdapterId, targetSettings);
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
    /// Empties the administrator-only list of confirmed user-added providers. No DNS
    /// setting is read or written.
    /// </summary>
    /// <remarks>
    /// SECURITY: confirmations are otherwise kept for good, also after the provider is
    /// removed in the app or the app is uninstalled, and a confirmed provider can be set
    /// again with the Windows prompt alone. Emptying the list only ever makes the helper
    /// ask again, so it is safe whoever asks for it.
    /// </remarks>
    internal PrivilegedDnsChangeResult ForgetConfirmedUserProfiles()
    {
        return environment.TrySaveConfirmedUserProfiles([])
            ? new PrivilegedDnsChangeResult(ElevatedHelperOutcome.Succeeded, "The list of confirmed providers was emptied. No DNS setting was changed.")
            : Failed("The list of confirmed providers could not be emptied safely. Nothing was changed.");
    }

    /// <summary>
    /// Takes one provider out of the administrator-only list of confirmed user-added
    /// providers: every entry with exactly its servers. No DNS setting is read or written.
    /// </summary>
    /// <remarks>
    /// SECURITY: <paramref name="userProfile"/> was built from untrusted text. It is used
    /// only to decide which entries to drop, so whatever it holds, the list can only get
    /// shorter and the helper can only ask again.
    /// </remarks>
    internal PrivilegedDnsChangeResult ForgetConfirmedUserProfile(DnsProfile userProfile)
    {
        IReadOnlyList<DnsProfile>? confirmedProfiles = environment.TryLoadConfirmedUserProfiles();
        if (confirmedProfiles is null)
        {
            return Failed("The list of confirmed providers cannot be trusted: its folder can be changed by someone other than an administrator. Nothing was changed.");
        }

        List<DnsProfile> remainingProfiles = confirmedProfiles.Where(confirmedProfile => !confirmedProfile.HasSameServersAs(userProfile)).ToList();
        if (remainingProfiles.Count == confirmedProfiles.Count)
        {
            return new PrivilegedDnsChangeResult(ElevatedHelperOutcome.Succeeded, "The provider was not in the list of confirmed providers. Nothing was changed.");
        }

        return environment.TrySaveConfirmedUserProfiles(remainingProfiles)
            ? new PrivilegedDnsChangeResult(ElevatedHelperOutcome.Succeeded, "The provider was taken out of the list of confirmed providers. No DNS setting was changed.")
            : Failed("The list of confirmed providers could not be saved safely. Nothing was changed.");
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
        foreach (AdapterDnsSnapshot savedAdapter in adaptersToRestore)
        {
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

        return adaptersNotRestored.Count == 0
            ? new PrivilegedDnsChangeResult(ElevatedHelperOutcome.Succeeded, $"The previous settings of {restoredAdapterIds.Count} adapter(s) were put back and confirmed.")
            : Failed("The previous settings could not be confirmed on: " + string.Join("; ", adaptersNotRestored) + ".");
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

            AdapterDnsSettings? settingsReadBack = environment.TryReadSettings(adapterId);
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
            if (settingsBeforeChange.HasSameSettingsAs(environment.TryReadSettings(adapterId)))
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
