using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Preferences;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Preferences are read from a file any program running as the user can edit. Whatever is
/// in it, loading must not throw, and anything unreadable must give the defaults, which
/// change nothing.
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
    public void Default_ShowsNotifications()
    {
        Assert.True(AppPreferences.Default.ShowNotifications);
    }

    [Fact]
    public void AFileWrittenBeforeTheNotificationSettingExisted_IsStillRead_WithNotificationsOn()
    {
        File.WriteAllText(FilePath, "{ \"KeepDnsSettingsBetweenRuns\": false, \"LastAppliedProfileId\": \"quad9-secure\" }");

        Assert.True(new AppPreferencesStore(FilePath).Load().ShowNotifications);
    }

    [Fact]
    public void TurningNotificationsOff_IsRemembered()
    {
        AppPreferencesStore store = new(FilePath);

        Assert.True(store.TrySave(AppPreferences.Default with { ShowNotifications = false }));

        Assert.False(new AppPreferencesStore(FilePath).Load().ShowNotifications);
    }

    [Fact]
    public void TheNoteOfAChangeThatAwaitsItsCheck_IsRemembered_AndGoneWhenRemoved()
    {
        AppPreferencesStore store = new(FilePath);
        DnsGuardian.Core.DnsChange.DnsChangeAwaitingItsCheck note = new(new DateTimeOffset(2026, 12, 12, 1, 29, 13, TimeSpan.Zero), "quad9-secure");

        Assert.True(store.TrySave(AppPreferences.Default with { ChangeAwaitingItsCheck = note }));
        Assert.Equal(note, new AppPreferencesStore(FilePath).Load().ChangeAwaitingItsCheck);

        Assert.True(store.TrySave(AppPreferences.Default));
        Assert.Null(new AppPreferencesStore(FilePath).Load().ChangeAwaitingItsCheck);
        Assert.DoesNotContain("ChangeAwaitingItsCheck", File.ReadAllText(FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void ANoteWithAnOverlongProfileIdentifier_IsNotBelieved()
    {
        string overlongIdentifier = new('a', DnsGuardian.Core.DnsChange.DnsChangeAwaitingItsCheck.MaximumProfileIdLength + 1);
        File.WriteAllText(FilePath, "{ \"ShowNotifications\": false, \"ChangeAwaitingItsCheck\": { \"AppliedAtUtc\": \"2026-12-12T01:29:13+00:00\", \"ProfileId\": \"" + overlongIdentifier + "\" } }");

        Assert.Equal(AppPreferences.Default, new AppPreferencesStore(FilePath).Load());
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
        AppPreferences preferences = new() { ShowNotifications = false, HasSeenIntroduction = true, HasOfferedStartWithWindows = true, HasSaidAppKeepsRunning = true };

        Assert.True(store.TrySave(preferences));

        Assert.Equal(preferences, new AppPreferencesStore(FilePath).Load());
    }

    [Fact]
    public void TheOfferToStartWithWindows_IsNotYetMade_OnANewInstallationOrAfterAnUpgrade()
    {
        Assert.False(AppPreferences.Default.HasOfferedStartWithWindows);
        Assert.False(AppPreferences.Default.HasSetStartWithWindowsOnce);
        Assert.False(AppPreferences.Default.HasSaidAppKeepsRunning);

        File.WriteAllText(FilePath, """{ "KeepDnsSettingsBetweenRuns": true, "LastAppliedProfileId": null, "ShowNotifications": true, "HasSeenIntroduction": true }""");
        Assert.False(new AppPreferencesStore(FilePath).Load().HasOfferedStartWithWindows);
    }

    [Fact]
    public void AFileFromABuildThatHadTheChoiceToKeepDnsSettings_IsStillRead_AndTheRetiredValuesAreDropped()
    {
        // The choice was removed on 2026-12-08. A person who had turned it off keeps
        // their other choices, and the next save no longer writes the retired values.
        File.WriteAllText(FilePath, """{ "KeepDnsSettingsBetweenRuns": false, "LastAppliedProfileId": "quad9-secure", "ShowNotifications": false, "HasPreviousSettingsToRestore": true, "HasSeenIntroduction": true }""");
        AppPreferencesStore store = new(FilePath);

        AppPreferences preferences = store.Load();

        Assert.False(preferences.ShowNotifications);
        Assert.True(preferences.HasSeenIntroduction);
        Assert.Null(preferences.KeepDnsSettingsBetweenRuns);
        Assert.Null(preferences.LastAppliedProfileId);
        Assert.Null(preferences.HasPreviousSettingsToRestore);

        Assert.True(store.TrySave(preferences));
        string savedText = File.ReadAllText(FilePath);
        Assert.DoesNotContain("KeepDnsSettingsBetweenRuns", savedText, StringComparison.Ordinal);
        Assert.DoesNotContain("LastAppliedProfileId", savedText, StringComparison.Ordinal);
        Assert.DoesNotContain("HasPreviousSettingsToRestore", savedText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"ShowNotifications":"no"}""")]
    [InlineData("""{"KeepDnsSettingsBetweenRuns":"no","LastAppliedProfileId":null}""")]
    [InlineData("""{"ShowNotifications":false,"Extra":1}""")]
    public void DamagedOrUnexpectedFile_GivesTheDefaults(string fileText)
    {
        File.WriteAllText(FilePath, fileText);

        Assert.Equal(AppPreferences.Default, new AppPreferencesStore(FilePath).Load());
    }

    [Fact]
    public void TheNoteOfAKeptChange_IsKept_AndAFileThatNamesTooManyConnectionsIsNotBelieved()
    {
        AppPreferencesStore store = new(FilePath);
        Guid adapterId = Guid.NewGuid();
        DateTimeOffset madeAtUtc = new(2026, 12, 8, 20, 12, 0, TimeSpan.Zero);

        Assert.True(store.TrySave(AppPreferences.Default with
        {
            KeptChange = new DnsGuardian.Core.DnsChange.KeptDnsChange(madeAtUtc, [adapterId]),
            IsKeptChangeNoteStarted = true,
        }));

        AppPreferences loaded = new AppPreferencesStore(FilePath).Load();
        Assert.True(loaded.IsKeptChangeNoteStarted);
        Assert.NotNull(loaded.KeptChange);
        Assert.Equal(madeAtUtc, loaded.KeptChange.MadeAtUtc);
        Assert.Equal([adapterId], loaded.KeptChange.AdapterIds);

        // Without a note the name is not written at all.
        Assert.True(store.TrySave(AppPreferences.Default));
        Assert.DoesNotContain("\"KeptChange\"", File.ReadAllText(FilePath), StringComparison.Ordinal);

        List<Guid> tooMany = Enumerable.Range(0, DnsGuardian.Core.DnsChange.KeptDnsChange.MaximumAdapterCount + 1).Select(_ => Guid.NewGuid()).ToList();
        Assert.True(store.TrySave(AppPreferences.Default with { ShowNotifications = false, KeptChange = new DnsGuardian.Core.DnsChange.KeptDnsChange(madeAtUtc, tooMany) }));
        Assert.Equal(AppPreferences.Default, new AppPreferencesStore(FilePath).Load());
    }

    [Fact]
    public void WhenTheFolderDoesNotExist_SavingReportsFailureInsteadOfThrowing()
    {
        AppPreferencesStore store = new(Path.Combine(directoryPath, "missing-folder", "preferences.json"));

        Assert.False(store.TrySave(AppPreferences.Default));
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
}
