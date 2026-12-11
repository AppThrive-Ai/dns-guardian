using System.Text;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The monitoring file can be edited by any program running as the user. Whatever is in it,
/// loading must not throw, and a file that is not entirely as DNS Guardian writes it is not
/// used at all. The file holds configuration only.
/// </summary>
public sealed class DnsMonitoringStateStoreTests : IDisposable
{
    private readonly string directoryPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Monitoring." + Guid.NewGuid().ToString("N"));

    public DnsMonitoringStateStoreTests()
    {
        Directory.CreateDirectory(directoryPath);
    }

    private string FilePath => Path.Combine(directoryPath, "monitoring.json");

    public void Dispose()
    {
        Directory.Delete(directoryPath, recursive: true);
    }

    private static RecordedAdapterDnsConfiguration CreateAdapter(string serverAddress = "9.9.9.9", string? dnsOverHttpsTemplate = "https://dns.quad9.net/dns-query")
    {
        return new RecordedAdapterDnsConfiguration(
            MonitoringTestData.EthernetAdapterId,
            "Ethernet",
            [new RecordedDnsServer(serverAddress, DnsServerEncryptionConfiguration.DnsOverHttpsRequired, dnsOverHttpsTemplate)],
            [],
            DnsServerSource.ManuallyConfigured,
            DnsServerSource.Unknown);
    }

    private static DnsMonitoringState CreateState(RecordedAdapterDnsConfiguration? adapter = null, int changeCount = 1)
    {
        RecordedAdapterDnsConfiguration rememberedAdapter = adapter ?? CreateAdapter();
        List<DnsConfigurationChangeEvent> changes = Enumerable.Range(0, changeCount)
            .Select(changeNumber => new DnsConfigurationChangeEvent(
                MonitoringTestData.StartTime.AddMinutes(changeNumber),
                changeNumber == 0 ? null : CreateAdapter("192.168.1.1", dnsOverHttpsTemplate: null),
                rememberedAdapter,
                ObservationTrigger.DnsConfigurationChangeSignal,
                DnsChangeAttribution.DnsGuardian))
            .ToList();

        return new DnsMonitoringState(true, [rememberedAdapter], DnsProtectionState.DnsSecured, "Quad9||", "Quad9", "9.9.9.9", changes);
    }

