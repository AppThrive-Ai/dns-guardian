using System.Globalization;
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
/// History's row for name-resolution rules for particular names that lead to no VPN
/// (owner, 2026-12-11). The rules these tests protect: a rule's appearing and its going
/// are each recorded, with all of its names and its DNS servers; nothing but a row
/// follows, no notification and no other state; who made the rule is never said; and
/// the names of a rule that leads to a VPN or virtual network are never kept.
/// </summary>
public sealed class RulesForSomeNamesHistoryTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 11, 14, 0, 0, TimeSpan.Zero);

    private static readonly NetworkAdapterDnsConfiguration Ethernet = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("192.168.10.1")]) with { Ipv4InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration Tailscale =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale");

    /// <summary>The rule Windows 11 was seen to make for one of Windows Update's hosts.</summary>
    private static readonly NameResolutionRule RuleUnderWindowsOwnLabel =
        new(["fe3cr.delivery.mp.microsoft.com"], [IPAddress.Parse("162.159.36.2")], Ethernet.AdapterId)
        {
            IsStoredUnderWindowsOwnLabel = true,
        };

    private static readonly NameResolutionRule RuleSetByPolicy =
        new([".corp.example", ".lab.example"], [IPAddress.Parse("10.0.0.53"), IPAddress.Parse("10.0.0.54")], Ethernet.AdapterId)
        {
            IsSetByPolicy = true,
        };

    [Fact]
    public void WhenARuleAppears_HistoryGetsARow_WithItsNameAndItsServer()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);

        DnsMonitoringStep step = Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel]);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges);
        Assert.Equal("A rule on this PC now sends lookups of fe3cr.delivery.mp.microsoft.com to 162.159.36.2. DNS Guardian did not set it.", entry.RuleNote);
        Assert.Equal(DnsChangeAttribution.Unknown, entry.Attribution);
        RecordedNameResolutionRule recorded = Assert.Single(entry.RulesThatAppeared);
        Assert.Equal(["fe3cr.delivery.mp.microsoft.com"], recorded.Names);
        Assert.Equal(["162.159.36.2"], recorded.DnsServers);
        Assert.Empty(entry.RulesThatAreGone);

        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Equal(entry.RuleNote, row.Headline);
        Assert.Equal("Name-resolution rules · how it changed is not known", row.ConnectionAndOrigin);
        Assert.True(row.IsMarkNeutral);
        Assert.Equal(DnsConfigurationChangeDescriber.WhichProgramIsNotKnown, row.WhichProgram);
        Assert.Equal(
            new RuleInChangeListRow(
                "Appeared",
                "fe3cr.delivery.mp.microsoft.com",
                "162.159.36.2",
                "Set on this PC under a name Windows gives rules it makes for its own use (DNS_RESILIENCY)"),
            Assert.Single(row.Rules));

        // The label is no proof: the row says what the rule is named, never who made it.
        Assert.DoesNotContain("Windows made", row.SpokenSentence + row.Headline, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            "A rule on this PC now sends lookups of fe3cr.delivery.mp.microsoft.com to 162.159.36.2. DNS Guardian did not set it., Name-resolution rules, how it changed is not known. The opened row lists each rule's names and DNS servers.",
            row.SpokenSentence);
    }

    [Fact]
    public void WhenTheRuleGoes_HistoryGetsARow_ThatSaysWhatItWas()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel]);

        DnsMonitoringStep step = Advance(ref state, [Ethernet], rules: []);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges);
        Assert.Equal("The rule that sent lookups of fe3cr.delivery.mp.microsoft.com to 162.159.36.2 is gone.", entry.RuleNote);
        Assert.Empty(entry.RulesThatAppeared);
        RuleInChangeListRow rule = Assert.Single(DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false).Rules);
        Assert.Equal("Gone", rule.Label);
        Assert.Equal("fe3cr.delivery.mp.microsoft.com", rule.Names);
        Assert.Equal("162.159.36.2", rule.DnsServers);
        Assert.Empty(state.LastRulesForSomeNames);
    }

    [Fact]
    public void ARuleThatWentWhileTheAppWasNotRunning_IsRecordedAtTheNextStart_AndSaysSo()
    {
        // Windows' own rule was seen to be gone after a restart.
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel]);

        DnsMonitoringStep step = Advance(ref state, [Ethernet], rules: [], ObservationTrigger.Startup);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges);
        Assert.Equal(
            "Name-resolution rules · how it changed is not known, while DNS Guardian was not running",
            DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false).ConnectionAndOrigin);
    }

    [Fact]
    public void WhatIsFoundAtTheFirstComparison_AndWhileNothingChanges_IsNotRecorded()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;

        // The rules found first are where the history starts.
        Assert.Empty(Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel, RuleSetByPolicy]).NewChanges);
        Assert.True(state.HasLookedForRulesForSomeNames);
        Assert.False(Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel, RuleSetByPolicy]).ShouldSave);

        // The same rules in another order are the same rules.
        DnsMonitoringStep sameRulesInAnotherOrder = Advance(ref state, [Ethernet], [RuleSetByPolicy, RuleUnderWindowsOwnLabel]);
        Assert.Empty(sameRulesInAnotherOrder.NewChanges);
        Assert.False(sameRulesInAnotherOrder.ShouldSave);
    }

    [Fact]
    public void AStateFromBeforeRulesWereKept_RecordsNothingForTheRulesAlreadyThere()
    {
        // As after an update from a build that did not keep rules: seen before, but
        // never compared for rules.
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);
        state = state with { HasLookedForRulesForSomeNames = false, LastRulesForSomeNames = [] };

        DnsMonitoringStep step = Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel]);

        Assert.Empty(step.NewChanges);
        Assert.True(step.ShouldSave);
        Assert.Single(state.LastRulesForSomeNames);
    }

    [Fact]
    public void SeveralRulesAtOnce_AreOneRow_ThatListsEachWithAllOfItsNames()
    {
        string[] twelveNames = Enumerable.Range(1, 12).Select(nameNumber => $".name{nameNumber}.example").ToArray();
        NameResolutionRule ruleWithTwelveNames = new(twelveNames, [IPAddress.Parse("127.0.0.1")], AdapterIdThatReachesItsServers: null);
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel]);

        DnsMonitoringStep step = Advance(ref state, [Ethernet], [RuleSetByPolicy, ruleWithTwelveNames]);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges);
        Assert.Equal("2 rules for particular names appeared on this PC and 1 is gone. DNS Guardian did not set them.", entry.RuleNote);
        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Equal(3, row.Rules.Count);
        Assert.Equal(["Appeared", "Appeared", "Gone"], row.Rules.Select(rule => rule.Label));

        RuleInChangeListRow policyRule = Assert.Single(row.Rules, rule => rule.WhereItIsSet == "Set by policy");
        Assert.Equal("corp.example, lab.example", policyRule.Names);
        Assert.Equal("10.0.0.53, 10.0.0.54", policyRule.DnsServers);

        // Every one of the twelve names, not the first few.
        RuleInChangeListRow localRule = Assert.Single(row.Rules, rule => rule.WhereItIsSet == "Set on this PC");
        Assert.Equal(string.Join(", ", twelveNames.Select(name => name.TrimStart('.'))), localRule.Names);
        Assert.Equal("127.0.0.1", localRule.DnsServers);
    }

    [Theory]
    [InlineData(2, 0, "2 rules for particular names appeared on this PC. DNS Guardian did not set them.")]
    [InlineData(0, 3, "3 rules for particular names are gone.")]
    [InlineData(1, 1, "1 rule for particular names appeared on this PC and 1 is gone. DNS Guardian did not set them.")]
    [InlineData(1, 2, "1 rule for particular names appeared on this PC and 2 are gone. DNS Guardian did not set them.")]
    public void TheRowOfSeveralRules_SaysHowMany(int appearedCount, int goneCount, string expected)
    {
        RecordedNameResolutionRule rule = new([".example.test"], ["203.0.113.53"], IsSetByPolicy: false, IsStoredUnderWindowsOwnLabel: false);

        string note = DnsConfigurationChangeEvent.DescribeRulesForSomeNames(
            Enumerable.Repeat(rule, appearedCount).ToList(),
            Enumerable.Repeat(rule, goneCount).ToList());

        Assert.Equal(expected, note);
        Assert.True(note.Length <= DnsConfigurationChangeEvent.MaximumRuleNoteLength);
    }

    [Fact]
    public void TheSentenceOfOneRule_NamesTheFirstFew_AndStaysWithinWhatIsKept()
    {
        RecordedNameResolutionRule ruleWithManyLongNames = new(
            Enumerable.Range(0, 40).Select(nameNumber => "." + new string((char)('a' + (nameNumber % 26)), RecordedNameResolutionRule.MaximumNameLength - 1)).ToList(),
            Enumerable.Range(1, RecordedNameResolutionRule.MaximumServerCount).Select(serverNumber => $"2001:db8:aaaa:bbbb:cccc:dddd:eeee:{serverNumber:x4}").ToList(),
            IsSetByPolicy: false,
            IsStoredUnderWindowsOwnLabel: false)
        {
            NumberOfNamesNotKept = 1960,
        };

        string appeared = DnsConfigurationChangeEvent.DescribeRulesForSomeNames([ruleWithManyLongNames], []);

        Assert.True(appeared.Length <= DnsConfigurationChangeEvent.MaximumRuleNoteLength, appeared);
        Assert.Contains(" and 1997 more to 2001:db8:aaaa:bbbb:cccc:dddd:eeee:1 and 15 more. ", appeared, StringComparison.Ordinal);

        RecordedNameResolutionRule ruleWithTwoNames = new([".a.example", "b.example"], ["127.0.0.1"], IsSetByPolicy: false, IsStoredUnderWindowsOwnLabel: false);
        Assert.Equal(
            "The rule that sent lookups of a.example and b.example to a program on this PC (127.0.0.1) is gone.",
            DnsConfigurationChangeEvent.DescribeRulesForSomeNames([], [ruleWithTwoNames]));
    }

    [Fact]
    public void ARuleThatLeadsToAVpn_IsNotRecordedHere_AndItsNamesAreNotKept()
    {
        NameResolutionRule ruleOfTheVpn = new([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId);
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);

        DnsMonitoringStep step = Advance(ref state, [Ethernet, Tailscale], [ruleOfTheVpn]);

        // The VPN's own row, with a count; no row about rules.
        Assert.DoesNotContain(step.NewChanges, change => change.IsAboutRulesForSomeNames);
        Assert.Contains(step.NewChanges, change => change.NumberOfNamesAskedFor == 1);
        RememberedNameResolutionRule remembered = Assert.Single(state.LastRulesForSomeNames);
        Assert.Null(remembered.Content);
        Assert.Equal(RememberedNameResolutionRule.ContentKeyLength, remembered.ContentKey.Length);
        Assert.DoesNotContain("ts.net", remembered.ContentKey, StringComparison.OrdinalIgnoreCase);

        // Gone with the VPN: again no row about rules.
        Assert.DoesNotContain(Advance(ref state, [Ethernet], rules: []).NewChanges, change => change.IsAboutRulesForSomeNames);
    }

    [Fact]
    public void ARuleAVpnLeavesBehind_DidNotAppear_AndItsGoingIsRecorded()
    {
        // A rule set by policy for an organization's names: reached through the VPN
        // while it is connected, and through the person's own connection when not.
        NameResolutionRule throughTheVpn = RuleSetByPolicy with { AdapterIdThatReachesItsServers = Tailscale.AdapterId };
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet, Tailscale], [throughTheVpn]);

        // The VPN disconnects and the rule stays: it is not new, so nothing says it appeared.
        DnsMonitoringStep afterDisconnect = Advance(ref state, [Ethernet], [RuleSetByPolicy]);
        Assert.DoesNotContain(afterDisconnect.NewChanges, change => change.IsAboutRulesForSomeNames);
        Assert.True(afterDisconnect.ShouldSave);

        // The VPN connects again: the rule is still there, so nothing says it is gone.
        Assert.DoesNotContain(Advance(ref state, [Ethernet, Tailscale], [throughTheVpn]).NewChanges, change => change.IsAboutRulesForSomeNames);
        Assert.Null(Assert.Single(state.LastRulesForSomeNames).Content);

        // Removed while the VPN is not connected: that is recorded.
        Advance(ref state, [Ethernet], [RuleSetByPolicy]);
        DnsConfigurationChangeEvent gone = Assert.Single(Advance(ref state, [Ethernet], rules: []).NewChanges, change => change.IsAboutRulesForSomeNames);
        Assert.Equal("The rule that sent lookups of corp.example and lab.example to 10.0.0.53 and 1 more is gone.", gone.RuleNote);
    }

    [Fact]
    public void TheRuleForEveryName_HasItsOwnRow_AndIsNotRecordedHere()
    {
        NameResolutionRule ruleForEveryName = new(["."], [IPAddress.Parse("127.0.0.1")], AdapterIdThatReachesItsServers: null);
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);

        DnsMonitoringStep step = Advance(ref state, [Ethernet], [ruleForEveryName]);

        Assert.DoesNotContain(step.NewChanges, change => change.IsAboutRulesForSomeNames);
        Assert.Empty(state.LastRulesForSomeNames);
    }

    [Fact]
    public void TheRow_RaisesNoNotification_AndLeavesTheStateAsItIs()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);
        DnsObservation observation = Observe([Ethernet], [RuleUnderWindowsOwnLabel], ObservationTrigger.DnsConfigurationChangeSignal);
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);

        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, evaluation, wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);

        Assert.Single(step.NewChanges);
        Assert.Null(step.Notification);
        Assert.Equal(state.LastStateWithInternet, step.NewState.LastStateWithInternet);
        Assert.Empty(VpnConnectedNotificationPolicy.Decide(
            step.NewChanges,
            HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false),
            observation,
            evaluation,
            new VpnLookupRoles(null, null, null, new HashSet<Guid>())));
    }

    [Fact]
    public void HomesLastChangeLine_SaysItOfTheRules()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);
        DnsMonitoringStep step = Advance(ref state, [Ethernet], [RuleUnderWindowsOwnLabel]);

        CultureInfo culture = CultureInfo.GetCultureInfo("en-US");

        string line = HomeDescriber.DescribeLastChangeOnHome(step.NewChanges[^1], ObservationTime.AddMinutes(5), culture);

        Assert.Equal($"Last change today {ObservationTime.ToString("t", culture)}, Name-resolution rules, how it changed is not known", line);
    }

    [Fact]
    public void ARuleWithMoreNamesThanAreKept_KeepsTheFirst_AndSaysHowManyAreNotKept()
    {
        string[] names = Enumerable.Range(0, RememberedNameResolutionRule.MaximumNamesKept + 500).Select(nameNumber => $".name{nameNumber}.example").ToArray();
        NameResolutionRule ruleWithVeryManyNames = new(names, [IPAddress.Parse("203.0.113.53")], Ethernet.AdapterId);
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);

        // A second rule in the same reading: the bound is on the reading, not on a rule.
        DnsMonitoringStep step = Advance(ref state, [Ethernet], [ruleWithVeryManyNames, RuleUnderWindowsOwnLabel]);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges);
        Assert.Equal(RememberedNameResolutionRule.MaximumNamesKept, entry.NumberOfNamesKept);
        Assert.Equal(names.Length + 1, entry.RulesThatAppeared.Sum(rule => rule.Names.Count + rule.NumberOfNamesNotKept));
        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Contains(row.Rules, rule => rule.Names.EndsWith(" more names that were not kept", StringComparison.Ordinal) || rule.Names == "1 more name that was not kept");
    }

    [Fact]
    public void WhenTheHistoryWouldKeepMoreNamesThanItsBound_TheOldestEntriesGoFirst()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);
        int numberOfReadings = (DnsMonitoringState.MaximumNamesKeptInHistory / RememberedNameResolutionRule.MaximumNamesKept) + 2;
        for (int readingNumber = 0; readingNumber < numberOfReadings; readingNumber++)
        {
            // Each reading replaces the rule by another with as many names as are kept:
            // one entry holds the names of the one that appeared and of the one gone.
            string[] names = Enumerable.Range(0, RememberedNameResolutionRule.MaximumNamesKept).Select(nameNumber => $".name{nameNumber}.reading{readingNumber}.example").ToArray();
            Advance(ref state, [Ethernet], [new NameResolutionRule(names, [IPAddress.Parse("203.0.113.53")], Ethernet.AdapterId)]);
        }

        Assert.True(state.RecentChanges.Sum(change => change.NumberOfNamesKept) <= DnsMonitoringState.MaximumNamesKeptInHistory);
        Assert.Contains($".name0.reading{numberOfReadings - 1}.example", state.RecentChanges[^1].RulesThatAppeared[0].Names);
        Assert.DoesNotContain(state.RecentChanges, change => change.RulesThatAppeared.Any(rule => rule.Names.Contains(".name0.reading0.example")));
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, NameResolutionRule[] rules, ObservationTrigger trigger)
    {
        return new DnsObservation(
            ObservationTime,
            trigger,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules,
        };
    }

    private static DnsMonitoringStep Advance(
        ref DnsMonitoringState state,
        NetworkAdapterDnsConfiguration[] adapters,
        NameResolutionRule[] rules,
        ObservationTrigger trigger = ObservationTrigger.DnsConfigurationChangeSignal)
    {
        DnsObservation observation = Observe(adapters, rules, trigger);
        DnsMonitoringStep step = DnsProtectionWatch.Advance(
            state,
            observation,
            DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn),
            wasChangeMadeByDnsGuardian: false,
            isResultOfUsersOwnChange: false);
        state = step.NewState;
        return step;
    }
}
