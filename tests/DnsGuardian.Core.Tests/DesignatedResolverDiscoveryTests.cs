using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// DDR (Windows' discovery of an encrypted DNS service) on a connection on Windows defaults,
/// from the approved plan for DNG-110 piece 3. The rules these tests protect: the saved
/// settings hold the exact DDR value; Details and Technical details say what Windows is set
/// to do and what DNS Guardian cannot confirm; and DDR never changes the state, because
/// Windows documents no reading that shows encryption in use.
/// </summary>
public sealed class DesignatedResolverDiscoveryTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 21, 18, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress Router = IPAddress.Parse("192.168.10.1");
    private static readonly DesignatedResolverDiscoverySetting OnWithFallback = new(3);

    private static NetworkAdapterDnsConfiguration EthernetOnRouter(DesignatedResolverDiscoverySetting? setting) =>
        TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [Router])
        with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [Router], DesignatedResolverDiscovery = setting };

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration adapter) => new(
        ObservationTime,
        ObservationTrigger.WindowsNetworkStatusChanged,
        new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
        [new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))],
        DnsOverHttpsSystemPolicy.NotConfigured);

    // ---- The setting ----

    [Theory]
    [InlineData(0u, false, false, false)]
    [InlineData(1u, true, false, false)]
    [InlineData(3u, true, true, false)]
    [InlineData(5u, true, false, false)]
    [InlineData(0x80u, false, false, true)]
    public void TheFlagsAreReadAsWindowsDocumentsThem(uint flags, bool isOn, bool allowsFallback, bool hasUnrecognized)
    {
        DesignatedResolverDiscoverySetting setting = new(flags);

        Assert.Equal(isOn, setting.IsOn);
        Assert.Equal(allowsFallback, setting.AllowsFallbackToPlaintext);
        Assert.Equal(hasUnrecognized, setting.HasUnrecognizedFlags);
    }

    [Fact]
    public void WindowsDefaultsSetDdrOnWithWindowsDefaultOfNoFallback()
    {
        DesignatedResolverDiscoverySetting setting = AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery.DesignatedResolverDiscovery!;

        Assert.True(setting.IsOn);
        Assert.False(setting.AllowsFallbackToPlaintext);
        Assert.Empty(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery.Ipv4Servers);
        Assert.Empty(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery.Ipv6Servers);
    }

    [Fact]
    public void SettingsThatDifferOnlyInDdr_AreNotTheSameSettings()
    {
        Assert.False(AdapterDnsSettings.Automatic.HasSameSettingsAs(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery));
        Assert.False(new AdapterDnsSettings([], [], [], DesignatedResolverDiscoverySetting.Off)
            .HasSameSettingsAs(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery));
        Assert.True(AdapterDnsSettings.Automatic.HasSameSettingsAs(new AdapterDnsSettings([], [], [])));
        Assert.True(AdapterDnsSettings.AutomaticWithDesignatedResolverDiscovery
            .HasSameSettingsAs(new AdapterDnsSettings([], [], [], new DesignatedResolverDiscoverySetting(1))));
    }

    [Fact]
    public void ADdrFlagThisBuildDoesNotKnow_IsAProblem_BecauseItCannotBePutBack()
    {
        AdapterDnsSettings settings = new([], [], [], new DesignatedResolverDiscoverySetting(0x80));

        Assert.NotNull(settings.FindProblem());
    }

    // ---- Saved settings ----

    private static DnsSettingsSnapshot SerializeAndReadBack(AdapterDnsSettings settings)
    {
        AdapterDnsSnapshot entry = new(Guid.NewGuid(), "Wi-Fi", "Test Wi-Fi adapter", settings, ObservationTime, "0.1.0");
        byte[] bytes = DnsSettingsSnapshotSerializer.Serialize(new DnsSettingsSnapshot([entry]));
        return DnsSettingsSnapshotSerializer.TryDeserialize(bytes)!;
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(7u)]
    public void ASavedSnapshot_HoldsTheExactDdrValue_AndNoValueStaysNoValue(uint? flags)
    {
        AdapterDnsSettings settings = new([Router], [], [], flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null);

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(settings);

        Assert.Equal(flags, Assert.Single(readSnapshot.Adapters).SettingsBeforeChange.DesignatedResolverDiscovery?.Flags);
    }

    [Fact]
    public void ASnapshotSavedBeforeDdrExisted_IsStillReadAndHasNoDdrValue()
    {
        AdapterDnsSnapshot entry = new(Guid.NewGuid(), "Wi-Fi", "Test Wi-Fi adapter", AdapterDnsSettings.Automatic, ObservationTime, "0.1.0");
        string text = Encoding.UTF8.GetString(DnsSettingsSnapshotSerializer.Serialize(new DnsSettingsSnapshot([entry])));
        JsonNode file = JsonNode.Parse(text)!;
        JsonObject adapter = file["Adapters"]![0]!.AsObject();
        Assert.True(adapter.Remove("DesignatedResolverDiscoveryFlags"));

        DnsSettingsSnapshot? readSnapshot = DnsSettingsSnapshotSerializer.TryDeserialize(Encoding.UTF8.GetBytes(file.ToJsonString()));

        Assert.NotNull(readSnapshot);
        Assert.Null(Assert.Single(readSnapshot.Adapters).SettingsBeforeChange.DesignatedResolverDiscovery);
    }

    [Fact]
    public void ASnapshotWithADdrFlagThisBuildDoesNotKnow_IsNotUsed()
    {
        AdapterDnsSnapshot entry = new(Guid.NewGuid(), "Wi-Fi", "Test Wi-Fi adapter", AdapterDnsSettings.Automatic, ObservationTime, "0.1.0");
        string text = Encoding.UTF8.GetString(DnsSettingsSnapshotSerializer.Serialize(new DnsSettingsSnapshot([entry])));
        JsonNode file = JsonNode.Parse(text)!;
        file["Adapters"]![0]!["DesignatedResolverDiscoveryFlags"] = 128;

        Assert.Null(DnsSettingsSnapshotSerializer.TryDeserialize(Encoding.UTF8.GetBytes(file.ToJsonString())));
    }

    // ---- What Details and Technical details say ----

    [Fact]
    public void Details_SaysWhatWindowsIsSetToDo_AndWhatDnsGuardianCannotConfirm()
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(DesignatedResolverDiscoverySetting.OnWithoutFallback, hasUnencryptedServer: true);

        Assert.Equal(
            "Windows is set to ask this network's DNS server for an encrypted service, and to use it only when that service proves it belongs to the server. "
            + "DNS Guardian cannot see whether this worked or whether any lookup was encrypted, so it still counts this connection as not secured.",
            statement);
    }

    [Fact]
    public void Details_NamesAnAllowedFallback_ButNeverCallsItAWayPastSignIn()
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(OnWithFallback, hasUnencryptedServer: true);

        Assert.Contains("Windows may also fall back to unencrypted DNS when that service does not answer.", statement, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0u, true)]
    [InlineData(1u, false)]
    public void Details_SaysNothing_WhenDdrIsOffUnreportedOrNotWhatAppliesToTheServers(uint? flags, bool hasUnencryptedServer)
    {
        DesignatedResolverDiscoverySetting? setting = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null;

        Assert.Null(DesignatedResolverDiscoveryDescriber.DescribeForDetails(setting, hasUnencryptedServer));
    }

    [Theory]
    [InlineData(null, "Not reported by this version of Windows.")]
    [InlineData(0u, "Off.")]
    [InlineData(1u, "On, no fallback to unencrypted DNS. This is Windows' setting. DNS Guardian cannot see whether discovery worked.")]
    [InlineData(3u, "On, fallback to unencrypted DNS allowed. This is Windows' setting. DNS Guardian cannot see whether discovery worked.")]
    public void TechnicalDetails_SaysTheSettingAsReported(uint? flags, string expected)
    {
        DesignatedResolverDiscoverySetting? setting = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null;

        Assert.Equal(expected, DesignatedResolverDiscoveryDescriber.DescribeForTechnicalDetails(setting));
    }

    [Fact]
    public void TheConnectionCardOnDetails_HasTheRow_OnlyWhereDdrIsOnForAnUnencryptedServer()
    {
        DnsObservation withDdr = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.OnWithoutFallback));
        DnsObservation withoutDdr = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.Off));

        HomeEvidenceRow rowWithDdr = Assert.Single(HomeDescriber.Describe(withDdr, DnsProtectionEvaluator.Evaluate(withDdr, DnsProvider.BuiltIn), isOrganizationLikely: false).EvidenceRows);
        HomeEvidenceRow rowWithoutDdr = Assert.Single(HomeDescriber.Describe(withoutDdr, DnsProtectionEvaluator.Evaluate(withoutDdr, DnsProvider.BuiltIn), isOrganizationLikely: false).EvidenceRows);

        Assert.Single(rowWithDdr.Facts, fact => fact.Label == DesignatedResolverDiscoveryDescriber.DetailsLabel);
        Assert.DoesNotContain(rowWithoutDdr.Facts, fact => fact.Label == DesignatedResolverDiscoveryDescriber.DetailsLabel);
    }

    [Fact]
    public void TechnicalDetails_ListsTheDdrRowOfAnActiveConnection()
    {
        DnsObservation observation = Observe(EthernetOnRouter(DesignatedResolverDiscoverySetting.OnWithoutFallback));

        AdapterFacts adapter = Assert.Single(DnsObservationDescriber.DescribeAdapterFacts(observation));

        AdapterFact fact = Assert.Single(adapter.Facts, candidate => candidate.Label == "DDR");
        Assert.StartsWith("On, no fallback", fact.Value, StringComparison.Ordinal);
        Assert.Contains("DDR: On, no fallback", DnsObservationDescriber.DescribeAllAdapters(observation), StringComparison.Ordinal);
    }

    // ---- The state ----

    [Theory]
    [InlineData(null)]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(3u)]
    public void TheStateIsDnsNotSecured_WhateverTheDdrSetting(uint? flags)
    {
        DesignatedResolverDiscoverySetting? setting = flags is { } value ? new DesignatedResolverDiscoverySetting(value) : null;

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(Observe(EthernetOnRouter(setting)), DnsProvider.BuiltIn);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
    }
}
