using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// One notification the first time a VPN or virtual network with its own DNS is seen
/// (request 9, part F3; owner's decision of 2026-12-10: not at later connects of the
/// same one).
/// </summary>
public sealed class VpnConnectedNotificationPolicyTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");

    private static readonly NetworkAdapterDnsConfiguration Ethernet =
        TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [RouterAddress]);

    // Named like a provider, as on the acceptance PC.
    private static readonly NetworkAdapterDnsConfiguration Tunnel =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Quad9", ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]);

    [Fact]
    public void TheVeryFirstObservationOnAPc_AnnouncesNothing()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;

        Assert.Empty(Observe(ref state, Ethernet, Tunnel));
    }

    [Fact]
    public void WhenATunnelIsSeenForTheFirstTime_OneNotificationSaysSoInTheCardsWords()
    {
        DnsMonitoringState state = StateAfterSeeing(Ethernet);

        ProtectionNotification notification = Assert.Single(Observe(ref state, Ethernet, Tunnel));
        Assert.Equal(ProtectionNotificationKind.VpnOrVirtualNetworkConnected, notification.Kind);
        Assert.Equal("VPN or virtual network connected", notification.Title);
        Assert.Equal(
            "\"Quad9\" (Test adapter description) uses its own DNS · no encryption set in Windows. Not managed by DNS Guardian.",
            notification.Message);
    }

    [Fact]
    public void WhileItStaysConnected_NothingIsRepeated()
    {
        DnsMonitoringState state = StateAfterSeeing(Ethernet);
        Observe(ref state, Ethernet, Tunnel);

        Assert.Empty(Observe(ref state, Ethernet, Tunnel));
    }

    [Fact]
    public void WhenItDisconnects_NothingIsSaid_AndConnectingAgainIsNotAnnouncedAgain()
    {
        DnsMonitoringState state = StateAfterSeeing(Ethernet);
        Assert.Single(Observe(ref state, Ethernet, Tunnel));

        Assert.Empty(Observe(ref state, Ethernet));
        Assert.Empty(Observe(ref state, Ethernet, Tunnel));
    }

    [Fact]
    public void ATunnelSeenInAnEarlierRun_IsNotAnnouncedInThisOne()
    {
        // What is remembered is kept between runs, so a state that already holds the
        // tunnel stands for DNS Guardian closed and started again.
        DnsMonitoringState stateKeptFromAnEarlierRun = StateAfterSeeing(Ethernet, Tunnel);

        Assert.Empty(Observe(ref stateKeptFromAnEarlierRun, Ethernet));
        Assert.Empty(Observe(ref stateKeptFromAnEarlierRun, Ethernet, Tunnel));
    }

    [Fact]
    public void ATunnelSeenBeforeWithoutDnsServers_IsAnnouncedWhenItHasThem()
    {
        NetworkAdapterDnsConfiguration tunnelWithoutDns = Tunnel with { EffectiveIpv4DnsServers = [] };
        DnsMonitoringState state = StateAfterSeeing(Ethernet, tunnelWithoutDns);

        Assert.Single(Observe(ref state, Ethernet, Tunnel));
        Assert.Empty(Observe(ref state, Ethernet, Tunnel));
    }

    [Fact]
    public void ATunnelWhoseDnsServersChange_IsNotAnnouncedAgain()
    {
        DnsMonitoringState state = StateAfterSeeing(Ethernet, Tunnel);

        Assert.Empty(Observe(ref state, Ethernet, Tunnel with { EffectiveIpv4DnsServers = [IPAddress.Parse("10.2.0.2")] }));
    }

    [Fact]
    public void AVirtualAdapterWithoutDnsServers_OrOneThatIsNotConnected_IsNotAnnounced()
    {
        NetworkAdapterDnsConfiguration withoutDns = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Virtual switch");
        NetworkAdapterDnsConfiguration notConnected = TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: "Idle VPN", ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]);

        DnsMonitoringState state = StateAfterSeeing(Ethernet);

        Assert.Empty(Observe(ref state, Ethernet, withoutDns, notConnected));
    }

    [Fact]
    public void ANewWifiOrEthernetConnection_IsNotAnnouncedByThisNotification()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Observe(ref state, Tunnel);

        Assert.Empty(Observe(ref state, Tunnel, Ethernet));
    }

    [Fact]
    public void ATunnelWithRequiredEncryption_IsAnnouncedWithThatAssessment()
    {
        IPAddress server = IPAddress.Parse("10.2.0.1");
        NetworkAdapterDnsConfiguration encryptedTunnel = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Work VPN",
            ipv4DnsServers: [server],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(server, "https://dns.work.example/dns-query", UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false)]);

        DnsMonitoringState state = StateAfterSeeing(Ethernet);

        Assert.Equal(
            "\"Work VPN\" (Test adapter description) uses its own DNS · encryption required. Not managed by DNS Guardian.",
            Assert.Single(Observe(ref state, Ethernet, encryptedTunnel)).Message);
    }

    private static DnsMonitoringState StateAfterSeeing(params NetworkAdapterDnsConfiguration[] adapters)
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Observe(ref state, adapters);
        return state;
    }

    /// <summary>
    /// One observation, taken through the watch as the app does: the changes it finds
    /// are what the policy decides from.
    /// </summary>
    private static IReadOnlyList<ProtectionNotification> Observe(ref DnsMonitoringState state, params NetworkAdapterDnsConfiguration[] adapters)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
        HomeSummary homeSummary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);

        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, evaluation, wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);
        state = step.NewState;
        return VpnConnectedNotificationPolicy.Decide(step.NewChanges, homeSummary, observation);
    }
}
