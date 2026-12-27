using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Which connection Windows asks first, and the fifth state, DNS via VPN (request 10).
/// The rules these tests protect: "asked first" is claimed only on evidence (a lower
/// interface metric than every other connection with DNS servers, or a rule for every
/// name); a tie or a missing metric claims nothing; the state of the person's own
/// connections is still worked out and still decides what Home offers.
/// </summary>
public sealed class VpnLookupsTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");

    private static readonly NetworkAdapterDnsConfiguration EthernetWithQuad9 = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [Quad9Address],
        dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Address, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv6InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration EthernetOnRouter = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]) with { Ipv4InterfaceMetric = 25 };

    // As on the owner's PC: a tunnel named like a provider, with an IPv6 DNS server only.
    private static readonly NetworkAdapterDnsConfiguration Tunnel = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Quad9",
        ipv6DnsServers: [IPAddress.Parse("fd99::1367")]) with { Ipv4InterfaceMetric = 5, Ipv6InterfaceMetric = 5 };

    private static readonly NetworkAdapterDnsConfiguration Tailscale =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale") with { Ipv4InterfaceMetric = 5, Ipv6InterfaceMetric = 5 };

    private static readonly IPAddress TailscaleResolver = IPAddress.Parse("100.100.100.100");

    private static NameResolutionRule RuleForSomeNames(Guid? adapterId)
    {
        return new NameResolutionRule([".0.e.1.a.ip6.arpa", ".100.100.in-addr.arpa", ".tail0123.ts.net", ".ts.net"], [TailscaleResolver], adapterId);
    }

    // ---- Classification ----------------------------------------------------------------

    [Fact]
    public void AVpnWithTheLowestMetric_IsAskedFirst_AlsoWhenItsDnsServersAreIpv6Only()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tunnel]);

        Assert.Equal(Tunnel.AdapterId, observation.VpnOrVirtualNetworkAskedFirst?.Configuration.AdapterId);
        Assert.Empty(observation.VpnOrVirtualNetworksAskedForSomeNames);
    }

    [Fact]
    public void AVpnThatIsNotPreferred_OrTiesWithYourConnection_OrHasNoMetric_IsNotAskedFirst()
    {
        Assert.Null(Observe([EthernetWithQuad9, Tunnel with { Ipv6InterfaceMetric = 50 }]).VpnOrVirtualNetworkAskedFirst);
        Assert.Null(Observe([EthernetWithQuad9, Tunnel with { Ipv6InterfaceMetric = 25 }]).VpnOrVirtualNetworkAskedFirst);
        Assert.Null(Observe([EthernetWithQuad9, Tunnel with { Ipv6InterfaceMetric = null }]).VpnOrVirtualNetworkAskedFirst);
    }

    [Fact]
    public void OnlyTheMetricOfAFamilyWithDnsServersCounts()
    {
        // The tunnel has DNS servers on IPv6 only, so its low IPv4 metric says nothing.
        NetworkAdapterDnsConfiguration tunnelPreferredOnIpv4Only = Tunnel with { Ipv4InterfaceMetric = 5, Ipv6InterfaceMetric = 50 };

        Assert.Null(Observe([EthernetWithQuad9, tunnelPreferredOnIpv4Only]).VpnOrVirtualNetworkAskedFirst);

        NetworkAdapterDnsConfiguration ipv4OnlyTunnel = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Work VPN",
            ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]) with { Ipv4InterfaceMetric = 5 };
        Assert.Equal(ipv4OnlyTunnel.AdapterId, Observe([EthernetWithQuad9, ipv4OnlyTunnel]).VpnOrVirtualNetworkAskedFirst?.Configuration.AdapterId);
    }

    [Fact]
    public void ARuleForEveryName_MakesTheVpnThatReachesItsServersAskedFirst_WhateverTheMetrics()
    {
        NameResolutionRule ruleForEveryName = new(["."], [IPAddress.Parse("10.8.0.1")], Tailscale.AdapterId);
        DnsObservation observation = Observe([EthernetWithQuad9 with { Ipv4InterfaceMetric = 1 }, Tailscale], ruleForEveryName);

        Assert.Equal(Tailscale.AdapterId, observation.VpnOrVirtualNetworkAskedFirst?.Configuration.AdapterId);
        Assert.Equal(DnsProtectionState.DnsViaVpn, Evaluate(observation).StateAtTheTop);
    }

    [Fact]
    public void RulesForSomeNames_MakeTheVpnAskedForSomeNames_AndGiveItACard_WithoutChangingTheState()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tailscale], RuleForSomeNames(Tailscale.AdapterId));

        Assert.Null(observation.VpnOrVirtualNetworkAskedFirst);
        Assert.Equal([Tailscale.AdapterId], observation.VpnOrVirtualNetworksAskedForSomeNames.Select(adapter => adapter.Configuration.AdapterId));
        Assert.Equal([Tailscale.AdapterId], observation.VpnOrVirtualNetworksWithACard.Select(adapter => adapter.Configuration.AdapterId));
        Assert.Equal(DnsProtectionState.DnsSecured, Evaluate(observation).StateAtTheTop);

        // Ordinary names first, the shortest first; reverse-lookup zones last.
        Assert.Equal(["ts.net", "tail0123.ts.net", "0.e.1.a.ip6.arpa", "100.100.in-addr.arpa"], observation.GetNamesAskedThrough(observation.Adapters[1]));
    }

    [Fact]
    public void ARuleWhoseServersNoConnectionReaches_OrThatYourOwnConnectionReaches_TagsNoVpn()
    {
        Assert.Empty(Observe([EthernetWithQuad9, Tailscale], RuleForSomeNames(null)).VpnOrVirtualNetworksWithACard);
        Assert.Empty(Observe([EthernetWithQuad9, Tailscale], RuleForSomeNames(EthernetWithQuad9.AdapterId)).VpnOrVirtualNetworksWithACard);
    }

    [Fact]
    public void ATunnelWithoutDnsServersAndWithoutRules_GetsNoCard()
    {
        Assert.Empty(Observe([EthernetWithQuad9, Tailscale]).VpnOrVirtualNetworksWithACard);
    }

    // ---- The state DNS via VPN -----------------------------------------------------------

    [Fact]
    public void WhileAVpnIsAskedFirst_TheStateAtTheTopIsDnsViaVpn_AndYourOwnConnectionsKeepTheirState()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tunnel]);
        DnsProtectionEvaluation evaluation = Evaluate(observation);
        HomeSummary summary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Equal(DnsProtectionState.DnsViaVpn, evaluation.StateAtTheTop);
        Assert.Equal("DNS via VPN", summary.StateTitle);
        Assert.Equal(DnsProtectionState.DnsSecured, summary.State);
        Assert.Equal(DnsProtectionState.DnsViaVpn, summary.StateAtTheTop);
        Assert.Equal("Windows prefers a VPN's DNS for your lookups", summary.StateSentence);
        Assert.Equal("Windows prefers a VPN or virtual network's DNS servers for your lookups, so they see them. DNS Guardian cannot see how it protects them.", summary.WhySentence);
        Assert.Equal("DNS via VPN \"Quad9\"", DnsProtectionDescriber.DescribeStateLine(evaluation));
        Assert.Equal("DNS Guardian: DNS via VPN \"Quad9\"", DnsProtectionDescriber.DescribeForTooltip(evaluation));

        HomeEvidenceRow ownCard = summary.EvidenceRows[0];
        Assert.Equal(EvidenceLineKind.EncryptionRequired, ownCard.LineKind);
        Assert.Equal(string.Empty, ownCard.LookupsTag);

        HomeEvidenceRow tunnelCard = summary.EvidenceRows[1];
        Assert.Equal("Preferred", tunnelCard.LookupsTag);
        Assert.Contains(
            new HomeConnectionFact("Lookups", "Preferred: Windows uses this connection's answer if it has one. Its interface metric is 5, against 25 for Ethernet 2; Windows prefers the lowest."),
            tunnelCard.Facts);
    }

    [Fact]
    public void AVpnThatARuleSendsEveryNameTo_IsTaggedAskedForEveryName_NotPreferred()
    {
        // The owner's wording (2026-12-27): a rule sends every name there, which is not
        // a preference by interface metric.
        DnsObservation observation = Observe([EthernetWithQuad9, Tunnel], new NameResolutionRule(["."], [IPAddress.Parse("fd99::1367")], Tunnel.AdapterId));
        HomeSummary summary = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false);

        HomeEvidenceRow tunnelCard = summary.EvidenceRows.Single(row => row.ConnectionName == "Quad9");
        Assert.Equal("Asked for every name", tunnelCard.LookupsTag);
        Assert.Contains(
            new HomeConnectionFact("Lookups", "Asked for every name: a name-resolution rule sends every name to DNS servers reached through this connection."),
            tunnelCard.Facts);
    }

    [Fact]
    public void DnsViaVpnAppliesAlsoWhenYourOwnConnectionsAreNotSecured_AndUseQuad9IsStillOffered()
    {
        DnsObservation observation = Observe([EthernetOnRouter, Tunnel]);
        DnsProtectionEvaluation evaluation = Evaluate(observation);
        HomeSummary summary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(DnsProtectionState.DnsViaVpn, summary.StateAtTheTop);
        Assert.True(summary.OffersUseQuad9);
        Assert.Equal(EvidenceLineKind.NotEncrypted, summary.EvidenceRows[0].LineKind);
    }

    [Fact]
    public void NoInternetComesBeforeDnsViaVpn()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tunnel], WindowsConnectivityLevel.None);
        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.NoInternet, evaluation.StateAtTheTop);
        Assert.Equal("No Internet", HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false).StateTitle);
    }

    [Fact]
    public void WhenTheVpnIsNoLongerAskedFirst_TheStateOfYourOwnConnectionsIsAtTheTopAgain()
    {
        DnsObservation observation = Observe([EthernetWithQuad9]);
        HomeSummary summary = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false);

        Assert.Equal(DnsProtectionState.DnsSecured, summary.StateAtTheTop);
        Assert.Equal("DNS Secured", summary.StateTitle);
        Assert.Equal("Lookups go to Quad9, encrypted", summary.StateSentence.TrimEnd('.'));
    }

    [Fact]
    public void WhatThisMeans_SaysWhoseAnswerWindowsUses_AndThatYourOtherConnectionsMayBeAsked()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tunnel]);
        DnsExplanation explanation = DnsExplainer.Explain(observation, Evaluate(observation));

        Assert.EndsWith(
            "Windows uses the answer of the connection it prefers, if it has one. While \"Quad9\" is connected, that is its DNS server. Your other connections may be asked at the same time.",
            explanation.WhatThisMeans,
            StringComparison.Ordinal);
    }

    // ---- A card for a VPN that is asked for some names ------------------------------------

    [Fact]
    public void AVpnAskedForSomeNames_HasACardThatNamesTheFirstAndCountsTheRest()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tailscale], RuleForSomeNames(Tailscale.AdapterId));
        HomeSummary summary = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false);

        HomeEvidenceRow card = summary.EvidenceRows.Single(row => row.ConnectionName == "Tailscale");
        Assert.Equal(HomeConnectionGroup.VpnOrVirtualNetwork, card.Group);
        Assert.Equal("Asked for some names", card.LookupsTag);
        Assert.Equal("Test adapter description · ts.net and 3 more. Not managed by DNS Guardian.", card.HomeCardDescription);
        Assert.True(card.IsStateMarkNeutral);
        Assert.Contains(new HomeConnectionFact("Lookups", "Asked for 4 names, by name-resolution rules on this PC."), card.Facts);
        Assert.DoesNotContain(card.Facts, fact => fact.Label == "Encryption");
        Assert.Equal(4, card.NamesAskedFor.Count);

        // The sentence of request 9 is for a VPN that only uses its own DNS.
        Assert.Equal("Lookups go to Quad9, encrypted", summary.StateSentence.TrimEnd('.'));
        Assert.Equal(["Wi-Fi and Ethernet", "VPN or virtual network"], [summary.DescribeGroupHeading(HomeConnectionGroup.WifiAndEthernet), summary.DescribeGroupHeading(HomeConnectionGroup.VpnOrVirtualNetwork)]);
    }

    [Fact]
    public void OnTheOwnersPc_TheTunnelIsAskedFirst_AndTailscaleForSomeNames()
    {
        DnsObservation observation = Observe([EthernetWithQuad9, Tunnel, Tailscale], RuleForSomeNames(Tailscale.AdapterId));
        HomeSummary summary = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false);

        Assert.Equal("DNS via VPN", summary.StateTitle);
        Assert.Equal(
            [("Ethernet 2", string.Empty), ("Quad9", "Preferred"), ("Tailscale", "Asked for some names")],
            summary.EvidenceRows.Select(row => (row.ConnectionName, row.LookupsTag)));
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, params NameResolutionRule[] rules)
    {
        return Observe(adapters, WindowsConnectivityLevel.InternetAccess, rules);
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, WindowsConnectivityLevel connectivityLevel, params NameResolutionRule[] rules)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules,
        };
    }

    private static DnsProtectionEvaluation Evaluate(DnsObservation observation)
    {
        return DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
    }
}
