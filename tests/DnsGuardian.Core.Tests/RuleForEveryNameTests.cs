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
/// A name-resolution rule for every name that does not lead to a VPN (request 12). The
/// rules these tests protect: while such a rule is in effect no verdict on the
/// connections' settings is shown at the top, because Windows asks the rule's servers
/// first; the connections keep their own state on their cards; who made the rule is
/// never said; and its appearing, changing and going are told and recorded, never
/// repaired.
/// </summary>
public sealed class RuleForEveryNameTests
{
    private static readonly DateTimeOffset StartTime = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");

    private static readonly NetworkAdapterDnsConfiguration SecuredEthernet = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [Quad9Address],
        dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Address, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration EthernetOnRouter = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]) with { AdapterId = SecuredEthernet.AdapterId, Ipv4InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration Tunnel = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Work VPN",
        ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]) with { Ipv4InterfaceMetric = 5 };

    private static NameResolutionRule RuleForEveryName(Guid? reachedThrough, params string[] servers)
    {
        return new NameResolutionRule(["."], servers.Select(IPAddress.Parse).ToList(), reachedThrough);
    }

    // ---- The state -----------------------------------------------------------------------

    [Theory]
    [InlineData("127.0.0.1", "a program on this PC (127.0.0.1)")]
    [InlineData("::1", "a program on this PC (::1)")]
    [InlineData("192.168.1.53", "192.168.1.53")]
    [InlineData("203.0.113.53", "203.0.113.53")]
    public void ARuleForEveryName_ToALoopbackALocalOrAPublicAddress_GivesDnsViaRule_AndSaysWhere(string server, string expectedWhere)
    {
        DnsObservation observation = Observe([SecuredEthernet], RuleForEveryName(SecuredEthernet.AdapterId, server));
        DnsProtectionEvaluation evaluation = Evaluate(observation);
        HomeSummary summary = HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Equal(DnsProtectionState.DnsViaRule, evaluation.StateAtTheTop);
        Assert.Equal("DNS via Rule", summary.StateTitle);
        Assert.Equal("A rule sends every lookup elsewhere first", summary.StateSentence);
        Assert.Equal(
            $"A rule on this PC sends every lookup to {expectedWhere} first. DNS Guardian cannot see how they are handled there. Windows looks at such rules before your connections' own DNS servers, and this one is for every name.",
            summary.WhySentence);
        Assert.Equal("DNS Guardian: DNS via Rule", DnsProtectionDescriber.DescribeForTooltip(evaluation));

        // Not a verdict: the connection keeps its own state and mark.
        Assert.Equal(EvidenceLineKind.EncryptionRequired, summary.EvidenceRows[0].LineKind);
    }

    [Fact]
    public void SeveralServers_AreSaidAsTheFirstAndHowManyMore()
    {
        DnsObservation observation = Observe([SecuredEthernet], RuleForEveryName(null, "127.0.0.1", "203.0.113.53", "2001:db8::53"));

        Assert.StartsWith(
            "A rule on this PC sends every lookup to a program on this PC (127.0.0.1) and 2 more first. DNS Guardian cannot see how they are handled there.",
            HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false).WhySentence,
            StringComparison.Ordinal);
    }

    [Fact]
    public void WithOwnConnectionsNotSecured_TheStateIsStillDnsViaRule_AndUseQuad9IsStillOffered()
    {
        DnsObservation observation = Observe([EthernetOnRouter], RuleForEveryName(null, "127.0.0.1"));
        HomeSummary summary = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false);

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal(DnsProtectionState.DnsViaRule, summary.StateAtTheTop);
        Assert.True(summary.OffersUseQuad9);
        Assert.Equal(EvidenceLineKind.NotEncrypted, summary.EvidenceRows[0].LineKind);
    }

    [Fact]
    public void NoInternetComesFirst_ThenDnsViaVpn_ThenDnsViaRule()
    {
        NameResolutionRule ruleToAProgram = RuleForEveryName(null, "127.0.0.1");

        Assert.Equal(DnsProtectionState.NoInternet, Evaluate(Observe([SecuredEthernet], WindowsConnectivityLevel.None, ruleToAProgram)).StateAtTheTop);

        // A rule for every name whose servers a VPN reaches is DNS via VPN, as before.
        DnsObservation throughTheVpn = Observe([SecuredEthernet, Tunnel], RuleForEveryName(Tunnel.AdapterId, "10.8.0.1"));
        Assert.Equal(DnsProtectionState.DnsViaVpn, Evaluate(throughTheVpn).StateAtTheTop);
        Assert.Null(throughTheVpn.RuleForEveryNameNotThroughAVpn);

        // A rule that leads elsewhere comes before any interface's own servers, so a
        // VPN with the lowest metric is not asked first, and the state is DNS via Rule.
        DnsObservation elsewhere = Observe([SecuredEthernet, Tunnel], ruleToAProgram);
        Assert.Null(elsewhere.VpnOrVirtualNetworkAskedFirst);
        Assert.Equal(DnsProtectionState.DnsViaRule, Evaluate(elsewhere).StateAtTheTop);
    }

    [Fact]
    public void WithoutSuchARule_OrWithOneWithoutServers_NothingChanges()
    {
        DnsObservation withoutServers = Observe([SecuredEthernet], new NameResolutionRule(["."], [], null));

        Assert.Equal(DnsProtectionState.DnsSecured, Evaluate(Observe([SecuredEthernet])).StateAtTheTop);
        Assert.Equal(DnsProtectionState.DnsSecured, Evaluate(withoutServers).StateAtTheTop);
    }

    // ---- The cards -------------------------------------------------------------------------

    [Theory]
    [InlineData(false, "Sends every lookup to a program on this PC (127.0.0.1). Set on this PC. Not managed by DNS Guardian.", "On this PC")]
    [InlineData(true, "Sends every lookup to a program on this PC (127.0.0.1). Set by policy. Not managed by DNS Guardian.", "By policy")]
    public void TheRulesCard_SaysWhereWindowsKeepsIt_AndNeverWhoMadeIt(bool isSetByPolicy, string expectedDescription, string expectedSet)
    {
        DnsObservation observation = Observe([SecuredEthernet], RuleForEveryName(null, "127.0.0.1") with { IsSetByPolicy = isSetByPolicy });
        HomeRuleCard? card = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false).RuleForEveryNameCard;

        Assert.NotNull(card);
        Assert.Equal("Rule for every name", card.Title);
        Assert.Equal("Asked first", card.Tag);
        Assert.Equal(expectedDescription, card.Description);
        Assert.Equal(
            [new("Names", "Every name"), new("DNS servers", "127.0.0.1"), new("Set", expectedSet), new("Set by", "Not identified")],
            card.Facts);
    }

    [Fact]
    public void RulesForParticularNamesThatLeadToNoVpn_AreListedForDetails_AndChangeNothingElse()
    {
        NameResolutionRule ruleForSomeNames = new([".corp.example", ".intranet.example"], [IPAddress.Parse("10.20.0.53")], SecuredEthernet.AdapterId);
        DnsObservation observation = Observe([SecuredEthernet], ruleForSomeNames);
        HomeSummary summary = HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false);

        Assert.Equal(DnsProtectionState.DnsSecured, summary.StateAtTheTop);
        Assert.Null(summary.RuleForEveryNameCard);
        HomeRuleCard card = Assert.Single(summary.OtherNameResolutionRules);
        Assert.Equal("Rule for 2 names", card.Title);
        Assert.Equal(string.Empty, card.Tag);
        Assert.Equal(
            [new("Names", "corp.example and intranet.example"), new("DNS servers", "10.20.0.53"), new("Set", "On this PC"), new("Set by", "Not identified")],
            card.Facts);
    }

    [Fact]
    public void ARuleUnderWindowsOwnLabel_HasItsOwnDescription_AndIsStillNotSaidToBeMadeByWindows()
    {
        // Seen on a guest where nobody had set a rule (acceptance run on build 0.1.1143.0).
        NameResolutionRule windowsOwnRule = new(["fe3cr.delivery.mp.microsoft.com"], [IPAddress.Parse("162.159.36.2")], SecuredEthernet.AdapterId)
        {
            IsStoredUnderWindowsOwnLabel = true,
        };
        DnsObservation observation = Observe([SecuredEthernet], windowsOwnRule);

        HomeRuleCard card = Assert.Single(HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false).OtherNameResolutionRules);

        Assert.Equal("Rule for 1 name", card.Title);
        Assert.Equal(
            "Sends lookups of fe3cr.delivery.mp.microsoft.com to 162.159.36.2. Set on this PC under a name Windows gives rules it makes for its own use (DNS_RESILIENCY). Not managed by DNS Guardian.",
            card.Description);
        Assert.Equal(
            [
                new("Names", "fe3cr.delivery.mp.microsoft.com"),
                new("DNS servers", "162.159.36.2"),
                new("Set", "On this PC"),
                new("Set by", "Not identified"),
                new("Name", "Starts with DNS_RESILIENCY, as rules Windows makes for its own use do"),
            ],
            card.Facts);
    }

    [Theory]
    [InlineData("DNS_RESILIENCY_fe3cr.delivery.mp.microsoft.com", true)]
    [InlineData("dns_resiliency_example.net", true)]
    [InlineData("DNS_RESILIENCY", false)]
    [InlineData("DNS_RESILIENCYexample", false)]
    [InlineData("{9c0e2f6e-9d0b-4f6f-8e1a-0d7a3b1c2d3e}", false)]
    [InlineData("My DNS_RESILIENCY_ rule", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void WindowsOwnLabel_IsTheStartOfTheStoredName(string? storedRuleName, bool isWindowsOwn)
    {
        Assert.Equal(isWindowsOwn, NameResolutionRule.IsWindowsOwnRuleName(storedRuleName));
    }

    [Fact]
    public void TheLabelCountsForNothing_OnARuleForEveryName_OrOneSetByPolicy()
    {
        NameResolutionRule labelled = new(["example.net"], [IPAddress.Parse("10.0.0.53")], null) { IsStoredUnderWindowsOwnLabel = true };

        Assert.True(labelled.IsWindowsOwnByItsName);
        Assert.False((labelled with { IsSetByPolicy = true }).IsWindowsOwnByItsName);
        Assert.False((labelled with { Names = ["."] }).IsWindowsOwnByItsName);
        Assert.False((labelled with { IsStoredUnderWindowsOwnLabel = false }).IsWindowsOwnByItsName);
    }

    [Fact]
    public void ARuleForSomeNamesThatAVpnReaches_IsOnThatVpnsCard_NotInTheList()
    {
        NetworkAdapterDnsConfiguration tailscale = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale");
        DnsObservation observation = Observe([SecuredEthernet, tailscale], new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], tailscale.AdapterId));

        Assert.Empty(HomeDescriber.Describe(observation, Evaluate(observation), isOrganizationLikely: false).OtherNameResolutionRules);
    }

    // ---- Told: the notifications, under the ten-minute limit ---------------------------------

    [Fact]
    public void TheRuleAppearing_Changing_AndGoing_AreEachTold()
    {
        VpnNotificationTracker tracker = new();
        Assert.Empty(Track(tracker, StartTime, [SecuredEthernet]));

        ProtectionNotification appeared = Assert.Single(Track(tracker, StartTime.AddMinutes(1), [SecuredEthernet], RuleForEveryName(null, "127.0.0.1")));
        Assert.Equal(ProtectionNotificationKind.RuleForEveryNameSet, appeared.Kind);
        Assert.Equal("DNS via Rule", appeared.Title);
        Assert.Equal("A rule on this PC now sends every lookup to a program on this PC (127.0.0.1) first. DNS Guardian did not set it.", appeared.Message);

        ProtectionNotification changed = Assert.Single(Track(tracker, StartTime.AddMinutes(2), [SecuredEthernet], RuleForEveryName(null, "203.0.113.53")));
        Assert.Equal("DNS via Rule", changed.Title);
        Assert.Equal("The rule for every name now sends lookups to 203.0.113.53.", changed.Message);

        // The third within ten minutes is held back, and said when the ten minutes are over.
        Assert.Empty(Track(tracker, StartTime.AddMinutes(3), [SecuredEthernet]));
        Assert.Equal(StartTime.AddMinutes(11), tracker.HeldBackUntilUtc);
        ProtectionNotification gone = Assert.Single(Track(tracker, StartTime.AddMinutes(11).AddSeconds(1), [SecuredEthernet]));
        Assert.Equal(ProtectionNotificationKind.RuleForEveryNameGone, gone.Kind);
        Assert.Equal("DNS Secured", gone.Title);
        Assert.Equal("The rule that sent every lookup to 203.0.113.53 is gone. Quad9 on Ethernet 2 comes first again.", gone.Message);
    }

    [Fact]
    public void WhenTheRuleGoes_AndTheConnectionsAreNotSecured_TheTitleIsThatState()
    {
        VpnNotificationTracker tracker = new();
        Track(tracker, StartTime, [EthernetOnRouter], RuleForEveryName(null, "127.0.0.1"));

        ProtectionNotification gone = Assert.Single(Track(tracker, StartTime.AddMinutes(1), [EthernetOnRouter]));

        Assert.Equal("DNS Not Secured", gone.Title);
        Assert.Equal("The rule that sent every lookup to a program on this PC (127.0.0.1) is gone. Your router on Ethernet 2 comes first again.", gone.Message);
    }

    [Fact]
    public void ARuleFoundAtTheStartOfTheApp_AndOneThatStaysAsItIs_AreNotTold()
    {
        VpnNotificationTracker tracker = new();
        NameResolutionRule rule = RuleForEveryName(null, "127.0.0.1");

        Assert.Empty(Track(tracker, StartTime, [SecuredEthernet], rule));
        Assert.Empty(Track(tracker, StartTime.AddMinutes(1), [SecuredEthernet], rule));
    }

    // ---- Recorded: the history ------------------------------------------------------------------

    [Fact]
    public void TheRuleAppearing_Changing_AndGoing_AreEachARowInTheHistory_WithOriginUnknown()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Assert.Empty(Watch(ref state, StartTime, [SecuredEthernet]).NewChanges);

        DnsConfigurationChangeEvent appeared = Assert.Single(Watch(ref state, StartTime.AddMinutes(1), [SecuredEthernet], RuleForEveryName(null, "127.0.0.1")).NewChanges);
        DnsConfigurationChangeEvent changed = Assert.Single(Watch(ref state, StartTime.AddMinutes(2), [SecuredEthernet], RuleForEveryName(null, "203.0.113.53")).NewChanges);
        DnsConfigurationChangeEvent gone = Assert.Single(Watch(ref state, StartTime.AddMinutes(3), [SecuredEthernet]).NewChanges);

        Assert.Equal("A rule on this PC now sends every lookup to a program on this PC (127.0.0.1) first. DNS Guardian did not set it.", appeared.RuleNote);
        Assert.Equal("The rule for every name now sends lookups to 203.0.113.53.", changed.RuleNote);
        Assert.Equal("The rule that sent every lookup to 203.0.113.53 is gone.", gone.RuleNote);
        Assert.All((DnsConfigurationChangeEvent[])[appeared, changed, gone], change => Assert.Equal(DnsChangeAttribution.Unknown, change.Attribution));
        Assert.Equal(3, state.RecentChanges.Count);

        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(appeared, DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Equal(appeared.RuleNote, row.Headline);
        Assert.Equal("Rule for every name · how it changed is not known", row.ConnectionAndOrigin);

        // Opened, the row says that the program is not known, as for any change made
        // outside the app (missing in build 0.1.1127.0).
        Assert.Equal(DnsConfigurationChangeDescriber.WhichProgramIsNotKnown, row.WhichProgram);
        Assert.Equal("127.0.0.1", row.AddressesAfter);
        Assert.True(row.IsMarkNeutral);
    }

    [Fact]
    public void ARuleSetWhileDnsGuardianWasNotRunning_IsRecordedAtTheNextStart_ButNotOnAPcSeenForTheFirstTime()
    {
        // What is remembered is kept between runs, so the same state stands for a restart.
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, StartTime, [SecuredEthernet]);
        Assert.Single(Watch(ref state, StartTime.AddHours(5), [SecuredEthernet], RuleForEveryName(null, "127.0.0.1")).NewChanges);

        // The first comparison ever, also after an upgrade from a build that kept nothing
        // about rules, records nothing: there is nothing to compare with.
        DnsMonitoringState firstEver = DnsMonitoringState.Empty;
        Assert.Empty(Watch(ref firstEver, StartTime, [SecuredEthernet], RuleForEveryName(null, "127.0.0.1")).NewChanges);
        Assert.Empty(Watch(ref firstEver, StartTime.AddMinutes(1), [SecuredEthernet], RuleForEveryName(null, "127.0.0.1")).NewChanges);
    }

    [Fact]
    public void ARowAboutTheRule_NeverNamesAConnectionAsTheCauseOfAChangeOfState()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Watch(ref state, StartTime, [SecuredEthernet]);

        DnsMonitoringStep step = Watch(ref state, StartTime.AddMinutes(1), [EthernetOnRouter], RuleForEveryName(null, "127.0.0.1"));

        Assert.Equal("The DNS settings of Ethernet 2 were switched to automatic on this PC, outside DNS Guardian. DNS was secured before.", step.Notification?.Message);
        Assert.Equal(2, step.NewChanges.Count);
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, params NameResolutionRule[] rules)
    {
        return Observe(adapters, WindowsConnectivityLevel.InternetAccess, rules);
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, WindowsConnectivityLevel connectivityLevel, params NameResolutionRule[] rules)
    {
        return ObserveAt(StartTime, adapters, connectivityLevel, rules);
    }

    private static DnsObservation ObserveAt(DateTimeOffset observedAt, NetworkAdapterDnsConfiguration[] adapters, WindowsConnectivityLevel connectivityLevel, NameResolutionRule[] rules)
    {
        return new DnsObservation(
            observedAt,
            ObservationTrigger.DnsConfigurationChangeSignal,
            new WindowsConnectivityState(connectivityLevel, observedAt),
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

    private static IReadOnlyList<ProtectionNotification> Track(VpnNotificationTracker tracker, DateTimeOffset observedAt, NetworkAdapterDnsConfiguration[] adapters, params NameResolutionRule[] rules)
    {
        DnsObservation observation = ObserveAt(observedAt, adapters, WindowsConnectivityLevel.InternetAccess, rules);
        DnsProtectionEvaluation evaluation = Evaluate(observation);
        return tracker.Advance([], HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false), observation, evaluation, isStateAlreadyAnnounced: false);
    }

    private static DnsMonitoringStep Watch(ref DnsMonitoringState state, DateTimeOffset observedAt, NetworkAdapterDnsConfiguration[] adapters, params NameResolutionRule[] rules)
    {
        DnsObservation observation = ObserveAt(observedAt, adapters, WindowsConnectivityLevel.InternetAccess, rules);
        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, Evaluate(observation), wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);
        state = step.NewState;
        return step;
    }
}
