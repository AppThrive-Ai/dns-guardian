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
/// One notification when a VPN or virtual network with its own DNS connects while the app
/// is running (request 9, part F3).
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
    public void TheFirstObservationAfterTheAppStarts_NeverNotifies_AndTakesWhatIsConnectedAsKnown()
    {
        VpnConnectedNotificationStep step = Advance(adapterIdsConnectedBefore: null, Ethernet, Tunnel);

        Assert.Empty(step.Notifications);
        Assert.Equal([Tunnel.AdapterId], step.ConnectedAdapterIds);
    }

    [Fact]
    public void WhenATunnelAppears_OneNotificationSaysSoInTheCardsWords()
    {
        VpnConnectedNotificationStep step = Advance(new HashSet<Guid>(), Ethernet, Tunnel);

        ProtectionNotification notification = Assert.Single(step.Notifications);
        Assert.Equal(ProtectionNotificationKind.VpnOrVirtualNetworkConnected, notification.Kind);
        Assert.Equal("VPN or virtual network connected", notification.Title);
        Assert.Equal(
            "\"Quad9\" (Test adapter description) uses its own DNS · no encryption set in Windows. Not managed by DNS Guardian.",
            notification.Message);
    }

    [Fact]
    public void WhileItStaysConnected_NothingIsRepeated()
    {
        VpnConnectedNotificationStep first = Advance(new HashSet<Guid>(), Ethernet, Tunnel);
        VpnConnectedNotificationStep second = Advance(first.ConnectedAdapterIds, Ethernet, Tunnel);

        Assert.Empty(second.Notifications);
        Assert.Equal([Tunnel.AdapterId], second.ConnectedAdapterIds);
    }

    [Fact]
    public void WhenItDisconnects_NothingIsSaid_AndConnectingAgainNotifiesAgain()
    {
        VpnConnectedNotificationStep connected = Advance(new HashSet<Guid>(), Ethernet, Tunnel);

        VpnConnectedNotificationStep disconnected = Advance(connected.ConnectedAdapterIds, Ethernet);
        Assert.Empty(disconnected.Notifications);
        Assert.Empty(disconnected.ConnectedAdapterIds);

        VpnConnectedNotificationStep connectedAgain = Advance(disconnected.ConnectedAdapterIds, Ethernet, Tunnel);
        Assert.Single(connectedAgain.Notifications);
    }

    [Fact]
    public void AVirtualAdapterWithoutDnsServers_OrOneThatIsNotConnected_IsNotAnnounced()
    {
        NetworkAdapterDnsConfiguration withoutDns = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Virtual switch");
        NetworkAdapterDnsConfiguration notConnected = TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: "Idle VPN", ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]);

        VpnConnectedNotificationStep step = Advance(new HashSet<Guid>(), Ethernet, withoutDns, notConnected);

        Assert.Empty(step.Notifications);
    }

    [Fact]
    public void ANewWifiOrEthernetConnection_IsNotAnnouncedByThisNotification()
    {
        VpnConnectedNotificationStep step = Advance(new HashSet<Guid>(), Ethernet);

        Assert.Empty(step.Notifications);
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

        VpnConnectedNotificationStep step = Advance(new HashSet<Guid>(), Ethernet, encryptedTunnel);

        Assert.Equal(
            "\"Work VPN\" (Test adapter description) uses its own DNS · encryption required. Not managed by DNS Guardian.",
            Assert.Single(step.Notifications).Message);
    }

    private static VpnConnectedNotificationStep Advance(IReadOnlySet<Guid>? adapterIdsConnectedBefore, params NetworkAdapterDnsConfiguration[] adapters)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
        HomeSummary homeSummary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);

        return VpnConnectedNotificationPolicy.Advance(adapterIdsConnectedBefore, homeSummary, observation);
    }
}
