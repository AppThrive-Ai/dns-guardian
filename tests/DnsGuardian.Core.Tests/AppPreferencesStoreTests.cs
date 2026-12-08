using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Preferences;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Preferences are read from a file any program running as the user can edit. Whatever is
/// in it, loading must not throw, and anything unreadable must give the defaults, which
/// offer nothing and change nothing.
/// </summary>
public sealed class AppPreferencesStoreTests : IDisposable
{
    private readonly string directoryPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Preferences." + Guid.NewGuid().ToString("N"));

    public AppPreferencesStoreTests()
    {
        Directory.CreateDirectory(directoryPath);
    }

    private string FilePath => Path.Combine(directoryPath, "preferences.json");

    public void Dispose()
    {
        Directory.Delete(directoryPath, recursive: true);
    }

    [Fact]
    public void Default_KeepsDnsSettingsBetweenRuns_AndRemembersNoProvider()
    {
        // The default is the behavior the PRD describes: settings stay, nothing is asked.
        Assert.True(AppPreferences.Default.KeepDnsSettingsBetweenRuns);
        Assert.Null(AppPreferences.Default.LastAppliedProfileId);
    }

    [Fact]
    public void Default_ShowsNotifications()
    {
        Assert.True(AppPreferences.Default.ShowNotifications);
    }

    [Fact]
    public void AFileWrittenBeforeTheNotificationSettingExisted_IsStillRead_WithNotificationsOn()
    {
        File.WriteAllText(FilePath, "{ \"KeepDnsSettingsBetweenRuns\": false, \"LastAppliedProfileId\": \"quad9-secure\" }");

        AppPreferences loaded = new AppPreferencesStore(FilePath).Load();

        Assert.False(loaded.KeepDnsSettingsBetweenRuns);
        Assert.Equal("quad9-secure", loaded.LastAppliedProfileId);
        Assert.True(loaded.ShowNotifications);
    }

    [Fact]
    public void TurningNotificationsOff_IsRemembered()
    {
        AppPreferencesStore store = new(FilePath);

        Assert.True(store.TrySave(AppPreferences.Default with { ShowNotifications = false }));

        Assert.False(new AppPreferencesStore(FilePath).Load().ShowNotifications);
    }

    [Fact]
    public void WithoutAFile_TheDefaultsAreLoaded()
    {
        Assert.Equal(AppPreferences.Default, new AppPreferencesStore(FilePath).Load());
    }

