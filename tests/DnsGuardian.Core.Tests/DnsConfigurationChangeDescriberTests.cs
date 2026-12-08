using DnsGuardian.Core.DnsConfiguration;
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

        // The page explains once, under the list, why most origins are unknown.
        Assert.Equal("What made this change is not known.", DnsConfigurationChangeDescriber.DescribeAttributionInList(DnsChangeAttribution.Unknown));
        Assert.Equal("Changed by DNS Guardian, at your request.", DnsConfigurationChangeDescriber.DescribeAttributionInList(DnsChangeAttribution.DnsGuardian));
    }

    [Fact]
    public void AnEntryOfTheHistoryPage_GivesTheSettingsBeforeAndAfterSeparately()
    {
        DnsChangeListEntry entry = DnsConfigurationChangeDescriber.DescribeForList(CreateChange(NetworkConfiguration, Quad9Configuration, DnsChangeAttribution.DnsGuardian));

        Assert.Equal("Ethernet", entry.ConnectionName);
        Assert.Equal("192.168.1.1 (no encryption configured), provided by the network", entry.SettingsBefore);
        Assert.StartsWith("9.9.9.9 (", entry.SettingsAfter, StringComparison.Ordinal);
        Assert.Contains("2620:fe::fe", entry.SettingsAfter, StringComparison.Ordinal);
        Assert.EndsWith(", set manually on this PC", entry.SettingsAfter, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEntryForAConnectionNotSeenBefore_SaysSoInPlaceOfEarlierSettings()
    {
        DnsChangeListEntry entry = DnsConfigurationChangeDescriber.DescribeForList(CreateChange(null, NetworkConfiguration, DnsChangeAttribution.NetworkContext));

        Assert.Equal("a connection DNS Guardian had not seen before", entry.SettingsBefore);
        Assert.Equal("192.168.1.1 (no encryption configured), provided by the network", entry.SettingsAfter);
    }

    [Fact]
    public void AChange_IsDescribedWithTheServersBeforeAndAfter()
    {
        string description = DnsConfigurationChangeDescriber.DescribeChange(CreateChange(Quad9Configuration, NetworkConfiguration, DnsChangeAttribution.Unknown));

        Assert.Equal(
            "Ethernet: DNS changed from 9.9.9.9 (DNS over HTTPS required, https://dns.quad9.net/dns-query), 2620:fe::fe (DNS over HTTPS required, https://dns.quad9.net/dns-query), set manually on this PC to 192.168.1.1 (no encryption configured), provided by the network. What made this change is not known. Windows does not tell apps which program changes DNS settings.",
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
            "Ethernet: a connection DNS Guardian had not seen before is using 192.168.1.1 (no encryption configured), provided by the network.",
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
}
