using System.Net;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Monitoring;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect (PRD sections 14A and 34): the user is notified only when
/// protection materially changes; an unchanged state is never announced again; and losing
/// the Internet connection is never presented as a security event.
/// </summary>
public sealed class ProtectionNotificationPolicyTests
{
    // The Windows notification area shows at most this much of a title and a message.
    private const int LongestTitleWindowsShows = 63;
    private const int LongestMessageWindowsShows = 255;

    private static readonly string[] NoAdaptersChanged = [];

    private static DnsProtectionEvaluation CreateEvaluation(DnsProtectionState state, params string[] providerNames)
    {
        return new DnsProtectionEvaluation(state, providerNames, [], [], MonitoringTestData.StartTime);
    }

    private static ProtectionNotification? DecideForTransition(DnsProtectionState? before, DnsProtectionState after)
    {
        return ProtectionNotificationPolicy.Decide(before, "Quad9||", "Quad9", CreateEvaluation(after, "Quad9"), NoAdaptersChanged, haveDnsServersChanged: false);
    }

    [Theory]
    [InlineData(DnsProtectionState.DnsSecured, DnsProtectionState.DnsNotSecured, ProtectionNotificationKind.DnsNoLongerSecured)]
    [InlineData(DnsProtectionState.DnsPartlySecured, DnsProtectionState.DnsNotSecured, ProtectionNotificationKind.DnsNoLongerSecured)]
    [InlineData(DnsProtectionState.DnsSecured, DnsProtectionState.DnsPartlySecured, ProtectionNotificationKind.ProtectionReduced)]
    [InlineData(DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsSecured, ProtectionNotificationKind.ProtectionImproved)]
    [InlineData(DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsPartlySecured, ProtectionNotificationKind.ProtectionImproved)]
    [InlineData(DnsProtectionState.DnsPartlySecured, DnsProtectionState.DnsSecured, ProtectionNotificationKind.ProtectionImproved)]
    public void AMaterialChangeOfState_IsAnnounced(DnsProtectionState before, DnsProtectionState after, ProtectionNotificationKind expectedKind)
    {
        ProtectionNotification? notification = DecideForTransition(before, after);

        Assert.NotNull(notification);
        Assert.Equal(expectedKind, notification.Kind);
        Assert.Equal(DnsProtectionDescriber.DescribeState(after), notification.Title);
    }

    [Theory]
    [InlineData(DnsProtectionState.DnsSecured)]
    [InlineData(DnsProtectionState.DnsPartlySecured)]
    [InlineData(DnsProtectionState.DnsNotSecured)]
    public void AnUnchangedState_IsNotAnnounced(DnsProtectionState state)
    {
        Assert.Null(DecideForTransition(state, state));
    }

    [Theory]
    [InlineData(DnsProtectionState.DnsSecured)]
    [InlineData(DnsProtectionState.DnsPartlySecured)]
    [InlineData(DnsProtectionState.DnsNotSecured)]
    [InlineData(null)]
    public void LosingInternetAccess_IsNeverAnnounced(DnsProtectionState? before)
    {
        Assert.Null(DecideForTransition(before, DnsProtectionState.NoInternet));
    }

    [Theory]
    [InlineData(DnsProtectionState.DnsSecured)]
    [InlineData(DnsProtectionState.DnsPartlySecured)]
    [InlineData(DnsProtectionState.DnsNotSecured)]
    public void TheFirstEvaluationEver_IsNotAnnounced(DnsProtectionState firstState)
    {
        // A state seen for the first time is not a change of state.
        Assert.Null(DecideForTransition(null, firstState));
    }

