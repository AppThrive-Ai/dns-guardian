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
        File.WriteAllText(FilePath, new string(' ', (1024 * 1024) + 1), Encoding.UTF8);

        Assert.Same(DnsMonitoringState.Empty, new DnsMonitoringStateStore(FilePath).Load());
    }

    [Fact]
    public void WhenTheFileCannotBeWritten_SavingReportsFailure()
    {
        DnsMonitoringStateStore storeInMissingFolder = new(Path.Combine(directoryPath, "missing folder", "monitoring.json"));

        Assert.False(storeInMissingFolder.TrySave(CreateState()));
    }
}