    private DnsMonitoringState SaveAndLoad(DnsMonitoringState state)
    {
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(state));
        return new DnsMonitoringStateStore(FilePath).Load();
    }

    [Fact]
    public void WithoutAFile_NothingIsRemembered()
    {
        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void ASavedState_IsLoadedBackUnchanged()
    {
        DnsMonitoringState state = CreateState(changeCount: 3);

        DnsMonitoringState loaded = SaveAndLoad(state);

        Assert.True(loaded.HasObservedBefore);
        Assert.Equal(DnsProtectionState.DnsSecured, loaded.LastStateWithInternet);
        Assert.Equal("Quad9||", loaded.LastProviderKey);
        Assert.Equal("Quad9", loaded.LastProviderDescription);
        Assert.Equal("9.9.9.9", loaded.LastDnsServerKey);
        Assert.DoesNotContain("HasDnsServers", File.ReadAllText(FilePath), StringComparison.Ordinal);
        Assert.Equal(state.LastObservedAdapters, loaded.LastObservedAdapters);
        Assert.Equal(state.RecentChanges, loaded.RecentChanges);
    }

    [Fact]
    public void TheEmptyState_CanBeSavedAndLoaded()
    {
        DnsMonitoringState loaded = SaveAndLoad(DnsMonitoringState.Empty);

        Assert.False(loaded.HasObservedBefore);
        Assert.Empty(loaded.RecentChanges);
        Assert.Null(loaded.LastStateWithInternet);
    }

    [Fact]
    public void TheFile_HoldsConfigurationOnly()
    {
        SaveAndLoad(CreateState());

        string fileText = File.ReadAllText(FilePath);

        // Adapter, servers, encryption settings, time, trigger and attribution. Nothing else
        // has a place in the file: no lookups, no websites, no network names.
        Assert.Contains("\"ServerAddress\": \"9.9.9.9\"", fileText, StringComparison.Ordinal);
        Assert.DoesNotContain("Lookup", fileText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Domain", fileText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ssid", fileText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"HasObservedBefore\":true}")]
    public void ADamagedFile_IsNotUsed(string fileText)
    {
        File.WriteAllText(FilePath, fileText);

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void AFileWithAMemberDnsGuardianDoesNotWrite_IsNotUsed()
    {
        SaveAndLoad(CreateState());
        string fileText = File.ReadAllText(FilePath);
        Assert.Contains("\"HasObservedBefore\": true,", fileText, StringComparison.Ordinal);
        File.WriteAllText(FilePath, fileText.Replace("\"HasObservedBefore\": true,", "\"HasObservedBefore\": true, \"Extra\": 1,", StringComparison.Ordinal));

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Theory]
    [InlineData("\"ServerAddress\": \"9.9.9.9\"", "\"ServerAddress\": \"not an address\"")]
    [InlineData("\"EncryptionConfiguration\": 2", "\"EncryptionConfiguration\": 99")]
    [InlineData("\"Attribution\": 1", "\"Attribution\": 99")]
    [InlineData("\"Trigger\": 3", "\"Trigger\": 99")]
    [InlineData("\"LastStateWithInternet\": 3", "\"LastStateWithInternet\": 99")]
    [InlineData("\"Ipv4DnsServerSource\": 2", "\"Ipv4DnsServerSource\": 99")]
    [InlineData("\"AdapterId\": \"11111111-1111-1111-1111-111111111111\"", "\"AdapterId\": \"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("\"AdapterDisplayName\": \"Ethernet\"", "\"AdapterDisplayName\": null")]
    public void AFileWithAValueThatCannotBeRight_IsNotUsed(string textDnsGuardianWrote, string textPutInItsPlace)
    {
        SaveAndLoad(CreateState());
        string fileText = File.ReadAllText(FilePath);
        Assert.Contains(textDnsGuardianWrote, fileText, StringComparison.Ordinal);
        File.WriteAllText(FilePath, fileText.Replace(textDnsGuardianWrote, textPutInItsPlace, StringComparison.Ordinal));

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void AFileWithMoreChangesThanDnsGuardianKeeps_IsNotUsed()
    {
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(CreateState(changeCount: DnsMonitoringState.MaximumChangeCount + 1)));

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void AFileWithOverlongText_IsNotUsed()
    {
        RecordedAdapterDnsConfiguration adapterWithOverlongName = CreateAdapter() with
        {
            AdapterDisplayName = new string('a', RecordedAdapterDnsConfiguration.MaximumTextLength + 1),
        };
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(CreateState(adapterWithOverlongName)));

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void AnOversizedFile_IsNotRead()
    {
        File.WriteAllText(FilePath, new string(' ', (16 * 1024 * 1024) + 1), Encoding.UTF8);

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    private static DnsConfigurationChangeEvent CreateEntryAboutRules(int nameCount = 2, string name = ".example.test")
    {
        RecordedNameResolutionRule rule = new(
            Enumerable.Range(0, nameCount).Select(nameNumber => $"{nameNumber}{name}").ToList(),
            ["203.0.113.53", "2001:db8::53"],
            IsSetByPolicy: false,
            IsStoredUnderWindowsOwnLabel: true);
        RecordedAdapterDnsConfiguration rulesInPlaceOfAConnection = new(
            DnsConfigurationChangeEvent.RulesForSomeNamesId,
            DnsConfigurationChangeEvent.RulesForSomeNamesTitle,
            [],
            [],
            DnsServerSource.Unknown,
            DnsServerSource.Unknown);
        return new DnsConfigurationChangeEvent(
            MonitoringTestData.StartTime,
            rulesInPlaceOfAConnection,
            rulesInPlaceOfAConnection,
            ObservationTrigger.DnsConfigurationChangeSignal,
            DnsChangeAttribution.Unknown)
        {
            RuleNote = "A rule on this PC now sends lookups of 0.example.test and 1.example.test to 203.0.113.53 and 1 more. DNS Guardian did not set it.",
            RulesThatAppeared = [rule],
            RulesThatAreGone = [rule with { IsStoredUnderWindowsOwnLabel = false, NumberOfNamesNotKept = 3 }],
        };
    }

    [Fact]
    public void AnEntryAboutRules_WithTheirNamesAndServers_IsLoadedBackUnchanged()
    {
        DnsConfigurationChangeEvent entry = CreateEntryAboutRules();
        RememberedNameResolutionRule remembered = new(new string('A', RememberedNameResolutionRule.ContentKeyLength), entry.RulesThatAppeared[0]);
        RememberedNameResolutionRule rememberedWithoutItsNames = new(new string('B', RememberedNameResolutionRule.ContentKeyLength), Content: null);
        DnsMonitoringState state = CreateState() with
        {
            RecentChanges = [entry],
            HasLookedForRulesForSomeNames = true,
            LastRulesForSomeNames = [remembered, rememberedWithoutItsNames],
        };

        DnsMonitoringState loaded = SaveAndLoad(state);

        Assert.Equal(entry, Assert.Single(loaded.RecentChanges));
        Assert.True(loaded.HasLookedForRulesForSomeNames);
        Assert.Equal([remembered, rememberedWithoutItsNames], loaded.LastRulesForSomeNames);
    }

    [Fact]
    public void AFileWrittenBeforeRulesWereKept_IsStillUsed_AndStartsWithoutThem()
    {
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(CreateState()));
        string fileText = File.ReadAllText(FilePath);
        Assert.Contains("\"HasLookedForRulesForSomeNames\": false", fileText, StringComparison.Ordinal);

        // As build 0.1.1146.0 wrote it: without the members added for rules.
        System.Text.Json.Nodes.JsonObject file = System.Text.Json.Nodes.JsonNode.Parse(fileText)!.AsObject();
        Assert.True(file.Remove("HasLookedForRulesForSomeNames"));
        Assert.True(file.Remove("LastRulesForSomeNames"));
        foreach (System.Text.Json.Nodes.JsonNode? change in file["RecentChanges"]!.AsArray())
        {
            Assert.True(change!.AsObject().Remove("RulesThatAppeared"));
            Assert.True(change.AsObject().Remove("RulesThatAreGone"));
        }

        File.WriteAllText(FilePath, file.ToJsonString());

        DnsMonitoringState loaded = new DnsMonitoringStateStore(FilePath).Load();

        Assert.True(loaded.HasObservedBefore);
        Assert.False(loaded.HasLookedForRulesForSomeNames);
        Assert.Empty(loaded.LastRulesForSomeNames);
        Assert.Empty(Assert.Single(loaded.RecentChanges).RulesThatAppeared);
    }

    [Theory]
    [InlineData("\"203.0.113.53\"", "\"not an address\"")]
    [InlineData("\"NumberOfNamesNotKept\": 3", "\"NumberOfNamesNotKept\": -1")]
    public void AnEntryAboutRules_WithAValueThatCannotBeRight_IsNotUsed(string textDnsGuardianWrote, string textPutInItsPlace)
    {
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(CreateState() with { RecentChanges = [CreateEntryAboutRules()] }));
        string fileText = File.ReadAllText(FilePath);
        Assert.Contains(textDnsGuardianWrote, fileText, StringComparison.Ordinal);
        File.WriteAllText(FilePath, fileText.Replace(textDnsGuardianWrote, textPutInItsPlace, StringComparison.Ordinal));

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void AnEntryAboutRules_WithMoreNamesOrALongerNameThanIsKept_IsNotUsed()
    {
        DnsConfigurationChangeEvent withTooManyNames = CreateEntryAboutRules(nameCount: RememberedNameResolutionRule.MaximumNamesKept + 1);
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(CreateState() with { RecentChanges = [withTooManyNames] }));
        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());

        DnsConfigurationChangeEvent withAnOverlongName = CreateEntryAboutRules(name: new string('a', RecordedNameResolutionRule.MaximumNameLength + 1));
        Assert.True(new DnsMonitoringStateStore(FilePath).TrySave(CreateState() with { RecentChanges = [withAnOverlongName] }));
        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void AHistoryAtEveryOneOfItsBounds_StillFitsTheFile()
    {
        // The most names the history keeps, each as long as a name is kept: the file
        // must stay readable, or the whole history would be lost.
        RecordedNameResolutionRule ruleAtItsBounds = new(
            Enumerable.Range(0, RememberedNameResolutionRule.MaximumNamesKept).Select(nameNumber => nameNumber.ToString("D6", System.Globalization.CultureInfo.InvariantCulture) + new string('a', RecordedNameResolutionRule.MaximumNameLength - 6)).ToList(),
            ["203.0.113.53"],
            IsSetByPolicy: true,
            IsStoredUnderWindowsOwnLabel: false);
        List<DnsConfigurationChangeEvent> entries = Enumerable
            .Range(0, DnsMonitoringState.MaximumNamesKeptInHistory / RememberedNameResolutionRule.MaximumNamesKept)
            .Select(entryNumber => CreateEntryAboutRules() with { RulesThatAppeared = [ruleAtItsBounds], RulesThatAreGone = [] })
            .ToList();
        DnsMonitoringState state = CreateState() with
        {
            RecentChanges = entries,
            LastRulesForSomeNames = [new RememberedNameResolutionRule(new string('A', RememberedNameResolutionRule.ContentKeyLength), ruleAtItsBounds)],
        };

        DnsMonitoringState loaded = SaveAndLoad(state);

        Assert.Equal(entries.Count, loaded.RecentChanges.Count);
        Assert.Equal(DnsMonitoringState.MaximumNamesKeptInHistory, loaded.RecentChanges.Sum(change => change.NumberOfNamesKept));
    }

    [Fact]
    public void WhenTheFileCannotBeWritten_SavingReportsFailure()
    {
        DnsMonitoringStateStore storeInMissingFolder = new(Path.Combine(directoryPath, "missing folder", "monitoring.json"));

        Assert.False(storeInMissingFolder.TrySave(CreateState()));
    }
}
