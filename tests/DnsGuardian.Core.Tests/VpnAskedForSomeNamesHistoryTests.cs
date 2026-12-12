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
/// History's row for a VPN or virtual network that starts or stops being asked for some
/// names by name-resolution rules (owner, 2026-12-10). The rules these tests protect:
/// the row holds how many names and never a name; no DNS server is kept for it; and no
/// notification is raised.
/// </summary>
public sealed class VpnAskedForSomeNamesHistoryTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 10, 14, 0, 0, TimeSpan.Zero);

    private static readonly NetworkAdapterDnsConfiguration Ethernet = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("192.168.10.1")]) with { Ipv4InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration Tailscale =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale");

    private static readonly NameResolutionRule[] RulesForThreeNames =
    [
        new NameResolutionRule([".ts.net", ".example-tailnet.ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId),
        new NameResolutionRule([".100.100.in-addr.arpa"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId),
    ];

    [Fact]
    public void WhenAVpnStartsToBeAskedForSomeNames_HistoryGetsARow_WithTheNumberOfNames_AndNoName()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);

        DnsMonitoringStep step = Advance(ref state, [Ethernet, Tailscale], RulesForThreeNames);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges, change => change.RuleNote is not null);
        Assert.Equal("\"Tailscale\" is now asked for 3 names by name-resolution rules.", entry.RuleNote);
        Assert.Equal(3, entry.NumberOfNamesAskedFor);
        Assert.Equal(Tailscale.AdapterId, entry.NewConfiguration.AdapterId);
        Assert.False(entry.NewConfiguration.HasDnsServers);
        Assert.Null(entry.PreviousConfiguration);

        DnsChangeListRow row = DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false);
        Assert.Equal("\"Tailscale\" is now asked for 3 names by name-resolution rules.", row.Headline);
        Assert.Equal("Tailscale · how it changed is not known", row.ConnectionAndOrigin);
        Assert.Equal("3 names", row.AddressesAfter);
        Assert.Equal(DnsConfigurationChangeDescriber.WhichProgramIsNotKnown, row.WhichProgram);
        Assert.True(row.IsMarkNeutral);

        // Each sentence ends once: build 0.1.1147.0 said "rules., Tailscale" and ended with two full stops.
        Assert.Equal(
            "\"Tailscale\" is now asked for 3 names by name-resolution rules. Tailscale, how it changed is not known. To 3 names, Sent to it by name-resolution rules. Which names is shown on Details, not kept here.",
            row.SpokenSentence);

        // Never a name, in what is kept or in what is shown or spoken.
        foreach (string text in (string[])[entry.RuleNote!, row.Headline!, row.AddressesAfter, row.SettingsAfter, row.SpokenSentence])
        {
            Assert.DoesNotContain("ts.net", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("in-addr", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("100.100.100.100", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WhenItStops_HistoryGetsARow_AndNothingIsRaised()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet, Tailscale], RulesForThreeNames);

        DnsMonitoringStep step = Advance(ref state, [Ethernet], rules: []);

        DnsConfigurationChangeEvent entry = Assert.Single(step.NewChanges, change => change.RuleNote is not null);
        Assert.Equal("\"Tailscale\" is no longer asked for some names by name-resolution rules.", entry.RuleNote);
        Assert.Equal(0, entry.NumberOfNamesAskedFor);
        Assert.Equal("No names", DnsConfigurationChangeDescriber.DescribeForList(entry, DnsProvider.BuiltIn, isOrganizationLikely: false).AddressesAfter);
        Assert.Null(step.Notification);
    }

    [Fact]
    public void WhatIsFoundAtTheFirstComparison_AndWhileNothingChanges_IsNotRecorded()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;

        // The first observation has nothing to compare with.
        Assert.DoesNotContain(Advance(ref state, [Ethernet, Tailscale], RulesForThreeNames).NewChanges, change => change.RuleNote is not null);
        Assert.DoesNotContain(Advance(ref state, [Ethernet, Tailscale], RulesForThreeNames).NewChanges, change => change.RuleNote is not null);

        // A different number of names while it stays asked is not a start or a stop.
        NameResolutionRule[] oneNameMore = [.. RulesForThreeNames, new NameResolutionRule([".other.example"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)];
        Assert.DoesNotContain(Advance(ref state, [Ethernet, Tailscale], oneNameMore).NewChanges, change => change.RuleNote is not null);
    }

    [Fact]
    public void TheRow_RaisesNoNotificationAboutAVpn()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet], rules: []);
        DnsObservation observation = Observe([Ethernet, Tailscale], RulesForThreeNames);
        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
        DnsMonitoringStep step = DnsProtectionWatch.Advance(state, observation, evaluation, wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);

        Assert.Null(step.Notification);
        Assert.Empty(VpnConnectedNotificationPolicy.Decide(
            step.NewChanges,
            HomeDescriber.Describe(observation, evaluation, isOrganizationLikely: false),
            observation,
            evaluation,
            new VpnLookupRoles(null, null, null, new HashSet<Guid>())));
    }

    [Fact]
    public void WhatIsRememberedBetweenObservations_HoldsNoName()
    {
        DnsMonitoringState state = DnsMonitoringState.Empty;
        Advance(ref state, [Ethernet, Tailscale], RulesForThreeNames);

        VpnAskedForSomeNames remembered = Assert.Single(state.LastVpnsAskedForSomeNames);
        Assert.Equal(new VpnAskedForSomeNames(Tailscale.AdapterId, "Tailscale", 3), remembered);
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, NameResolutionRule[] rules)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.DnsConfigurationChangeSignal,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules,
        };
    }

    private static DnsMonitoringStep Advance(ref DnsMonitoringState state, NetworkAdapterDnsConfiguration[] adapters, NameResolutionRule[] rules)
    {
        DnsObservation observation = Observe(adapters, rules);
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
