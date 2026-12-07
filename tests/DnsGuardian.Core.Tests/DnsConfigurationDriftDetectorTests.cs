using System.Net;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect (PRD section 14B): a change of an adapter's DNS servers or
/// encryption settings is found and recorded with what was there before; and DNS Guardian
/// says who made a change only when the evidence supports it. "Unknown" is the answer
/// whenever it does not. The detector only compares: nothing in it can change DNS.
/// </summary>
public sealed class DnsConfigurationDriftDetectorTests
{
    private static DriftDetectionResult FindChangesBetween(
        NetworkAdapterDnsConfiguration before,
        NetworkAdapterDnsConfiguration after,
        bool wasChangeMadeByDnsGuardian = false)
    {
        DriftDetectionResult baseline = DnsConfigurationDriftDetector.FindChanges(
            [], hasObservedBefore: false, MonitoringTestData.ObserveOnline(before), wasChangeMadeByDnsGuardian: false);

        return DnsConfigurationDriftDetector.FindChanges(
            baseline.LastObservedAdapters, hasObservedBefore: true, MonitoringTestData.ObserveOnline(after), wasChangeMadeByDnsGuardian);
    }

    [Fact]
    public void TheFirstObservationEver_ReportsNothing_AndRemembersTheAdapters()
    {
        DriftDetectionResult result = DnsConfigurationDriftDetector.FindChanges(
            [], hasObservedBefore: false, MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithQuad9()), wasChangeMadeByDnsGuardian: false);

