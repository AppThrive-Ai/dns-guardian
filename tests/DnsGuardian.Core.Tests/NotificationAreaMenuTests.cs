using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.NotificationArea;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Which item the notification-area menu holds besides the state line and Exit, and its
/// words (request 7 of the design session, 2026-12-09).
/// </summary>
public sealed class NotificationAreaMenuTests
{
    private static readonly HomeSummary HomeOfferingNothing = HomeSummary.Checking;
    private static readonly HomeSummary HomeOfferingUseQuad9 = HomeSummary.Checking with { OffersUseQuad9 = true };
    private static readonly HomeSummary HomeOfferingUseAutomaticDns = HomeSummary.Checking with { OffersUseAutomaticDns = true };

    [Fact]
    public void UseQuad9IsTheItem_WhenHomeRecommendsIt()
    {
        Assert.Equal(
            NotificationAreaMenuAction.UseQuad9,
            Choose(HomeOfferingUseQuad9, state: DnsProtectionState.DnsNotSecured));
        Assert.Equal(
            NotificationAreaMenuAction.UseQuad9,
            Choose(HomeOfferingUseQuad9, state: DnsProtectionState.DnsPartlySecured));
    }

    [Fact]
    public void ThereIsNoItem_WhenHomeShowsUseQuad9WithACautionOnly()
    {
        // With signs of an organization or a VPN the button is an ordinary one beside a
        // caution: Home does not recommend it, so the menu does not offer it.
        Assert.Equal(
            NotificationAreaMenuAction.None,
            Choose(HomeOfferingUseQuad9, state: DnsProtectionState.DnsNotSecured, areThereSignsOfAnOrganizationOrVpn: true));
    }

    [Fact]
    public void UseAutomaticDnsIsTheItem_WhenHomeOffersIt()
    {
        Assert.Equal(
            NotificationAreaMenuAction.UseAutomaticDns,
            Choose(HomeOfferingUseAutomaticDns, state: DnsProtectionState.NoInternet));
    }

    [Fact]
    public void UseAutomaticDnsIsTheItem_WhenDnsIsSecured_UnlessAutomaticDnsIsWhatWindowsHas()
    {
        Assert.Equal(
            NotificationAreaMenuAction.UseAutomaticDns,
            Choose(HomeOfferingNothing, state: DnsProtectionState.DnsSecured));

        // Secured by the network's own encrypted DNS: the DNS setting page shows "In use" there.
        Assert.Equal(
            NotificationAreaMenuAction.None,
            Choose(HomeOfferingNothing, state: DnsProtectionState.DnsSecured, isAutomaticDnsInUse: true));
    }

    [Fact]
    public void ThereIsNoItem_WhenTheWindowOffersNeither()
    {
        Assert.Equal(NotificationAreaMenuAction.None, Choose(HomeOfferingNothing, state: DnsProtectionState.NoInternet));
        Assert.Equal(NotificationAreaMenuAction.None, Choose(HomeOfferingNothing, state: DnsProtectionState.DnsNotSecured));
        Assert.Equal(NotificationAreaMenuAction.None, Choose(homeSummary: null, state: DnsProtectionState.DnsNotSecured));
    }

    [Fact]
    public void ThereIsNoItem_WhileAChangeRuns()
    {
        Assert.Equal(
            NotificationAreaMenuAction.None,
            Choose(HomeOfferingUseQuad9, state: DnsProtectionState.DnsNotSecured, isDnsChangeRunning: true));
        Assert.Equal(
            NotificationAreaMenuAction.None,
            Choose(HomeOfferingNothing, state: DnsProtectionState.DnsSecured, isDnsChangeRunning: true));
    }

    [Fact]
    public void WhileAResultStandsInTheActionsPlaceOnHome_TheMenuDoesNotOfferThatAction()
    {
        Assert.Equal(
            NotificationAreaMenuAction.None,
            Choose(HomeOfferingUseQuad9, state: DnsProtectionState.DnsNotSecured, isHomeShowingItsAction: false));
        Assert.Equal(
            NotificationAreaMenuAction.None,
            Choose(HomeOfferingUseAutomaticDns, state: DnsProtectionState.NoInternet, isHomeShowingItsAction: false));
    }

    [Fact]
    public void EachItemSaysThatMoreStepsFollow_AndItsTooltipThatNothingChangesYet()
    {
        Assert.Equal("Use &Quad9…", NotificationAreaMenu.DescribeLabel(NotificationAreaMenuAction.UseQuad9));
        Assert.Equal("Use &Windows Defaults…", NotificationAreaMenu.DescribeLabel(NotificationAreaMenuAction.UseAutomaticDns));
        Assert.Null(NotificationAreaMenu.DescribeLabel(NotificationAreaMenuAction.None));

        Assert.Equal(
            "Opens DNS Guardian to set encrypted DNS from Quad9. Nothing changes until you confirm.",
            NotificationAreaMenu.DescribeTooltip(NotificationAreaMenuAction.UseQuad9));
        Assert.Equal(
            "Opens DNS Guardian to go back to the network's DNS, usually not encrypted. Nothing changes until you confirm.",
            NotificationAreaMenu.DescribeTooltip(NotificationAreaMenuAction.UseAutomaticDns));
        Assert.Null(NotificationAreaMenu.DescribeTooltip(NotificationAreaMenuAction.None));

        Assert.Equal("Opens DNS Guardian.", NotificationAreaMenu.StateLineTooltip);
        Assert.Equal("Closes DNS Guardian. Your DNS settings stay as they are.", NotificationAreaMenu.ExitTooltip);
    }

    private static NotificationAreaMenuAction Choose(
        HomeSummary? homeSummary,
        DnsProtectionState state,
        bool isHomeShowingItsAction = true,
        bool areThereSignsOfAnOrganizationOrVpn = false,
        bool isAutomaticDnsInUse = false,
        bool isDnsChangeRunning = false)
    {
        return NotificationAreaMenu.ChooseAction(
            homeSummary,
            isHomeShowingItsAction,
            areThereSignsOfAnOrganizationOrVpn,
            state,
            isAutomaticDnsInUse,
            isDnsChangeRunning);
    }
}
