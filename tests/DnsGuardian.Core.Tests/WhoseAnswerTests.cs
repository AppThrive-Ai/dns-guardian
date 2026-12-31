using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Whose DNS answer Windows uses is one answer for every reader of it (owner, 2026-12-31:
/// "Home becomes right in that setup"). In both setups here Ethernet has the lower metric
/// while another connection comes first by everything else: by being Windows' Internet
/// connection, or by being listed first beside a tunnel without DNS servers that is.
/// </summary>
public sealed class WhoseAnswerTests
{
    private const string AboutTheRouter =
        "Lookups leave this PC without encryption. Whoever runs this network, and possibly your Internet provider, can see which websites you look up.";

    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private static readonly NetworkAdapterHardwareFacts WifiHardware =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static readonly ObservedNetworkAdapter Ethernet = Observe(TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet",
        ipv4DnsServers: [IPAddress.Parse("192.168.10.1")]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [IPAddress.Parse("192.168.10.1")] });

    private static readonly ObservedNetworkAdapter Wifi = Observe(TestAdapters.Create(
        isOperational: true,
        WifiHardware,
        displayName: "Wi-Fi",
        ipv4DnsServers: [IPAddress.Parse("1.1.1.1")]) with { Ipv4InterfaceMetric = 35, Ipv4DefaultGateways = [IPAddress.Parse("192.168.20.1")] });

    private static readonly ObservedNetworkAdapter TunnelWithoutDns = Observe(TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Tunnel") with { Ipv4InterfaceMetric = 5 });

    public static TheoryData<string> Setups => ["Wi-Fi is Windows' Internet connection", "A tunnel without DNS servers is"];

    private static DnsObservation Setup(string name) => name == "Wi-Fi is Windows' Internet connection"
        ? Read(Ethernet, Wifi with { IsPreferredByWindows = true })
        : Read(TunnelWithoutDns with { IsPreferredByWindows = true }, Wifi, Ethernet);

    [Theory]
    [MemberData(nameof(Setups))]
    public void HomeAndDetails_SpeakOfTheConnectionWithTheLowerMetric(string setup)
    {
        HomeSummary summary = Summarize(Setup(setup));
        HomeEvidenceRow ethernet = summary.EvidenceRows.Single(row => row.ConnectionName == "Ethernet");
        HomeEvidenceRow wifi = summary.EvidenceRows.Single(row => row.ConnectionName == "Wi-Fi");

        Assert.Equal(AboutTheRouter, summary.DescribeSentenceOnHome(testReport: null, isTestPending: false));
        Assert.Equal(["Ethernet", "Wi-Fi"], summary.EvidenceRows.Select(row => row.ConnectionName));
        Assert.Equal(
            ["Ethernet", "Wi-Fi"],
            LookupPathDescriber.Describe(summary, testReport: null, "12:00 PM", isTestPending: false).Lines.Select(line => line.StartLabel));
        Assert.Equal(LookupTransport.PlainUdp, summary.DescribeTransportFor(ethernet, LookupTransport.PlainUdp));
        Assert.Equal(LookupTransport.NotReported, summary.DescribeTransportFor(wifi, LookupTransport.PlainUdp));
    }

    [Fact]
    public void TheVpnNotification_NamesTheConnectionWithTheLowerMetric()
    {
        ObservedNetworkAdapter tunnel = Observe(TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Tunnel",
            ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = 5 });
        VpnNotificationTracker tracker = new();
        Advance(tracker, Read(Ethernet, Wifi with { IsPreferredByWindows = true }));

        ProtectionNotification notification = Assert.Single(Advance(tracker, Read(tunnel, Ethernet, Wifi with { IsPreferredByWindows = true })));

        Assert.Contains("before your router on Ethernet.", notification.Message, StringComparison.Ordinal);
    }

    private static IReadOnlyList<ProtectionNotification> Advance(VpnNotificationTracker tracker, DnsObservation observation)
    {
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
        return tracker.Advance([], Summarize(observation), observation, evaluation, isStateAlreadyAnnounced: false);
    }

    private static HomeSummary Summarize(DnsObservation observation) =>
        HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely: false);

    private static ObservedNetworkAdapter Observe(NetworkAdapterDnsConfiguration adapter) =>
        new(adapter, AdapterPolicy.Assess(adapter), AdapterInternetAccess.InternetAccess);

    private static DnsObservation Read(params ObservedNetworkAdapter[] adapters) => new(
        ObservationTime,
        ObservationTrigger.WindowsNetworkStatusChanged,
        new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
        adapters,
        DnsOverHttpsSystemPolicy.NotConfigured);
}
