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

    // ---- A VPN's DNS servers take the first place (owner, 2026-12-10) ----------------

    private static readonly NetworkAdapterDnsConfiguration EthernetWithMetric = Ethernet with { Ipv4InterfaceMetric = 25 };
    private static readonly NetworkAdapterDnsConfiguration TunnelPutFirst = Tunnel with { Ipv4InterfaceMetric = 5 };

    [Fact]
    public void WhenAVpnsDnsServersTakeTheFirstPlace_ItIsSaidEveryTime_AlsoForAVpnSeenBefore()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric, TunnelPutFirst);

        ProtectionNotification notification = Assert.Single(
            Observe(ref state, [EthernetWithMetric, TunnelPutFirst], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));

        Assert.Equal(ProtectionNotificationKind.VpnDnsServersComeFirst, notification.Kind);
        Assert.Equal("DNS via VPN", notification.Title);
        Assert.Equal(
            "\"Quad9\" (Test adapter description) connected, and Windows now puts its DNS servers first, before your router on Ethernet. Your settings are unchanged and come first again when it disconnects.",
            notification.Message);
    }

    [Fact]
    public void AVpnSeenForTheFirstTimeWhoseDnsServersComeFirst_GetsThatOneNotificationOnly()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric);

        ProtectionNotification notification = Assert.Single(
            Observe(ref state, [EthernetWithMetric, TunnelPutFirst], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));

        Assert.Equal(ProtectionNotificationKind.VpnDnsServersComeFirst, notification.Kind);
    }

    [Fact]
    public void WhileTheVpnStaysFirst_AndAtTheStartOfTheApp_NothingIsSaid()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric, TunnelPutFirst);

        Assert.Empty(Observe(ref state, [EthernetWithMetric, TunnelPutFirst], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: TunnelPutFirst.AdapterId));
        Assert.Empty(Observe(ref state, [EthernetWithMetric, TunnelPutFirst], hasDnsOrderToCompareWith: false, vpnIdAskedFirstBefore: null));
    }

    private static readonly NetworkAdapterDnsConfiguration SecuredEthernet = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("9.9.9.9")],
        dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(IPAddress.Parse("9.9.9.9"), "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25 };

    [Fact]
    public void WhenDnsViaVpnEnds_ItIsSaidWhateverStateFollows_WithTheStatesNameAsTitle()
    {
        // A tunnel can drop without the person meaning it to (owner, 2026-12-10).
        DnsMonitoringState secured = StateAfterSeeing(SecuredEthernet, TunnelPutFirst);
        ProtectionNotification backToSecured = Assert.Single(
            Observe(ref secured, [SecuredEthernet], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: TunnelPutFirst.AdapterId));
        Assert.Equal(ProtectionNotificationKind.VpnNoLongerAskedFirst, backToSecured.Kind);
        Assert.Equal("DNS Secured", backToSecured.Title);
        Assert.Equal("\"Quad9\" (Test adapter description) disconnected. Quad9 on Ethernet 2 comes first again.", backToSecured.Message);

        DnsMonitoringState notSecured = StateAfterSeeing(EthernetWithMetric, TunnelPutFirst);
        ProtectionNotification backToNotSecured = Assert.Single(
            Observe(ref notSecured, [EthernetWithMetric], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: TunnelPutFirst.AdapterId));
        Assert.Equal("DNS Not Secured", backToNotSecured.Title);
        Assert.Equal("\"Quad9\" (Test adapter description) disconnected. Your router on Ethernet comes first again, not encrypted.", backToNotSecured.Message);
    }

    [Fact]
    public void AVpnThatStaysConnectedButIsNoLongerPreferred_IsNotSaidToHaveDisconnected()
    {
        DnsMonitoringState state = StateAfterSeeing(SecuredEthernet, TunnelPutFirst);
        NetworkAdapterDnsConfiguration tunnelPutLast = TunnelPutFirst with { Ipv4InterfaceMetric = 50 };

        ProtectionNotification notification = Assert.Single(
            Observe(ref state, [SecuredEthernet, tunnelPutLast], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: TunnelPutFirst.AdapterId));

        Assert.Equal("\"Quad9\" (Test adapter description) is no longer asked first. Quad9 on Ethernet 2 comes first again.", notification.Message);
    }

    [Fact]
    public void AVpnThatStopsBeingAskedForSomeNames_RaisesNothing()
    {
        DnsMonitoringState state = StateAfterSeeing(SecuredEthernet);

        Assert.Empty(Observe(ref state, [SecuredEthernet], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null, rules: null, vpnIdAskedForSomeNamesBefore: Guid.NewGuid()));
    }

    // ---- A tunnel that reconnects again and again (VpnNotificationTracker) --------------

    [Fact]
    public void WithinTenMinutes_OnePairIsSaid_AndFurtherOnesAreHeldBack()
    {
        VpnNotificationTracker tracker = new();
        DateTimeOffset start = ObservationTime;

        Assert.Empty(Track(tracker, start, SecuredEthernet));
        Assert.Equal("DNS via VPN", Assert.Single(Track(tracker, start.AddMinutes(1), SecuredEthernet, TunnelPutFirst)).Title);
        Assert.Equal("DNS Secured", Assert.Single(Track(tracker, start.AddMinutes(2), SecuredEthernet)).Title);

        // The same pair again, and again: nothing, and nothing is waiting, because the
        // tunnel is where the last notification left it.
        Assert.Empty(Track(tracker, start.AddMinutes(3), SecuredEthernet, TunnelPutFirst));
        Assert.NotNull(tracker.HeldBackUntilUtc);
        Assert.Empty(Track(tracker, start.AddMinutes(4), SecuredEthernet));
        Assert.Null(tracker.HeldBackUntilUtc);
    }

    [Fact]
    public void WhenTheTunnelEndsUpInTheOtherState_ThatIsSaidOnceTheTenMinutesAreOver()
    {
        VpnNotificationTracker tracker = new();
        DateTimeOffset start = ObservationTime;
        Track(tracker, start, SecuredEthernet);
        Track(tracker, start.AddMinutes(1), SecuredEthernet, TunnelPutFirst);
        Track(tracker, start.AddMinutes(2), SecuredEthernet);

        // Connected again and staying so: held back until the first of the pair is
        // ten minutes old, which is when the window asks Windows again.
        Assert.Empty(Track(tracker, start.AddMinutes(3), SecuredEthernet, TunnelPutFirst));
        Assert.Equal(start.AddMinutes(11), tracker.HeldBackUntilUtc);

        ProtectionNotification notification = Assert.Single(Track(tracker, start.AddMinutes(11).AddSeconds(1), SecuredEthernet, TunnelPutFirst));
        Assert.Equal("DNS via VPN", notification.Title);
        Assert.Null(tracker.HeldBackUntilUtc);
    }

    [Fact]
    public void AfterTenQuietMinutes_APairIsSaidAgain()
    {
        VpnNotificationTracker tracker = new();
        DateTimeOffset start = ObservationTime;
        Track(tracker, start, SecuredEthernet);
        Track(tracker, start.AddMinutes(1), SecuredEthernet, TunnelPutFirst);
        Track(tracker, start.AddMinutes(2), SecuredEthernet);

        Assert.Single(Track(tracker, start.AddMinutes(20), SecuredEthernet, TunnelPutFirst));
        Assert.Single(Track(tracker, start.AddMinutes(21), SecuredEthernet));
    }

    private static IReadOnlyList<ProtectionNotification> Track(VpnNotificationTracker tracker, DateTimeOffset observedAt, params NetworkAdapterDnsConfiguration[] adapters)
    {
        DnsObservation observation = new(
            observedAt,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, observedAt),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
        HomeSummary homeSummary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);
        return tracker.Advance([], homeSummary, observation, evaluation, isStateAlreadyAnnounced: false);
    }

    // ---- Asked for some names, by name-resolution rules (request 10) ------------------

    private static readonly NetworkAdapterDnsConfiguration TunnelWithoutDns =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale");

    private static NameResolutionRule[] RulesForSomeNames(Guid adapterId)
    {
        return [new NameResolutionRule([".ts.net", ".100.100.in-addr.arpa"], [IPAddress.Parse("100.100.100.100")], adapterId)];
    }

    [Fact]
    public void WhenAVpnStartsToBeAskedForSomeNames_OneNotificationSaysSo_WithoutAnyName()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric);

        ProtectionNotification notification = Assert.Single(Observe(
            ref state,
            [EthernetWithMetric, TunnelWithoutDns],
            hasDnsOrderToCompareWith: true,
            vpnIdAskedFirstBefore: null,
            rules: RulesForSomeNames(TunnelWithoutDns.AdapterId)));

        Assert.Equal(ProtectionNotificationKind.VpnAskedForSomeNames, notification.Kind);
        Assert.Equal("A VPN is now asked for some names", notification.Title);
        Assert.Equal("\"Tailscale\" (Test adapter description). Your other lookups are unchanged. Not managed by DNS Guardian.", notification.Message);
        Assert.DoesNotContain("ts.net", notification.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhileItStaysAskedForSomeNames_AndAtTheStartOfTheApp_NothingIsSaid()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric);
        NameResolutionRule[] rules = RulesForSomeNames(TunnelWithoutDns.AdapterId);

        Assert.Empty(Observe(ref state, [EthernetWithMetric, TunnelWithoutDns], hasDnsOrderToCompareWith: false, vpnIdAskedFirstBefore: null, rules));
        Assert.Empty(Observe(ref state, [EthernetWithMetric, TunnelWithoutDns], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null, rules, vpnIdAskedForSomeNamesBefore: TunnelWithoutDns.AdapterId));
    }

    [Fact]
    public void ATunnelThatBringsNoDnsServersAndNoRules_IsNeverMentioned()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric);

        Assert.Empty(Observe(ref state, [EthernetWithMetric, TunnelWithoutDns], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));
        Assert.Empty(Observe(ref state, [EthernetWithMetric], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));
    }

    [Fact]
    public void AVpnThatDoesNotComeFirst_OrAnOrderThatCannotBeSaid_GivesNoSuchNotification()
    {
        DnsMonitoringState state = StateAfterSeeing(EthernetWithMetric, TunnelPutFirst);
        NetworkAdapterDnsConfiguration tunnelPutLast = Tunnel with { Ipv4InterfaceMetric = 50 };
        NetworkAdapterDnsConfiguration tunnelWithTheSameMetric = Tunnel with { Ipv4InterfaceMetric = 25 };

        Assert.Empty(Observe(ref state, [EthernetWithMetric, tunnelPutLast], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));
        Assert.Empty(Observe(ref state, [EthernetWithMetric, tunnelWithTheSameMetric], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));

        // Windows reported no metric: nothing is claimed.
        Assert.Empty(Observe(ref state, [Ethernet, Tunnel], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));
    }

    [Fact]
    public void TheNotificationNamesTheProviderSetOnThePersonsOwnConnection()
    {
        IPAddress quad9 = IPAddress.Parse("9.9.9.9");
        NetworkAdapterDnsConfiguration ethernetWithQuad9 = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet 2",
            ipv4DnsServers: [quad9],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(quad9, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25 };
        DnsMonitoringState state = StateAfterSeeing(ethernetWithQuad9, TunnelPutFirst);

        ProtectionNotification notification = Assert.Single(
            Observe(ref state, [ethernetWithQuad9, TunnelPutFirst], hasDnsOrderToCompareWith: true, vpnIdAskedFirstBefore: null));

        Assert.Contains("before Quad9 on Ethernet 2. Your settings are unchanged", notification.Message, StringComparison.Ordinal);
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
        return Observe(ref state, adapters, hasDnsOrderToCompareWith: false, vpnIdAskedFirstBefore: null);
    }

    private static IReadOnlyList<ProtectionNotification> Observe(
        ref DnsMonitoringState state,
        NetworkAdapterDnsConfiguration[] adapters,
        bool hasDnsOrderToCompareWith,
        Guid? vpnIdAskedFirstBefore,
        IReadOnlyList<NameResolutionRule>? rules = null,
        Guid? vpnIdAskedForSomeNamesBefore = null)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules ?? [],
        };
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
        HomeSummary homeSummary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);
        VpnLookupRoles? rolesBefore = hasDnsOrderToCompareWith
            ? new VpnLookupRoles(
                vpnIdAskedFirstBefore,
                vpnIdAskedFirstBefore is null ? null : "Quad9",
                vpnIdAskedFirstBefore is null ? null : "Test adapter description",
                vpnIdAskedForSomeNamesBefore is null ? new HashSet<Guid>() : new HashSet<Guid> { vpnIdAskedForSomeNamesBefore.Value })
            : null;

        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, evaluation, wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);
        state = step.NewState;
        return VpnConnectedNotificationPolicy.Decide(step.NewChanges, homeSummary, observation, evaluation, rolesBefore, isStateAlreadyAnnounced: step.Notification is not null);
    }
}