    [Fact]
    public void SavedPreferences_AreLoadedBackUnchanged()
    {
        AppPreferencesStore store = new(FilePath);
        AppPreferences preferences = new(KeepDnsSettingsBetweenRuns: false, LastAppliedProfileId: "user-home-provider");

        Assert.True(store.TrySave(preferences));

        Assert.Equal(preferences, new AppPreferencesStore(FilePath).Load());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"KeepDnsSettingsBetweenRuns":false}""")]
    [InlineData("""{"KeepDnsSettingsBetweenRuns":"no","LastAppliedProfileId":null}""")]
    [InlineData("""{"KeepDnsSettingsBetweenRuns":false,"LastAppliedProfileId":""}""")]
    [InlineData("""{"KeepDnsSettingsBetweenRuns":false,"LastAppliedProfileId":null,"Extra":1}""")]
    public void DamagedOrUnexpectedFile_GivesTheDefaults(string fileText)
    {
        File.WriteAllText(FilePath, fileText);

        Assert.Equal(AppPreferences.Default, new AppPreferencesStore(FilePath).Load());
    }

    [Fact]
    public void OverlongProviderIdentifier_GivesTheDefaults()
    {
        File.WriteAllText(FilePath, $$"""{"KeepDnsSettingsBetweenRuns":false,"LastAppliedProfileId":"{{new string('a', 65)}}"}""");

        Assert.Equal(AppPreferences.Default, new AppPreferencesStore(FilePath).Load());
    }

    [Fact]
    public void WhenTheFolderDoesNotExist_SavingReportsFailureInsteadOfThrowing()
    {
        AppPreferencesStore store = new(Path.Combine(directoryPath, "missing-folder", "preferences.json"));

        Assert.False(store.TrySave(AppPreferences.Default));
    }

    [Fact]
    public void WhetherThereArePreviousSettingsToRestore_IsFalseForANewInstallation_AndIsKept()
    {
        Assert.False(AppPreferences.Default.HasPreviousSettingsToRestore);

        AppPreferencesStore store = new(FilePath);
        Assert.True(store.TrySave(AppPreferences.Default with { HasPreviousSettingsToRestore = true }));

        Assert.True(new AppPreferencesStore(FilePath).Load().HasPreviousSettingsToRestore);
    }

    [Fact]
    public void TheIntroduction_IsNotYetSeen_OnANewInstallationOrAfterAnUpgrade_AndBeingSeenIsKept()
    {
        Assert.False(AppPreferences.Default.HasSeenIntroduction);

        // A file from a build that had no introduction: the person upgrading sees it once.
        File.WriteAllText(FilePath, """{ "KeepDnsSettingsBetweenRuns": true, "LastAppliedProfileId": null }""");
        AppPreferencesStore store = new(FilePath);
        Assert.False(store.Load().HasSeenIntroduction);

        Assert.True(store.TrySave(store.Load() with { HasSeenIntroduction = true }));
        Assert.True(new AppPreferencesStore(FilePath).Load().HasSeenIntroduction);
    }

    [Fact]
    public void AFileWrittenBeforeTheRecordExisted_HasNoRecordYet()
    {
        File.WriteAllText(FilePath, """{ "KeepDnsSettingsBetweenRuns": true, "LastAppliedProfileId": "quad9-secure" }""");

        Assert.Null(new AppPreferencesStore(FilePath).Load().HasPreviousSettingsToRestore);
    }

    [Theory]
    [InlineData(DnsChangeAttribution.DnsGuardian, true)]
    [InlineData(DnsChangeAttribution.Unknown, false)]
    [InlineData(DnsChangeAttribution.NetworkContext, false)]
    public void ARecordThatWasNeverStarted_StartsFromWhoMadeTheMostRecentChange(DnsChangeAttribution attribution, bool expectedRecord)
    {
        AppPreferences preferencesWithoutRecord = AppPreferences.Default with { HasPreviousSettingsToRestore = null };

        Assert.Equal(expectedRecord, preferencesWithoutRecord.WithRestoreRecordStarted(CreateChange(attribution)).HasPreviousSettingsToRestore);
    }

    [Fact]
    public void ARecordThatWasNeverStarted_StartsAsNo_WhenTheHistoryIsEmpty()
    {
        AppPreferences preferencesWithoutRecord = AppPreferences.Default with { HasPreviousSettingsToRestore = null };

        Assert.False(preferencesWithoutRecord.WithRestoreRecordStarted(mostRecentChange: null).HasPreviousSettingsToRestore);
    }

    [Fact]
    public void ARecordThatExists_IsNotChangedByTheHistory()
    {
        // After a restore the record says "no", although the restore itself is a change
        // made by DNS Guardian: the history must not turn it back to "yes".
        AppPreferences preferencesAfterRestore = AppPreferences.Default with { HasPreviousSettingsToRestore = false };

        Assert.False(preferencesAfterRestore.WithRestoreRecordStarted(CreateChange(DnsChangeAttribution.DnsGuardian)).HasPreviousSettingsToRestore);
    }

    private static DnsConfigurationChangeEvent CreateChange(DnsChangeAttribution attribution)
    {
        RecordedAdapterDnsConfiguration configuration = new(
            MonitoringTestData.EthernetAdapterId,
            "Ethernet",
            [new RecordedDnsServer("192.168.1.1", DnsServerEncryptionConfiguration.NotConfigured, null)],
            [],
            DnsServerSource.AutomaticFromNetwork,
            DnsServerSource.Unknown);

        return new DnsConfigurationChangeEvent(MonitoringTestData.StartTime, null, configuration, ObservationTrigger.DnsConfigurationChangeSignal, attribution);
    }
}
