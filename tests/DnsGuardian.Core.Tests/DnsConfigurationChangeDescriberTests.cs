using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// History text says what changed and, about who changed it, only what DNS Guardian knows.
/// It never names a program (AGENTS.md, "DNS drift and attribution rule").
/// </summary>
public sealed class DnsConfigurationChangeDescriberTests
{
    private static readonly RecordedAdapterDnsConfiguration Quad9Configuration = new(
        MonitoringTestData.EthernetAdapterId,
        "Ethernet",
        [new RecordedDnsServer("9.9.9.9", DnsServerEncryptionConfiguration.DnsOverHttpsRequired, "https://dns.quad9.net/dns-query")],
        [new RecordedDnsServer("2620:fe::fe", DnsServerEncryptionConfiguration.DnsOverHttpsRequired, "https://dns.quad9.net/dns-query")],
        DnsServerSource.ManuallyConfigured,
        DnsServerSource.ManuallyConfigured);

    private static readonly RecordedAdapterDnsConfiguration NetworkConfiguration = new(
        MonitoringTestData.EthernetAdapterId,
        "Ethernet",
        [new RecordedDnsServer("192.168.1.1", DnsServerEncryptionConfiguration.NotConfigured, null)],
        [],
        DnsServerSource.AutomaticFromNetwork,
        DnsServerSource.Unknown);

    [Fact]
    public void TheDnsServerOfAVpnOrVirtualNetwork_IsNeverCalledYourRouter()
    {
        // Seen on the acceptance PC: a WireGuard tunnel's DNS server at a private
        // address was listed as "Your router" (request 9, part E1).
        RecordedAdapterDnsConfiguration tunnel = new(
            Guid.Parse("22533fa3-c98d-9fcb-aa1e-37f0c88bb150"),
            "Quad9",
            [new RecordedDnsServer("10.2.0.1", DnsServerEncryptionConfiguration.NotConfigured, null)],
            [],
            DnsServerSource.ManuallyConfigured,
            DnsServerSource.Unknown)
        {
            IsVpnOrVirtualNetwork = true,
        };

        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(
            CreateChange(null, tunnel, DnsChangeAttribution.Unknown),
            DnsProvider.BuiltIn,
            isOrganizationLikely: false);

        Assert.Equal("Its own DNS", row.AnswersAfter);
        Assert.True(row.IsMarkNeutral);

        // The same server recorded before this was kept, or on a hardware adapter, reads as before.
        DnsChangeListRow rowOfAHardwareAdapter = DnsConfigurationChangeDescriber.DescribeForList(
            CreateChange(null, tunnel with { IsVpnOrVirtualNetwork = false }, DnsChangeAttribution.Unknown),
            DnsProvider.BuiltIn,
            isOrganizationLikely: false);
        Assert.Equal("Your router", rowOfAHardwareAdapter.AnswersAfter);
        Assert.False(rowOfAHardwareAdapter.IsMarkNeutral);
    }

