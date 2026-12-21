using System.Net;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.ElevatedHelper;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The rules of the only code that changes DNS settings, exercised against
/// <see cref="FakePrivilegedDnsEnvironment"/>. No real adapter or file is touched.
/// </summary>
public sealed class PrivilegedDnsChangerTests
{
    private readonly FakePrivilegedDnsEnvironment environment = new();
    private readonly PrivilegedDnsChanger dnsChanger;

    public PrivilegedDnsChangerTests()
    {
        dnsChanger = new PrivilegedDnsChanger(environment);
    }

    private static AdapterDnsSettings TargetSettings => DnsChangeTestData.Quad9Settings;

    private static int IndexOfFirstCall(IReadOnlyList<FakeEnvironmentCall> callLog, FakeEnvironmentCallKind callKind)
    {
        return callLog.ToList().FindIndex(call => call.Kind == callKind);
    }

    // ---- Apply: which adapters ----

    [Fact]
    public void Apply_ChangesOnlyActiveHardwareWifiAndEthernetAdapters()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        Guid vpnAdapterId = environment.AddActiveVpnTunnelAdapter("Work VPN", DnsChangeTestData.ManualRouterSettings);
        Guid virtualAdapterId = environment.AddActiveVirtualEthernetAdapter("vEthernet (WSL)", DnsChangeTestData.ManualRouterSettings);
        Guid disconnectedAdapterId = environment.AddDisconnectedHardwareEthernetAdapter("Ethernet 2", DnsChangeTestData.ManualRouterSettings);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        Assert.Equal([wifiAdapterId, ethernetAdapterId], environment.AdapterIdsOfWriteAttempts);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, environment.GetCurrentSettings(wifiAdapterId));
        DnsChangeTestData.AssertSameSettings(TargetSettings, environment.GetCurrentSettings(ethernetAdapterId));

        // Changing DNS on these can break the product that owns them, so they keep their servers.
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(vpnAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(virtualAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(disconnectedAdapterId));
        Assert.Equal(
            new[] { wifiAdapterId, ethernetAdapterId }.Order(),
            environment.StoredSnapshot.Adapters.Select(entry => entry.AdapterId).Order());
    }

    [Fact]
    public void Apply_WithNoActiveHardwareAdapter_FailsWithoutWritingOrSaving()
    {
        environment.AddActiveVpnTunnelAdapter("Work VPN", DnsChangeTestData.ManualRouterSettings);
        environment.AddActiveVirtualEthernetAdapter("vEthernet (WSL)", DnsChangeTestData.ManualRouterSettings);
        environment.AddDisconnectedHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        environment.AddAdapter("Unclassified", hardwareFacts: null, isOperational: true, DnsChangeTestData.ManualRouterSettings);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
    }

    // ---- Apply: no change without rollback state ----

    [Fact]
    public void Apply_SavesTheSettingsEachAdapterHadBeforeTheFirstWrite()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        DateTimeOffset timeOfChange = environment.UtcNow;

        dnsChanger.Apply(TargetSettings);

        IReadOnlyList<FakeEnvironmentCall> callLog = environment.CallLog;
        int indexOfFirstSave = IndexOfFirstCall(callLog, FakeEnvironmentCallKind.SaveSnapshot);
        int indexOfFirstWrite = IndexOfFirstCall(callLog, FakeEnvironmentCallKind.WriteSettings);
        Assert.True(indexOfFirstSave >= 0, "The snapshot was never saved.");
        Assert.True(indexOfFirstWrite > indexOfFirstSave, "An adapter was written before the snapshot was saved.");

        DnsSettingsSnapshot snapshotSavedBeforeFirstWrite = callLog[indexOfFirstSave].Snapshot!;
        Assert.Equal(2, snapshotSavedBeforeFirstWrite.Adapters.Count);

        AdapterDnsSnapshot wifiEntry = snapshotSavedBeforeFirstWrite.Adapters.Single(entry => entry.AdapterId == wifiAdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, wifiEntry.SettingsBeforeChange);
        Assert.Equal("Wi-Fi", wifiEntry.AdapterDisplayName);
        Assert.Equal(timeOfChange, wifiEntry.CapturedAtUtc);
        Assert.Equal(environment.AppVersion, wifiEntry.CapturedByAppVersion);

        AdapterDnsSnapshot ethernetEntry = snapshotSavedBeforeFirstWrite.Adapters.Single(entry => entry.AdapterId == ethernetAdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, ethernetEntry.SettingsBeforeChange);
    }

    [Fact]
    public void Apply_WhenTheStoredSnapshotCannotBeTrusted_FailsWithoutWriting()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        environment.CanSnapshotBeLoaded = false;

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    [Fact]
    public void Apply_WhenTheSnapshotCannotBeSaved_FailsWithoutWriting()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        environment.CanSnapshotBeSaved = false;

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    [Fact]
    public void Apply_WhenOneAdapterCannotBeRead_ChangesNoAdapterAtAll()
    {
        Guid readableAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid unreadableAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        environment.MakeSettingsUnreadable(unreadableAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(readableAdapterId));
    }

    public static TheoryData<string, AdapterDnsSettings> MalformedTargetSettings()
    {
        IPAddress ipv4Server = IPAddress.Parse("9.9.9.9");
        IPAddress ipv6Server = IPAddress.Parse("2620:fe::fe");

        return new TheoryData<string, AdapterDnsSettings>
        {
            { "an IPv6 address in the IPv4 list", new AdapterDnsSettings([ipv6Server], [], []) },
            { "a server listed twice", new AdapterDnsSettings([ipv4Server, ipv4Server], [], []) },
            {
                "an unencrypted http address",
                new AdapterDnsSettings([ipv4Server], [], [new DnsOverHttpsServerSetting(ipv4Server, "http://dns.example/dns-query", false, false)])
            },
            {
                "a DNS-over-HTTPS setting for a server that is not in the list",
                new AdapterDnsSettings([ipv4Server], [], [new DnsOverHttpsServerSetting(IPAddress.Parse("9.9.9.10"), "https://dns.example/dns-query", false, false)])
            },
        };
    }

    [Theory]
    [MemberData(nameof(MalformedTargetSettings))]
    public void Apply_WithMalformedSettings_FailsWithoutTouchingAnything(string whatIsWrong, AdapterDnsSettings malformedSettings)
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Assert.True(malformedSettings.FindProblem() is not null, $"The test data with {whatIsWrong} was expected to be malformed.");

        PrivilegedDnsChangeResult result = dnsChanger.Apply(malformedSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);

        // Not even a read: malformed settings are refused before the environment is consulted.
        Assert.Empty(environment.CallLog);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    // ---- Apply: adapters already at the target ----

    [Fact]
    public void Apply_SkipsAnAdapterThatAlreadyHasTheTargetSettings()
    {
        Guid adapterAlreadyAtTargetId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.Quad9SettingsOnWifi);
        Guid adapterToChangeId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        Assert.Equal([adapterToChangeId], environment.AdapterIdsOfWriteAttempts);
        Assert.Equal([adapterToChangeId], result.AppliedChange!.ChangedAdapters.Select(entry => entry.AdapterId));
        Assert.DoesNotContain(environment.StoredSnapshot.Adapters, entry => entry.AdapterId == adapterAlreadyAtTargetId);
    }

    [Fact]
    public void Apply_WhenEveryAdapterAlreadyHasTheTargetSettings_ReportsNoChangeNeededAndLeavesTheSnapshotAlone()
    {
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.Quad9SettingsOnWifi);
        environment.AddActiveHardwareEthernetAdapter("Ethernet", TargetSettings);
        DnsSettingsSnapshot snapshotFromAnEarlierChange = new([DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualRouterSettings)]);
        environment.StoredSnapshot = snapshotFromAnEarlierChange;

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
        Assert.Same(snapshotFromAnEarlierChange, environment.StoredSnapshot);
    }

    // ---- Apply: success ----

    [Fact]
    public void Apply_WhenEveryWriteIsConfirmed_ReportsTheChangedAdaptersAndAwaitsADecision()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        DnsSettingsSnapshot snapshotFromAnEarlierChange = new([DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualRouterSettings)]);
        environment.StoredSnapshot = snapshotFromAnEarlierChange;

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        AppliedDnsChange appliedChange = Assert.IsType<AppliedDnsChange>(result.AppliedChange);
        Assert.Equal([wifiAdapterId, ethernetAdapterId], appliedChange.ChangedAdapters.Select(entry => entry.AdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, appliedChange.ChangedAdapters[0].SettingsBeforeChange);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, appliedChange.ChangedAdapters[1].SettingsBeforeChange);
        Assert.Same(snapshotFromAnEarlierChange, appliedChange.StoredSnapshotBeforeChange);

        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, environment.GetCurrentSettings(wifiAdapterId));
        DnsChangeTestData.AssertSameSettings(TargetSettings, environment.GetCurrentSettings(ethernetAdapterId));
        Assert.Equal(3, environment.StoredSnapshot.Adapters.Count);
    }

    // ---- Apply: failure part-way ----

    [Fact]
    public void Apply_WhenTheSecondAdapterRefusesTheWrite_PutsTheFirstAdapterBackAndFails()
    {
        Guid firstAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualEncryptedSettings);
        Guid secondAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        DnsSettingsSnapshot snapshotFromAnEarlierChange = new([DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualRouterSettings)]);
        environment.StoredSnapshot = snapshotFromAnEarlierChange;
        environment.RefuseWriteNumber(secondAdapterId, oneBasedWriteNumber: 1);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Contains(FakePrivilegedDnsEnvironment.RefusedWriteMessage, result.Detail, StringComparison.Ordinal);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, environment.GetCurrentSettings(firstAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(secondAdapterId));
        DnsChangeTestData.AssertSameSnapshot(snapshotFromAnEarlierChange, environment.StoredSnapshot);
    }

    [Fact]
    public void Apply_WhenPuttingTheFirstAdapterBackAlsoFails_ReportsRollbackFailed()
    {
        Guid firstAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualEncryptedSettings);
        Guid secondAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        environment.RefuseWriteNumber(secondAdapterId, oneBasedWriteNumber: 1);

        // The first adapter's second write is the one that would put its settings back.
        environment.RefuseWriteNumber(firstAdapterId, oneBasedWriteNumber: 2);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.RollbackFailed, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Contains("Wi-Fi", result.Detail, StringComparison.Ordinal);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, environment.GetCurrentSettings(firstAdapterId));

        // The entries stay so that "Restore previous settings" can try again later.
        AdapterDnsSnapshot entryOfAdapterLeftChanged = environment.StoredSnapshot.Adapters.Single(entry => entry.AdapterId == firstAdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, entryOfAdapterLeftChanged.SettingsBeforeChange);
    }

    [Fact]
    public void Apply_WhenAWriteIsAcceptedButNotReflectedOnReadBack_TreatsItAsAFailureAndRollsBack()
    {
        Guid firstAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualEncryptedSettings);
        Guid adapterIgnoringWritesId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        environment.AcceptWritesWithoutApplyingThem(adapterIgnoringWritesId);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, environment.GetCurrentSettings(firstAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(adapterIgnoringWritesId));
        Assert.Empty(environment.StoredSnapshot.Adapters);
    }

    // ---- RollBack ----

    [Fact]
    public void RollBack_RestoresEveryChangedAdapterAndThePreviousStoredSnapshot()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        DnsSettingsSnapshot snapshotFromAnEarlierChange = new([DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualRouterSettings)]);
        environment.StoredSnapshot = snapshotFromAnEarlierChange;
        AppliedDnsChange appliedChange = dnsChanger.Apply(TargetSettings).AppliedChange!;
        int callCountBeforeRollBack = environment.CallLog.Count;

        PrivilegedDnsChangeResult result = dnsChanger.RollBack(appliedChange);

        Assert.Equal(ElevatedHelperOutcome.RolledBack, result.Outcome);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, environment.GetCurrentSettings(ethernetAdapterId));
        DnsChangeTestData.AssertSameSnapshot(snapshotFromAnEarlierChange, environment.StoredSnapshot);

        // Each adapter is read first (one that already has its earlier settings is left
        // alone), written, and read again: the confirmation.
        List<FakeEnvironmentCall> rollBackCalls = environment.CallLog.Skip(callCountBeforeRollBack).ToList();
        Assert.Equal(
            [
                (FakeEnvironmentCallKind.ReadSettings, wifiAdapterId),
                (FakeEnvironmentCallKind.WriteSettings, wifiAdapterId),
                (FakeEnvironmentCallKind.ReadSettings, wifiAdapterId),
                (FakeEnvironmentCallKind.ReadSettings, ethernetAdapterId),
                (FakeEnvironmentCallKind.WriteSettings, ethernetAdapterId),
                (FakeEnvironmentCallKind.ReadSettings, ethernetAdapterId),
            ],
            rollBackCalls
                .Where(call => call.Kind is FakeEnvironmentCallKind.WriteSettings or FakeEnvironmentCallKind.ReadSettings)
                .Select(call => (call.Kind, call.AdapterId!.Value)));
    }

    [Fact]
    public void RollBack_WhenAnAdapterRefusesTheRestoringWrite_ReportsRollbackFailedAndKeepsTheSnapshotEntries()
    {
        Guid restorableAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid adapterRefusingRestoreId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        AppliedDnsChange appliedChange = dnsChanger.Apply(TargetSettings).AppliedChange!;
        environment.RefuseEveryWrite(adapterRefusingRestoreId);

        PrivilegedDnsChangeResult result = dnsChanger.RollBack(appliedChange);

        Assert.Equal(ElevatedHelperOutcome.RollbackFailed, result.Outcome);
        Assert.Contains("Ethernet", result.Detail, StringComparison.Ordinal);

        // The adapter that could be restored was still restored.
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(restorableAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9Settings, environment.GetCurrentSettings(adapterRefusingRestoreId));

        AdapterDnsSnapshot entryOfAdapterLeftChanged = environment.StoredSnapshot.Adapters.Single(entry => entry.AdapterId == adapterRefusingRestoreId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, entryOfAdapterLeftChanged.SettingsBeforeChange);
        Assert.Contains(environment.StoredSnapshot.Adapters, entry => entry.AdapterId == restorableAdapterId);
    }

    [Fact]
    public void RollBack_WhenARestoringWriteIsAcceptedButNotReflectedOnReadBack_ReportsRollbackFailed()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        AppliedDnsChange appliedChange = dnsChanger.Apply(TargetSettings).AppliedChange!;
        environment.AcceptWritesWithoutApplyingThem(wifiAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.RollBack(appliedChange);

        Assert.Equal(ElevatedHelperOutcome.RollbackFailed, result.Outcome);
        Assert.Contains(environment.StoredSnapshot.Adapters, entry => entry.AdapterId == wifiAdapterId);
    }

    // ---- Keep ----

    [Fact]
    public void Keep_WritesNothingAndLeavesTheSnapshotInPlace()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        AppliedDnsChange appliedChange = dnsChanger.Apply(TargetSettings).AppliedChange!;
        int callCountBeforeKeep = environment.CallLog.Count;
        DnsSettingsSnapshot storedSnapshotBeforeKeep = environment.StoredSnapshot;

        PrivilegedDnsChangeResult result = PrivilegedDnsChanger.Keep(appliedChange);

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Equal(callCountBeforeKeep, environment.CallLog.Count);
        Assert.Same(storedSnapshotBeforeKeep, environment.StoredSnapshot);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, environment.GetCurrentSettings(wifiAdapterId));
        AdapterDnsSnapshot keptEntry = Assert.Single(environment.StoredSnapshot.Adapters);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, keptEntry.SettingsBeforeChange);
    }

    [Fact]
    public void SecondApply_ReplacesTheEntryOfTheAdapterItChangesAndKeepsTheEntriesOfOtherAdapters()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("USB Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        dnsChanger.Apply(TargetSettings);

        // The USB adapter is unplugged, so the second change only concerns Wi-Fi.
        environment.RemoveAdapter(ethernetAdapterId);
        environment.AdvanceClock(TimeSpan.FromHours(1));
        DateTimeOffset timeOfSecondChange = environment.UtcNow;

        PrivilegedDnsChangeResult secondResult = dnsChanger.Apply(AdapterDnsSettings.Automatic);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, secondResult.Outcome);
        Assert.Equal(2, environment.StoredSnapshot.Adapters.Count);

        AdapterDnsSnapshot wifiEntry = environment.StoredSnapshot.Adapters.Single(entry => entry.AdapterId == wifiAdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, wifiEntry.SettingsBeforeChange);
        Assert.Equal(timeOfSecondChange, wifiEntry.CapturedAtUtc);

        AdapterDnsSnapshot ethernetEntry = environment.StoredSnapshot.Adapters.Single(entry => entry.AdapterId == ethernetAdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, ethernetEntry.SettingsBeforeChange);
    }

    // ---- RestorePrevious ----

    [Fact]
    public void RestorePrevious_WithNothingSaved_ReportsNoChangeNeeded()
    {
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.Quad9SettingsOnWifi);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, result.Outcome);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
    }

    [Fact]
    public void RestorePrevious_WhenTheStoredSnapshotCannotBeTrusted_FailsWithoutWriting()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.Quad9SettingsOnWifi);
        environment.StoredSnapshot = new DnsSettingsSnapshot([DnsChangeTestData.CreateSnapshotEntry(wifiAdapterId, DnsChangeTestData.ManualRouterSettings)]);
        environment.CanSnapshotBeLoaded = false;

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Empty(environment.SnapshotsOfSaveAttempts);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, environment.GetCurrentSettings(wifiAdapterId));
    }

    [Fact]
    public void RestorePrevious_RestoresEachSavedAdapterAndRemovesItsEntry()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        dnsChanger.Apply(TargetSettings);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Null(result.AppliedChange);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, environment.GetCurrentSettings(ethernetAdapterId));
        Assert.Empty(environment.StoredSnapshot.Adapters);
    }

    [Fact]
    public void RestorePrevious_SkipsAndKeepsTheEntryOfAnAdapterThatIsNoLongerPresent()
    {
        Guid presentAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid unpluggedAdapterId = environment.AddActiveHardwareEthernetAdapter("USB Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        dnsChanger.Apply(TargetSettings);
        environment.RemoveAdapter(unpluggedAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.DoesNotContain(unpluggedAdapterId, environment.AdapterIdsOfWriteAttempts.Skip(2));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(presentAdapterId));
        AdapterDnsSnapshot keptEntry = Assert.Single(environment.StoredSnapshot.Adapters);
        Assert.Equal(unpluggedAdapterId, keptEntry.AdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, keptEntry.SettingsBeforeChange);
    }

    [Fact]
    public void RestorePrevious_WhenOnlyAbsentAdaptersAreSaved_ReportsNoChangeNeededAndKeepsTheirEntries()
    {
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.Quad9SettingsOnWifi);
        DnsSettingsSnapshot snapshotOfAnAbsentAdapter = new([DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualRouterSettings)]);
        environment.StoredSnapshot = snapshotOfAnAbsentAdapter;

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.NoChangeNeeded, result.Outcome);
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        Assert.Same(snapshotOfAnAbsentAdapter, environment.StoredSnapshot);
    }

    [Fact]
    public void RestorePrevious_WhenAnAdapterCannotBeRestored_FailsAndKeepsOnlyThatEntry()
    {
        Guid restorableAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        Guid adapterRefusingRestoreId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualEncryptedSettings);
        dnsChanger.Apply(TargetSettings);
        environment.RefuseEveryWrite(adapterRefusingRestoreId);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Contains("Ethernet", result.Detail, StringComparison.Ordinal);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(restorableAdapterId));
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9Settings, environment.GetCurrentSettings(adapterRefusingRestoreId));

        AdapterDnsSnapshot keptEntry = Assert.Single(environment.StoredSnapshot.Adapters);
        Assert.Equal(adapterRefusingRestoreId, keptEntry.AdapterId);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualEncryptedSettings, keptEntry.SettingsBeforeChange);
    }

    [Fact]
    public void RestorePrevious_WhenARestoringWriteIsNotReflectedOnReadBack_FailsAndKeepsTheEntry()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        dnsChanger.Apply(TargetSettings);
        environment.AcceptWritesWithoutApplyingThem(wifiAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        AdapterDnsSnapshot keptEntry = Assert.Single(environment.StoredSnapshot.Adapters);
        Assert.Equal(wifiAdapterId, keptEntry.AdapterId);
    }

    [Fact]
    public void Apply_WhenAnAdapterRefusesEveryWrite_ReportsFailedBecauseNothingWasLeftChanged()
    {
        // The adapter never accepted the new settings, so it still has its earlier ones.
        // That is a failed change, not a failed rollback.
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
        environment.RefuseEveryWrite(wifiAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    // ---- Wi-Fi: Quad9 for the connected network only ----

    /// <summary>What the network's own list held before the change: servers handed out by a hotel's network, say.</summary>
    private static AdapterDnsSettings NetworkProvidedSettings => new([IPAddress.Parse("10.20.0.1")], [], []);

    private static AdapterDnsSettings WifiSettingsWithOwnNetworkList => new([], [], []) { NetworkProfile = NetworkProvidedSettings };

    [Fact]
    public void Apply_OnWifi_WritesQuad9ToTheNetworkAndLeavesTheAdapterListAutomatic()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", AdapterDnsSettings.Automatic);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        AdapterDnsSettings written = environment.GetCurrentSettings(wifiAdapterId);
        Assert.Empty(written.Ipv4Servers);
        Assert.Empty(written.Ipv6Servers);
        Assert.Empty(written.DnsOverHttpsServerSettings);
        AdapterDnsSettings networkPart = Assert.IsType<AdapterDnsSettings>(written.NetworkProfile);
        Assert.Equal(["9.9.9.9", "149.112.112.112"], networkPart.Ipv4Servers.Select(server => server.ToString()));
        Assert.Equal(["2620:fe::fe", "2620:fe::9"], networkPart.Ipv6Servers.Select(server => server.ToString()));
        Assert.All(networkPart.DnsOverHttpsServerSettings, setting =>
        {
            Assert.Equal("https://dns.quad9.net/dns-query", setting.DnsOverHttpsTemplate);
            Assert.False(setting.AllowsFallbackToPlaintext);
        });
        Assert.Equal(4, networkPart.DnsOverHttpsServerSettings.Count);
    }

    [Fact]
    public void Apply_OnEthernet_KeepsQuad9OnTheAdapterAndNeverTouchesANetworkPart()
    {
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", AdapterDnsSettings.Automatic);

        dnsChanger.Apply(TargetSettings);

        DnsChangeTestData.AssertSameSettings(TargetSettings, environment.GetCurrentSettings(ethernetAdapterId));
        Assert.Null(environment.GetCurrentSettings(ethernetAdapterId).NetworkProfile);
        Assert.DoesNotContain(
            environment.CallLog,
            call => call.Kind == FakeEnvironmentCallKind.ReadSettings && call.AdapterId == ethernetAdapterId && call.IncludedNetworkProfile);
    }

    [Fact]
    public void Apply_OnWifiThatHasQuad9ForEveryNetwork_MovesItToTheNetworkOnly()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", TargetSettings);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.Quad9SettingsOnWifi, environment.GetCurrentSettings(wifiAdapterId));
        Assert.Empty(environment.GetCurrentSettings(wifiAdapterId).Ipv4Servers);
    }

    [Fact]
    public void Apply_OnWifi_SavesTheNetworkListBeforeTheFirstWrite()
    {
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);

        dnsChanger.Apply(TargetSettings);

        IReadOnlyList<FakeEnvironmentCall> callLog = environment.CallLog;
        int indexOfFirstWrite = IndexOfFirstCall(callLog, FakeEnvironmentCallKind.WriteSettings);
        DnsSettingsSnapshot snapshotSavedBeforeFirstWrite = callLog[IndexOfFirstCall(callLog, FakeEnvironmentCallKind.SaveSnapshot)].Snapshot!;
        Assert.True(IndexOfFirstCall(callLog, FakeEnvironmentCallKind.SaveSnapshot) < indexOfFirstWrite);
        AdapterDnsSettings saved = Assert.Single(snapshotSavedBeforeFirstWrite.Adapters).SettingsBeforeChange;
        Assert.Equal(["10.20.0.1"], saved.NetworkProfile!.Ipv4Servers.Select(server => server.ToString()));
    }

    [Fact]
    public void Apply_OnWifi_WhenTheNetworkListIsNotReflectedOnReadBack_FailsAndPutsTheAdapterBack()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", TargetSettings);
        environment.AcceptWritesWithoutApplyingTheNetworkPart(wifiAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(TargetSettings);

        // The adapter list was cleared by the write, but Quad9 never reached the network's
        // list, so the change must not be reported as applied and Quad9 must still be there.
        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Null(result.AppliedChange);
        DnsChangeTestData.AssertSameSettings(TargetSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    [Fact]
    public void RollBack_OnWifi_PutsBackBothTheAdapterListAndTheNetworkList()
    {
        AdapterDnsSettings before = ManualRouterOnAdapterAndOwnNetworkList;
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", before);
        AppliedDnsChange appliedChange = dnsChanger.Apply(TargetSettings).AppliedChange!;

        PrivilegedDnsChangeResult result = dnsChanger.RollBack(appliedChange);

        Assert.Equal(ElevatedHelperOutcome.RolledBack, result.Outcome);
        AdapterDnsSettings current = environment.GetCurrentSettings(wifiAdapterId);
        Assert.Equal(["192.168.1.1"], current.Ipv4Servers.Select(server => server.ToString()));
        Assert.Equal(["10.20.0.1"], current.NetworkProfile!.Ipv4Servers.Select(server => server.ToString()));
    }

    [Fact]
    public void RestorePrevious_OnWifi_PutsBackBothListsAndUsesUpTheEntry()
    {
        AdapterDnsSettings before = ManualRouterOnAdapterAndOwnNetworkList;
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", before);
        dnsChanger.Apply(TargetSettings);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        AdapterDnsSettings current = environment.GetCurrentSettings(wifiAdapterId);
        Assert.Equal(["192.168.1.1"], current.Ipv4Servers.Select(server => server.ToString()));
        Assert.Equal(["10.20.0.1"], current.NetworkProfile!.Ipv4Servers.Select(server => server.ToString()));
        Assert.Empty(environment.StoredSnapshot.Adapters);
    }

    [Fact]
    public void RestorePrevious_OnWifi_WhenTheNetworkListIsNotReflectedOnReadBack_FailsAndKeepsTheEntry()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);
        environment.AcceptWritesWithoutApplyingTheNetworkPart(wifiAdapterId);

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Equal(wifiAdapterId, Assert.Single(environment.StoredSnapshot.Adapters).AdapterId);
    }

    [Fact]
    public void Apply_Automatic_OnWifiThatHasQuad9ForTheNetwork_ClearsBothLists()
    {
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.Quad9SettingsOnWifi);

        PrivilegedDnsChangeResult result = dnsChanger.Apply(AdapterDnsSettings.Automatic);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        AdapterDnsSettings current = environment.GetCurrentSettings(wifiAdapterId);
        Assert.Empty(current.Ipv4Servers);
        Assert.Empty(current.NetworkProfile!.Ipv4Servers);
        Assert.Empty(current.NetworkProfile.Ipv6Servers);
    }

    // The captain's choice on the review of this change: a saved network setting is put back
    // only on the network it was saved on, and the person is told where to reconnect.
    private const string HomeNetwork = "AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000";
    private const string OfficeNetwork = "BBBB1111BBBB1111BBBB1111BBBB1111BBBB1111BBBB1111BBBB1111BBBB1111";

    [Fact]
    public void RestorePrevious_OnWifi_FromAnotherNetwork_WritesNothingThereAndKeepsTheEntry()
    {
        environment.ConnectedNetworkDigest = HomeNetwork;
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);
        AdapterDnsSettings quad9OnHome = environment.GetCurrentSettings(wifiAdapterId);
        Assert.Equal(HomeNetwork, Assert.Single(environment.StoredSnapshot.Adapters).NetworkNameDigest);

        environment.ConnectedNetworkDigest = OfficeNetwork;
        int writesBefore = environment.CallLog.Count(call => call.Kind == FakeEnvironmentCallKind.WriteSettings);
        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, result.Outcome);
        Assert.Equal(writesBefore, environment.CallLog.Count(call => call.Kind == FakeEnvironmentCallKind.WriteSettings));
        Assert.Equal(quad9OnHome, environment.GetCurrentSettings(wifiAdapterId));
        Assert.Equal(wifiAdapterId, Assert.Single(environment.StoredSnapshot.Adapters).AdapterId);
    }

    [Fact]
    public void RestorePrevious_OnWifi_FromAnotherNetwork_NamesTheNetworkWindowsStillKeeps()
    {
        environment.ConnectedNetworkDigest = HomeNetwork;
        environment.SavedNetworkNamesByDigest[HomeNetwork] = "Home 5G";
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);
        environment.ConnectedNetworkDigest = OfficeNetwork;

        Assert.Equal("Home 5G", dnsChanger.RestorePrevious().WaitingForNetworkName);
    }

    [Fact]
    public void RestorePrevious_OnWifi_FromAnotherNetwork_NamesNothingWhenWindowsNoLongerKeepsIt()
    {
        environment.ConnectedNetworkDigest = HomeNetwork;
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);
        environment.ConnectedNetworkDigest = OfficeNetwork;

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, result.Outcome);
        Assert.Null(result.WaitingForNetworkName);
    }

    [Fact]
    public void RestorePrevious_OnWifi_BackOnTheNetworkItWasSavedOn_PutsBothSettingsBack()
    {
        environment.ConnectedNetworkDigest = HomeNetwork;
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);
        environment.ConnectedNetworkDigest = OfficeNetwork;
        dnsChanger.RestorePrevious();
        environment.ConnectedNetworkDigest = HomeNetwork;

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        DnsChangeTestData.AssertSameSettings(WifiSettingsWithOwnNetworkList, environment.GetCurrentSettings(wifiAdapterId));
        Assert.Empty(environment.StoredSnapshot.Adapters);
    }

    [Fact]
    public void RestorePrevious_OnWifi_WhenWindowsNamesNoNetworkNow_WaitsLikeAnotherNetwork()
    {
        environment.ConnectedNetworkDigest = HomeNetwork;
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);

        environment.ConnectedNetworkDigest = null;

        Assert.Equal(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, dnsChanger.RestorePrevious().Outcome);
    }

    [Fact]
    public void RestorePrevious_PutsBackWiredAdapters_WhileTheWifiEntryWaitsForItsNetwork()
    {
        environment.ConnectedNetworkDigest = HomeNetwork;
        environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        Guid ethernetAdapterId = environment.AddActiveHardwareEthernetAdapter("Ethernet", DnsChangeTestData.ManualRouterSettings);
        dnsChanger.Apply(TargetSettings);
        environment.ConnectedNetworkDigest = OfficeNetwork;

        PrivilegedDnsChangeResult result = dnsChanger.RestorePrevious();

        Assert.Equal(ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, result.Outcome);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(ethernetAdapterId));
        Assert.DoesNotContain(environment.StoredSnapshot.Adapters, adapter => adapter.AdapterId == ethernetAdapterId);
        Assert.Single(environment.StoredSnapshot.Adapters);
    }

    [Fact]
    public void RestorePrevious_OnWifi_WhenNoNetworkWasNamedWhenSaved_RestoresAsBefore()
    {
        environment.ConnectedNetworkDigest = null;
        Guid wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", WifiSettingsWithOwnNetworkList);
        dnsChanger.Apply(TargetSettings);
        environment.ConnectedNetworkDigest = OfficeNetwork;

        Assert.Equal(ElevatedHelperOutcome.Succeeded, dnsChanger.RestorePrevious().Outcome);
        DnsChangeTestData.AssertSameSettings(WifiSettingsWithOwnNetworkList, environment.GetCurrentSettings(wifiAdapterId));
    }

    private static AdapterDnsSettings ManualRouterOnAdapterAndOwnNetworkList =>
        DnsChangeTestData.ManualRouterSettings with { NetworkProfile = NetworkProvidedSettings };
}