    [Fact]
    public void WhenDnsIsNoLongerSecured_TheMessageNamesTheConnectionThatChanged_AndOffersToOpenTheApp()
    {
        ProtectionNotification? notification = ProtectionNotificationPolicy.Decide(
            DnsProtectionState.DnsSecured, "Quad9||", "Quad9", CreateEvaluation(DnsProtectionState.DnsNotSecured), ["Wi-Fi"], haveDnsServersChanged: true);

        Assert.NotNull(notification);
        Assert.Contains("The DNS settings of Wi-Fi changed.", notification.Message, StringComparison.Ordinal);
        Assert.Contains("open DNS Guardian", notification.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenPartlySecuredDnsStopsBeingSecured_TheMessageDoesNotSayItWasSecured()
    {
        ProtectionNotification? notification = DecideForTransition(DnsProtectionState.DnsPartlySecured, DnsProtectionState.DnsNotSecured);

        Assert.NotNull(notification);
        Assert.Contains("DNS was partly secured before and is not secured now.", notification.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WhenDnsBecomesSecured_TheMessageNamesTheProvider()
    {
        ProtectionNotification? notification = DecideForTransition(DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsSecured);

        Assert.NotNull(notification);
        Assert.Contains("Quad9", notification.Message, StringComparison.Ordinal);
    }

    // ---- A different provider while the state stays the same -----------------------------

    [Fact]
    public void ADifferentProviderOnDifferentServers_IsAnnounced_EvenThoughTheStateIsTheSame()
    {
        ProtectionNotification? notification = ProtectionNotificationPolicy.Decide(
            DnsProtectionState.DnsSecured, "Quad9||", "Quad9", CreateEvaluation(DnsProtectionState.DnsSecured, "Another provider"), [], haveDnsServersChanged: true);

        Assert.NotNull(notification);
        Assert.Equal(ProtectionNotificationKind.DnsProviderChanged, notification.Kind);
        Assert.Contains("Another provider", notification.Message, StringComparison.Ordinal);
        Assert.Contains("Before, it was Quad9.", notification.Message, StringComparison.Ordinal);

        // Who made a change is only ever known for DNS Guardian's own completed changes,
        // so the message says nothing about it.
        Assert.DoesNotContain("did not make", notification.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADifferentProviderName_WithoutAnyChangeOfDnsSettings_IsNotAnnounced()
    {
        // This is what happens when the user adds a provider to the list: servers that
        // were shown by address now have a name. Nothing changed in Windows.
        ProtectionNotification? notification = ProtectionNotificationPolicy.Decide(
            DnsProtectionState.DnsSecured,
            "||203.0.113.5",
            "a provider DNS Guardian does not recognize (203.0.113.5)",
            CreateEvaluation(DnsProtectionState.DnsSecured, "My provider"),
            NoAdaptersChanged,
            haveDnsServersChanged: false);

        Assert.Null(notification);
    }

    [Fact]
    public void TheSameProviderAfterAChangeOfDnsSettings_IsNotAnnounced()
    {
        ProtectionNotification? notification = ProtectionNotificationPolicy.Decide(
            DnsProtectionState.DnsSecured, "Quad9||", "Quad9", CreateEvaluation(DnsProtectionState.DnsSecured, "Quad9"), ["Ethernet"], haveDnsServersChanged: true);

        Assert.Null(notification);
    }

    [Fact]
    public void WhileDnsIsNotSecured_ADifferentNetworksServers_AreNotAnnounced()
    {
        // Roaming between networks that all supply unencrypted DNS must stay quiet.
        ProtectionNotification? notification = ProtectionNotificationPolicy.Decide(
            DnsProtectionState.DnsNotSecured, null, null, CreateEvaluation(DnsProtectionState.DnsNotSecured), ["Wi-Fi"], haveDnsServersChanged: true);

        Assert.Null(notification);
    }

    [Fact]
    public void TheProviderKey_DoesNotDependOnTheOrderProvidersAreListedIn()
    {
        DnsProtectionEvaluation oneOrder = new(
            DnsProtectionState.DnsSecured, ["Quad9", "Another"], [IPAddress.Parse("203.0.113.5"), IPAddress.Parse("198.51.100.7")], [], MonitoringTestData.StartTime);
        DnsProtectionEvaluation otherOrder = new(
            DnsProtectionState.DnsSecured, ["Another", "Quad9"], [IPAddress.Parse("198.51.100.7"), IPAddress.Parse("203.0.113.5")], [], MonitoringTestData.StartTime);

        Assert.Equal(ProtectionNotificationPolicy.ComposeProviderKey(oneOrder), ProtectionNotificationPolicy.ComposeProviderKey(otherOrder));
    }

    [Fact]
    public void AProviderNameAndAnUnrecognizedServer_NeverGiveTheSameKey()
    {
        DnsProtectionEvaluation named = new(DnsProtectionState.DnsSecured, ["203.0.113.5"], [], [], MonitoringTestData.StartTime);
        DnsProtectionEvaluation unrecognized = new(DnsProtectionState.DnsSecured, [], [IPAddress.Parse("203.0.113.5")], [], MonitoringTestData.StartTime);

        Assert.NotEqual(ProtectionNotificationPolicy.ComposeProviderKey(named), ProtectionNotificationPolicy.ComposeProviderKey(unrecognized));
    }

    [Theory]
    [InlineData(DnsProtectionState.DnsSecured, DnsProtectionState.DnsNotSecured)]
    [InlineData(DnsProtectionState.DnsSecured, DnsProtectionState.DnsPartlySecured)]
    [InlineData(DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsSecured)]
    [InlineData(DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsPartlySecured)]
    [InlineData(DnsProtectionState.DnsSecured, DnsProtectionState.DnsSecured)]
    public void EveryNotification_FitsWhatWindowsShows(DnsProtectionState before, DnsProtectionState after)
    {
        ProtectionNotification? notification = ProtectionNotificationPolicy.Decide(
            before, "Quad9||", "Quad9", CreateEvaluation(after, "Cloudflare"), ["Ethernet"], haveDnsServersChanged: true);

        Assert.NotNull(notification);
        Assert.InRange(notification.Title.Length, 1, LongestTitleWindowsShows);
        Assert.InRange(notification.Message.Length, 1, LongestMessageWindowsShows);
    }
}