    [Fact]
    public void WhetherAnAdapterIsAVpn_IsRecordedFromWhatWindowsReports_AndIsNotADnsChange()
    {
        ObservedNetworkAdapter virtualAdapter = Observe(TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, ipv4DnsServers: [System.Net.IPAddress.Parse("10.2.0.1")]));
        ObservedNetworkAdapter hardwareAdapter = Observe(TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, ipv4DnsServers: [System.Net.IPAddress.Parse("10.2.0.1")]));

        RecordedAdapterDnsConfiguration recordedVirtual = RecordedAdapterDnsConfiguration.FromObservedAdapter(virtualAdapter);
        Assert.True(recordedVirtual.IsVpnOrVirtualNetwork);
        Assert.False(RecordedAdapterDnsConfiguration.FromObservedAdapter(hardwareAdapter).IsVpnOrVirtualNetwork);

        // An entry kept by an earlier build has it false. That alone is no change.
        Assert.True(recordedVirtual.HasSameDnsConfigurationAs(recordedVirtual with { IsVpnOrVirtualNetwork = false }));
        Assert.Equal(recordedVirtual, recordedVirtual with { IsVpnOrVirtualNetwork = false });
    }

    private static ObservedNetworkAdapter Observe(NetworkAdapterDnsConfiguration adapter)
    {
        return new ObservedNetworkAdapter(adapter, DnsGuardian.Core.Adapters.AdapterPolicy.Assess(adapter));
    }

    private static DnsConfigurationChangeEvent CreateChange(
        RecordedAdapterDnsConfiguration? previous,
        RecordedAdapterDnsConfiguration current,
        DnsChangeAttribution attribution)
    {
        return new DnsConfigurationChangeEvent(MonitoringTestData.StartTime, previous, current, ObservationTrigger.DnsConfigurationChangeSignal, attribution);
    }

    [Fact]
    public void AnEntryOfTheHistoryPage_SaysWhatChanged_AndSeparatelyWhatIsKnownOfWhoChangedIt()
    {
        DnsConfigurationChangeEvent change = CreateChange(Quad9Configuration, NetworkConfiguration, DnsChangeAttribution.Unknown);

        string whatChanged = DnsConfigurationChangeDescriber.DescribeWhatChanged(change);

        Assert.StartsWith("Ethernet: DNS changed from ", whatChanged, StringComparison.Ordinal);
        Assert.DoesNotContain("not known", whatChanged, StringComparison.Ordinal);
        Assert.Equal($"{whatChanged} {DnsConfigurationChangeDescriber.DescribeAttribution(DnsChangeAttribution.Unknown)}", DnsConfigurationChangeDescriber.DescribeChange(change));

    }

    [Fact]
    public void ARowOfTheHistoryPage_SaysWhoAnsweredBeforeAndAfter_AndKeepsTheAddressesBehindIt()
    {
        DnsChangeListRow row = DescribeRow(CreateChange(NetworkConfiguration, Quad9Configuration, DnsChangeAttribution.DnsGuardian));

        Assert.Equal("Your router", row.AnsweredBefore);
        Assert.Equal("Quad9", row.AnswersAfter);
        Assert.Equal("Ethernet · by DNS Guardian, at your request", row.ConnectionAndOrigin);
        Assert.Equal(RecordedEncryptionLevel.EncryptionRequired, row.LevelAfter);
        Assert.Equal("192.168.1.1", row.AddressesBefore);
        Assert.Equal("No encryption", row.SettingsBefore);

        // The servers by kind, as Windows Settings lists them, each with the provider
        // when its addresses are known and with how that kind was set.
        Assert.Equal([new DnsServersOfOneKind("IPv4 DNS servers", "192.168.1.1 · provided by the network")], row.ServersBefore);
        Assert.Equal(
            [
                new DnsServersOfOneKind("IPv4 DNS servers", "9.9.9.9 (Quad9) · set on this PC"),
                new DnsServersOfOneKind("IPv6 DNS servers", "2620:fe::fe (Quad9) · set on this PC"),
            ],
            row.ServersAfter);
        Assert.Equal("9.9.9.9 and 2620:fe::fe", row.AddressesAfter);
        Assert.Equal("DNS over HTTPS required", row.SettingsAfter);
        Assert.Null(row.DnsOverHttpsAddressesBefore);
        Assert.Equal("https://dns.quad9.net/dns-query", row.DnsOverHttpsAddressesAfter);
        Assert.Equal(
            "Your router to Quad9, Ethernet, by DNS Guardian, at your request. From IPv4 DNS servers: 192.168.1.1, provided by the network, No encryption. To IPv4 DNS servers: 9.9.9.9 (Quad9), set on this PC; IPv6 DNS servers: 2620:fe::fe (Quad9), set on this PC, DNS over HTTPS required, https://dns.quad9.net/dns-query.",
            row.SpokenSentence);
    }

    [Fact]
    public void ARowForAConnectionNotSeenBefore_SaysFirstSeen_AndHasNothingBefore()
    {
        DnsChangeListRow row = DescribeRow(CreateChange(null, NetworkConfiguration, DnsChangeAttribution.Unknown));

        Assert.Equal("First seen", row.AnsweredBefore);
        Assert.Equal("Your router", row.AnswersAfter);
        Assert.Equal("Ethernet · first seen", row.ConnectionAndOrigin);
        Assert.Equal(RecordedEncryptionLevel.NotEncrypted, row.LevelAfter);
        Assert.Null(row.AddressesBefore);
        Assert.Null(row.SettingsBefore);
        Assert.Equal("First seen to Your router, Ethernet, first seen. To IPv4 DNS servers: 192.168.1.1, provided by the network, No encryption.", row.SpokenSentence);
    }

    [Fact]
    public void ARow_NeverCallsAPrivateAddressARouter_OnAPcAnOrganizationLikelyRuns()
    {
        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(
            CreateChange(Quad9Configuration, NetworkConfiguration, DnsChangeAttribution.NetworkContext),
            DnsProvider.BuiltIn,
            isOrganizationLikely: true);

        Assert.Equal("A server on your network", row.AnswersAfter);
        Assert.Equal("Ethernet · switched to automatic on this PC, outside DNS Guardian", row.ConnectionAndOrigin);
    }

    [Fact]
    public void ARow_ForServersThatDiffer_ShowsTheWeakestLevel_AndNamesEachSetting()
    {
        RecordedAdapterDnsConfiguration mixed = Quad9Configuration with
        {
            Ipv4Servers =
            [
                new RecordedDnsServer("9.9.9.9", DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback, "https://dns.quad9.net/dns-query"),
                new RecordedDnsServer("203.0.113.5", DnsServerEncryptionConfiguration.NotConfigured, null),
            ],
            Ipv6Servers = [],
        };

        DnsChangeListRow row = DescribeRow(CreateChange(NetworkConfiguration, mixed, DnsChangeAttribution.Unknown));

        Assert.Equal("Quad9 and a server that is not recognized", row.AnswersAfter);
        Assert.Equal(RecordedEncryptionLevel.NotEncrypted, row.LevelAfter);
        Assert.Equal("Servers differ: no encryption, DNS over HTTPS, unencrypted fallback allowed", row.SettingsAfter);
    }

    [Fact]
    public void ARow_ForAChangeToNoServers_SaysSo()
    {
        RecordedAdapterDnsConfiguration withoutServers = NetworkConfiguration with { Ipv4Servers = [] };

        DnsChangeListRow row = DescribeRow(CreateChange(NetworkConfiguration, withoutServers, DnsChangeAttribution.Unknown));

        Assert.Equal("No DNS servers", row.AnswersAfter);
        Assert.Equal("No DNS servers", row.AddressesAfter);
        Assert.Equal(RecordedEncryptionLevel.NotEncrypted, row.LevelAfter);
    }

    [Fact]
    public void ARow_WithAnAddressThatDoesNotParse_IsNotRecognized_AndDoesNotThrow()
    {
        RecordedAdapterDnsConfiguration damaged = NetworkConfiguration with
        {
            Ipv4Servers = [new RecordedDnsServer("not an address", DnsServerEncryptionConfiguration.NotConfigured, null)],
        };

        Assert.Equal("Not recognized", DescribeRow(CreateChange(null, damaged, DnsChangeAttribution.Unknown)).AnswersAfter);
    }

    [Fact]
    public void ARow_KeepsTheDnsOverHttpsAddressOfAnUnknownEncryptedServer_BeforeAndAfter()
    {
        RecordedAdapterDnsConfiguration unknownEncrypted = Quad9Configuration with
        {
            Ipv4Servers = [new RecordedDnsServer("203.0.113.5", DnsServerEncryptionConfiguration.DnsOverHttpsRequired, "https://dns.unknown.example/dns-query")],
            Ipv6Servers = [],
        };

        DnsChangeListRow changedToIt = DescribeRow(CreateChange(Quad9Configuration, unknownEncrypted, DnsChangeAttribution.Unknown));
        DnsChangeListRow changedBack = DescribeRow(CreateChange(unknownEncrypted, Quad9Configuration, DnsChangeAttribution.DnsGuardian));

        Assert.Equal("Not recognized", changedToIt.AnswersAfter);
        Assert.Equal("https://dns.unknown.example/dns-query", changedToIt.DnsOverHttpsAddressesAfter);
        Assert.Equal("https://dns.quad9.net/dns-query", changedToIt.DnsOverHttpsAddressesBefore);
        Assert.Equal("https://dns.unknown.example/dns-query", changedBack.DnsOverHttpsAddressesBefore);
        Assert.Contains("https://dns.unknown.example/dns-query", changedToIt.SpokenSentence, StringComparison.Ordinal);
    }

    private static DnsChangeListRow DescribeRow(DnsConfigurationChangeEvent change)
    {
        return DnsConfigurationChangeDescriber.DescribeForList(change, DnsProvider.BuiltIn, isOrganizationLikely: false);
    }

    [Fact]
    public void AChange_IsDescribedWithTheServersBeforeAndAfter()
    {
        string description = DnsConfigurationChangeDescriber.DescribeChange(CreateChange(Quad9Configuration, NetworkConfiguration, DnsChangeAttribution.Unknown));

        Assert.Equal(
            "Ethernet: DNS changed from 9.9.9.9 (DNS over HTTPS required, https://dns.quad9.net/dns-query), 2620:fe::fe (DNS over HTTPS required, https://dns.quad9.net/dns-query), set manually on this PC to 192.168.1.1 (no encryption), provided by the network. What made this change is not known. Windows does not tell apps which program changes DNS settings.",
            description);
    }

    [Fact]
    public void AChangeToNoServers_SaysSo()
    {
        RecordedAdapterDnsConfiguration withoutServers = NetworkConfiguration with { Ipv4Servers = [] };

        string description = DnsConfigurationChangeDescriber.DescribeChange(CreateChange(NetworkConfiguration, withoutServers, DnsChangeAttribution.Unknown));

        Assert.Contains("to no DNS servers.", description, StringComparison.Ordinal);
    }

    [Fact]
    public void AConnectionNotSeenBefore_IsDescribedAsSuch()
    {
        string description = DnsConfigurationChangeDescriber.DescribeChange(CreateChange(null, NetworkConfiguration, DnsChangeAttribution.NetworkContext));

        Assert.StartsWith(
            "Ethernet: a connection DNS Guardian had not seen before is using 192.168.1.1 (no encryption), provided by the network.",
            description,
            StringComparison.Ordinal);
    }

    [Fact]
    public void DnsGuardiansOwnChange_IsDescribedAsMadeAtTheUsersRequest()
    {
        string description = DnsConfigurationChangeDescriber.DescribeChange(CreateChange(NetworkConfiguration, Quad9Configuration, DnsChangeAttribution.DnsGuardian));

        Assert.EndsWith("Changed by DNS Guardian, at your request.", description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DnsChangeAttribution.Unknown)]
    [InlineData(DnsChangeAttribution.NetworkContext)]
    public void WhenDnsGuardianDidNotMakeTheChange_NoProgramIsBlamed(DnsChangeAttribution attribution)
    {
        string description = DnsConfigurationChangeDescriber.DescribeAttribution(attribution);

        Assert.DoesNotContain("DNS Guardian", description, StringComparison.Ordinal);
        Assert.DoesNotContain(".exe", description, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("changed by", description, StringComparison.OrdinalIgnoreCase);
    }

    // ---- How a change came about, as far as the settings show (request 14) ---------------

    private static readonly RecordedAdapterDnsConfiguration OtherNetworkConfiguration =
        NetworkConfiguration with { Ipv4Servers = [new RecordedDnsServer("10.0.0.1", DnsServerEncryptionConfiguration.NotConfigured, null)] };

    private static readonly RecordedAdapterDnsConfiguration CloudflareSetByHand = Quad9Configuration with
    {
        Ipv4Servers = [new RecordedDnsServer("1.1.1.1", DnsServerEncryptionConfiguration.DnsOverHttpsRequired, "https://cloudflare-dns.com/dns-query")],
        Ipv6Servers = [],
    };

    private static readonly RecordedAdapterDnsConfiguration Quad9WithFallback = Quad9Configuration with
    {
        Ipv4Servers = [new RecordedDnsServer("9.9.9.9", DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback, "https://dns.quad9.net/dns-query")],
    };

    [Fact]
    public void EachKindOfChange_IsSaidAsFarAsTheSettingsShow_AndNoProgramIsNamed()
    {
        (RecordedAdapterDnsConfiguration? Before, RecordedAdapterDnsConfiguration After, DnsChangeAttribution Attribution, string Expected)[] cases =
        [
            (NetworkConfiguration, Quad9Configuration, DnsChangeAttribution.DnsGuardian, "by DNS Guardian, at your request"),
            (Quad9Configuration, Quad9Configuration, DnsChangeAttribution.DnsGuardianPutBack, "put back by DNS Guardian"),
            (NetworkConfiguration, OtherNetworkConfiguration, DnsChangeAttribution.NetworkContext, "changed by the network"),
            (Quad9Configuration, NetworkConfiguration, DnsChangeAttribution.Unknown, "switched to automatic on this PC, outside DNS Guardian"),
            (NetworkConfiguration, Quad9Configuration, DnsChangeAttribution.Unknown, "set on this PC, outside DNS Guardian"),
            (Quad9Configuration, CloudflareSetByHand, DnsChangeAttribution.Unknown, "changed on this PC, outside DNS Guardian"),
            (Quad9Configuration, Quad9WithFallback, DnsChangeAttribution.Unknown, "encryption setting changed on this PC, outside DNS Guardian"),
            (null, NetworkConfiguration, DnsChangeAttribution.Unknown, "first seen"),
            (NetworkConfiguration with { Ipv4DnsServerSource = DnsServerSource.Unknown }, Quad9Configuration, DnsChangeAttribution.Unknown, "how it changed is not known"),
        ];

        foreach ((RecordedAdapterDnsConfiguration? before, RecordedAdapterDnsConfiguration after, DnsChangeAttribution attribution, string expected) in cases)
        {
            Assert.Equal(expected, DnsConfigurationChangeDescriber.DescribeHowItCameAbout(CreateChange(before, after, attribution)));
        }
    }

    [Fact]
    public void TheOwnersChangeOf10December_ReadsSwitchedToAutomaticOnThisPc()
    {
        // 11:05, Ethernet 2 switched to automatic in Windows Settings, seen while the
        // app was running.
        DnsChangeListRow row = DescribeRow(CreateChange(
            Quad9Configuration with { AdapterDisplayName = "Ethernet 2" },
            NetworkConfiguration with { AdapterDisplayName = "Ethernet 2" },
            DnsChangeAttribution.Unknown));

        Assert.Equal("Ethernet 2 · switched to automatic on this PC, outside DNS Guardian", row.ConnectionAndOrigin);
        Assert.Equal("Not known. DNS Guardian cannot tell which program changes DNS settings.", row.WhichProgram);
    }

    [Fact]
    public void AChangeFoundAtTheFirstReadingAfterTheStart_HappenedWhileDnsGuardianWasNotRunning()
    {
        DnsConfigurationChangeEvent foundAtTheStart = new(MonitoringTestData.StartTime, Quad9Configuration, NetworkConfiguration, ObservationTrigger.Startup, DnsChangeAttribution.Unknown);
        DnsConfigurationChangeEvent firstSeenAtTheStart = new(MonitoringTestData.StartTime, null, NetworkConfiguration, ObservationTrigger.Startup, DnsChangeAttribution.Unknown);

        Assert.Equal(
            "switched to automatic on this PC, outside DNS Guardian, while DNS Guardian was not running",
            DnsConfigurationChangeDescriber.DescribeHowItCameAbout(foundAtTheStart));
        Assert.Equal("first seen", DnsConfigurationChangeDescriber.DescribeHowItCameAbout(firstSeenAtTheStart));
    }

    [Fact]
    public void DnsGuardiansOwnChange_HasNoRowAboutWhichProgram()
    {
        Assert.Null(DescribeRow(CreateChange(NetworkConfiguration, Quad9Configuration, DnsChangeAttribution.DnsGuardian)).WhichProgram);
    }

    [Fact]
    public void TheNotificationsSentence_SaysHowTheChangeCameAbout()
    {
        Assert.Equal(
            "The DNS settings of Ethernet were switched to automatic on this PC, outside DNS Guardian.",
            ProtectionNotificationPolicy.DescribeChangedConnection(CreateChange(Quad9Configuration, NetworkConfiguration, DnsChangeAttribution.Unknown)));
        Assert.Equal(
            "The DNS settings of Ethernet were changed by the network.",
            ProtectionNotificationPolicy.DescribeChangedConnection(CreateChange(NetworkConfiguration, OtherNetworkConfiguration, DnsChangeAttribution.NetworkContext)));
        Assert.Equal(
            "The encryption setting of Ethernet was changed on this PC, outside DNS Guardian.",
            ProtectionNotificationPolicy.DescribeChangedConnection(CreateChange(Quad9Configuration, Quad9WithFallback, DnsChangeAttribution.Unknown)));
        Assert.Equal(
            "The DNS settings of Ethernet changed.",
            ProtectionNotificationPolicy.DescribeChangedConnection(CreateChange(NetworkConfiguration with { Ipv4DnsServerSource = DnsServerSource.Unknown }, Quad9Configuration, DnsChangeAttribution.Unknown)));
    }
}