        Assert.Empty(result.Changes);
        RecordedAdapterDnsConfiguration remembered = Assert.Single(result.LastObservedAdapters);
        Assert.Equal(MonitoringTestData.EthernetAdapterId, remembered.AdapterId);
        Assert.Equal(["9.9.9.9", "149.112.112.112"], remembered.Ipv4Servers.Select(server => server.ServerAddress));
        Assert.All(remembered.Ipv4Servers, server => Assert.Equal(DnsServerEncryptionConfiguration.DnsOverHttpsRequired, server.EncryptionConfiguration));
    }

    [Fact]
    public void AnUnchangedConfiguration_ReportsNothing()
    {
        DriftDetectionResult result = FindChangesBetween(MonitoringTestData.EthernetWithQuad9(), MonitoringTestData.EthernetWithQuad9());

        Assert.Empty(result.Changes);
    }

    [Fact]
    public void ChangedServers_AreReportedWithWhatWasThereBefore()
    {
        DriftDetectionResult result = FindChangesBetween(MonitoringTestData.EthernetWithQuad9(), MonitoringTestData.EthernetWithNetworkDns());

        DnsConfigurationChangeEvent change = Assert.Single(result.Changes);
        Assert.Equal(MonitoringTestData.StartTime, change.ObservedAtUtc);
        Assert.Equal(ObservationTrigger.DnsConfigurationChangeSignal, change.Trigger);
        Assert.Equal(["9.9.9.9", "149.112.112.112"], change.PreviousConfiguration!.Ipv4Servers.Select(server => server.ServerAddress));
        Assert.Equal(DnsServerSource.ManuallyConfigured, change.PreviousConfiguration.Ipv4DnsServerSource);
        Assert.Equal(["192.168.1.1"], change.NewConfiguration.Ipv4Servers.Select(server => server.ServerAddress));
        Assert.Equal(DnsServerEncryptionConfiguration.NotConfigured, change.NewConfiguration.Ipv4Servers[0].EncryptionConfiguration);
        Assert.Equal(DnsServerSource.AutomaticFromNetwork, change.NewConfiguration.Ipv4DnsServerSource);

        // The new configuration is what the next observation is compared with.
        Assert.Equal(change.NewConfiguration, Assert.Single(result.LastObservedAdapters));
    }

    // ---- Attribution -----------------------------------------------------------------

    [Fact]
    public void AChangeFromManualSettingsToNetworkSettings_IsOfUnknownOrigin()
    {
        // Something on this PC removed the manual settings. Windows does not say what.
        DriftDetectionResult result = FindChangesBetween(MonitoringTestData.EthernetWithQuad9(), MonitoringTestData.EthernetWithNetworkDns());

        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(result.Changes).Attribution);
    }

    [Fact]
    public void DifferentServersSuppliedByTheNetwork_AreAttributedToTheNetwork()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithNetworkDns("192.168.1.1"),
            MonitoringTestData.EthernetWithNetworkDns("10.0.0.1"));

        Assert.Equal(DnsChangeAttribution.NetworkContext, Assert.Single(result.Changes).Attribution);
    }

    [Fact]
    public void ManuallySetServersThatChange_AreOfUnknownOrigin()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithQuad9(),
            MonitoringTestData.EthernetWithEncryptedServers([IPAddress.Parse("203.0.113.5")], "https://dns.example/dns-query"));

        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(result.Changes).Attribution);
    }

    [Fact]
    public void TheSameServersWithEncryptionRemoved_IsAChangeOfUnknownOrigin_EvenWhenTheNetworkSuppliesTheServers()
    {
        NetworkAdapterDnsConfiguration networkDns = MonitoringTestData.EthernetWithNetworkDns();
        NetworkAdapterDnsConfiguration networkDnsWithEncryption = networkDns with
        {
            DnsOverHttpsServerSettings =
            [
                new DnsOverHttpsServerSetting(IPAddress.Parse("192.168.1.1"), "https://router.example/dns-query", UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
            ],
        };

        DriftDetectionResult result = FindChangesBetween(networkDnsWithEncryption, networkDns);

        // A network supplies addresses, not encryption settings: this was edited on the PC.
        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(result.Changes).Attribution);
    }

    [Fact]
    public void ADifferentDnsOverHttpsAddressForTheSameServer_IsAChange()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithQuad9(),
            MonitoringTestData.EthernetWithQuad9(dnsOverHttpsTemplate: "https://elsewhere.example/dns-query"));

        DnsConfigurationChangeEvent change = Assert.Single(result.Changes);
        Assert.Equal("https://elsewhere.example/dns-query", change.NewConfiguration.Ipv4Servers[0].DnsOverHttpsTemplate);
        Assert.Equal(DnsChangeAttribution.Unknown, change.Attribution);
    }

    [Fact]
    public void AllowingUnencryptedFallback_IsAChange()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithQuad9(),
            MonitoringTestData.EthernetWithQuad9(allowsFallbackToPlaintext: true));

        DnsConfigurationChangeEvent change = Assert.Single(result.Changes);
        Assert.Equal(DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback, change.NewConfiguration.Ipv4Servers[0].EncryptionConfiguration);
    }

    [Fact]
    public void AChangeSeenAtTheEndOfDnsGuardiansOwnChange_IsAttributedToDnsGuardian()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithNetworkDns(),
            MonitoringTestData.EthernetWithQuad9(),
            wasChangeMadeByDnsGuardian: true);

        Assert.Equal(DnsChangeAttribution.DnsGuardian, Assert.Single(result.Changes).Attribution);
    }

    [Fact]
    public void AChangeOnAnAdapterDnsGuardianDoesNotChange_IsNeverAttributedToDnsGuardian()
    {
        // DNS Guardian changes only hardware Wi-Fi and Ethernet. A software adapter that
        // changed during DNS Guardian's own change was changed by something else.
        NetworkAdapterDnsConfiguration softwareAdapter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Software adapter",
            ipv4DnsServers: [IPAddress.Parse("10.8.0.1")],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);
        NetworkAdapterDnsConfiguration softwareAdapterAfter = softwareAdapter with { EffectiveIpv4DnsServers = [IPAddress.Parse("10.8.0.2")] };

        DriftDetectionResult result = FindChangesBetween(softwareAdapter, softwareAdapterAfter, wasChangeMadeByDnsGuardian: true);

        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(result.Changes).Attribution);
    }

    // ---- What is and is not a change ---------------------------------------------------

    [Fact]
    public void ADisconnectedAdapter_IsNotAChange_AndReconnectingWithTheSameSettingsIsNotEither()
    {
        NetworkAdapterDnsConfiguration connected = MonitoringTestData.EthernetWithQuad9();
        NetworkAdapterDnsConfiguration disconnected = connected with { IsOperational = false, EffectiveIpv4DnsServers = [] };

        DriftDetectionResult afterDisconnect = FindChangesBetween(connected, disconnected);
        DriftDetectionResult afterReconnect = DnsConfigurationDriftDetector.FindChanges(
            afterDisconnect.LastObservedAdapters, hasObservedBefore: true, MonitoringTestData.ObserveOnline(connected), wasChangeMadeByDnsGuardian: false);

        Assert.Empty(afterDisconnect.Changes);
        Assert.Empty(afterReconnect.Changes);
    }

    [Fact]
    public void ReconnectingWithDifferentSettings_IsAChangeFromWhatTheAdapterHadWhenLastConnected()
    {
        NetworkAdapterDnsConfiguration connected = MonitoringTestData.EthernetWithQuad9();
        DriftDetectionResult afterDisconnect = FindChangesBetween(connected, connected with { IsOperational = false, EffectiveIpv4DnsServers = [] });

        DriftDetectionResult afterReconnect = DnsConfigurationDriftDetector.FindChanges(
            afterDisconnect.LastObservedAdapters,
            hasObservedBefore: true,
            MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns()),
            wasChangeMadeByDnsGuardian: false);

        DnsConfigurationChangeEvent change = Assert.Single(afterReconnect.Changes);
        Assert.Equal("9.9.9.9", change.PreviousConfiguration!.Ipv4Servers[0].ServerAddress);
    }

    [Fact]
    public void AnAdapterNotSeenBefore_ThatHasDnsServers_IsReportedWithNothingBefore()
    {
        NetworkAdapterDnsConfiguration newAdapter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "New connection",
            ipv4DnsServers: [IPAddress.Parse("10.8.0.1")],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        DriftDetectionResult baseline = DnsConfigurationDriftDetector.FindChanges(
            [], hasObservedBefore: false, MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithQuad9()), wasChangeMadeByDnsGuardian: false);
        DriftDetectionResult result = DnsConfigurationDriftDetector.FindChanges(
            baseline.LastObservedAdapters,
            hasObservedBefore: true,
            MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithQuad9(), newAdapter),
            wasChangeMadeByDnsGuardian: false);

        DnsConfigurationChangeEvent change = Assert.Single(result.Changes);
        Assert.Null(change.PreviousConfiguration);
        Assert.Equal("New connection", change.NewConfiguration.AdapterDisplayName);
        Assert.Equal(DnsChangeAttribution.Unknown, change.Attribution);
        Assert.Equal(2, result.LastObservedAdapters.Count);
    }

    [Fact]
    public void AnAdapterNotSeenBefore_ThatHasNoDnsServers_IsNotAChange()
    {
        NetworkAdapterDnsConfiguration newAdapterWithoutDns = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet);

        DriftDetectionResult result = DnsConfigurationDriftDetector.FindChanges(
            [], hasObservedBefore: true, MonitoringTestData.ObserveOnline(newAdapterWithoutDns), wasChangeMadeByDnsGuardian: false);

        Assert.Empty(result.Changes);
    }

    [Fact]
    public void TheWindowsPlaceholderAddresses_AreNotRecorded_SoTheirComingAndGoingIsNotAChange()
    {
        NetworkAdapterDnsConfiguration withoutPlaceholders = MonitoringTestData.EthernetWithQuad9();
        NetworkAdapterDnsConfiguration withPlaceholders = withoutPlaceholders with
        {
            EffectiveIpv6DnsServers = [IPAddress.Parse("fec0:0:0:ffff::1"), IPAddress.Parse("fec0:0:0:ffff::2"), IPAddress.Parse("fec0:0:0:ffff::3")],
        };

        DriftDetectionResult result = FindChangesBetween(withoutPlaceholders, withPlaceholders);

        Assert.Empty(result.Changes);
        Assert.Empty(Assert.Single(result.LastObservedAdapters).Ipv6Servers);
    }

    [Fact]
    public void ARenamedConnection_IsNotADnsChange()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithQuad9(),
            MonitoringTestData.EthernetWithQuad9() with { AdapterDisplayName = "Office network" });

        Assert.Empty(result.Changes);
        Assert.Equal("Office network", Assert.Single(result.LastObservedAdapters).AdapterDisplayName);
    }

    [Fact]
    public void ASourceWindowsCouldNotReport_IsNotCountedAsADifference()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithQuad9(),
            MonitoringTestData.EthernetWithQuad9() with { Ipv4DnsServerSource = DnsServerSource.Unknown });

        Assert.Empty(result.Changes);
    }

    [Fact]
    public void TheSameServersChangingFromNetworkSuppliedToManual_IsAChangeOfUnknownOrigin()
    {
        DriftDetectionResult result = FindChangesBetween(
            MonitoringTestData.EthernetWithNetworkDns(),
            MonitoringTestData.EthernetWithNetworkDns() with { Ipv4DnsServerSource = DnsServerSource.ManuallyConfigured });

        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(result.Changes).Attribution);
    }

    [Fact]
    public void NoMoreAdaptersAreRememberedThanTheLimit_AndTheOnesSeenNowAreKept()
    {
        List<RecordedAdapterDnsConfiguration> manyRemembered = Enumerable
            .Range(0, DnsConfigurationDriftDetector.MaximumRememberedAdapterCount)
            .Select(_ => new RecordedAdapterDnsConfiguration(Guid.NewGuid(), "Old adapter", [], [], DnsServerSource.Unknown, DnsServerSource.Unknown))
            .ToList();

        DriftDetectionResult result = DnsConfigurationDriftDetector.FindChanges(
            manyRemembered, hasObservedBefore: true, MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithQuad9()), wasChangeMadeByDnsGuardian: false);

        Assert.Equal(DnsConfigurationDriftDetector.MaximumRememberedAdapterCount, result.LastObservedAdapters.Count);
        Assert.Contains(result.LastObservedAdapters, adapter => adapter.AdapterId == MonitoringTestData.EthernetAdapterId);
        Assert.DoesNotContain(manyRemembered[0], result.LastObservedAdapters);
    }

    [Fact]
    public void ConnectivityDoesNotMatter_AChangeIsRecordedEvenWithoutInternetAccess()
    {
        DriftDetectionResult baseline = DnsConfigurationDriftDetector.FindChanges(
            [], hasObservedBefore: false, MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithQuad9()), wasChangeMadeByDnsGuardian: false);

        DnsObservation observationWithoutInternet = MonitoringTestData.Observe(
            MonitoringTestData.StartTime.AddMinutes(1),
            ObservationTrigger.WindowsNetworkStatusChanged,
            WindowsConnectivityLevel.LocalAccess,
            MonitoringTestData.EthernetWithNetworkDns());

        DriftDetectionResult result = DnsConfigurationDriftDetector.FindChanges(
            baseline.LastObservedAdapters, hasObservedBefore: true, observationWithoutInternet, wasChangeMadeByDnsGuardian: false);

        Assert.Equal(ObservationTrigger.WindowsNetworkStatusChanged, Assert.Single(result.Changes).Trigger);
    }
}
