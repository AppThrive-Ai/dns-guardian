using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The card with the result of a DNS change is closed when the settings it speaks of
/// are changed afterwards by something else (acceptance run on build 0.1.1166.0).
/// </summary>
public sealed class DnsChangeResultCardTests
{
    private static readonly Guid Ethernet = MonitoringTestData.EthernetAdapterId;
    private static readonly Guid Tunnel = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly HashSet<Guid> OwnConnections = [Ethernet];

    [Theory]
    [InlineData(DnsChangeAttribution.Unknown)]
    [InlineData(DnsChangeAttribution.NetworkContext)]
    public void AChangeByOthersToAnOwnConnection_OutdatesTheCard(DnsChangeAttribution attribution)
    {
        Assert.True(DnsChangeResultCard.IsOutdatedBy([Change(Ethernet, "9.9.9.9", "192.168.1.1", attribution)], OwnConnections));
    }

    [Theory]
    [InlineData(DnsChangeAttribution.DnsGuardian)]
    [InlineData(DnsChangeAttribution.DnsGuardianPutBack)]
    [InlineData(DnsChangeAttribution.DnsGuardianNotKept)]
    public void DnsGuardiansOwnChanges_DoNot(DnsChangeAttribution attribution)
    {
        // The card is the result of such a change, shown after it.
        Assert.False(DnsChangeResultCard.IsOutdatedBy([Change(Ethernet, "192.168.1.1", "9.9.9.9", attribution)], OwnConnections));
    }

    [Fact]
    public void AChangeOnAVpn_OrAConnectionSeenForTheFirstTime_DoesNot()
    {
        Assert.False(DnsChangeResultCard.IsOutdatedBy([Change(Tunnel, "10.8.0.1", "10.8.0.2", DnsChangeAttribution.Unknown)], OwnConnections));
        Assert.False(DnsChangeResultCard.IsOutdatedBy([Change(Ethernet, before: null, "192.168.1.1", DnsChangeAttribution.Unknown)], OwnConnections));
        Assert.False(DnsChangeResultCard.IsOutdatedBy([], OwnConnections));
    }

    private static DnsConfigurationChangeEvent Change(Guid adapterId, string? before, string after, DnsChangeAttribution attribution)
    {
        return new DnsConfigurationChangeEvent(
            MonitoringTestData.StartTime,
            before is null ? null : Adapter(adapterId, before),
            Adapter(adapterId, after),
            ObservationTrigger.DnsConfigurationChangeSignal,
            attribution);
    }

    private static RecordedAdapterDnsConfiguration Adapter(Guid adapterId, string serverAddress)
    {
        return new RecordedAdapterDnsConfiguration(
            adapterId,
            "Ethernet",
            [new RecordedDnsServer(serverAddress, DnsServerEncryptionConfiguration.NotConfigured, null)],
            [],
            DnsServerSource.ManuallyConfigured,
            DnsServerSource.Unknown);
    }
}
