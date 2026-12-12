using DnsGuardian.Core.BlockedLookups;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Evaluation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The switch "Get protection notifications when Quad9 blocks a malware site". The rules
/// these tests protect: declining Windows' prompt leaves things as they were, with one
/// plain line and no second prompt; the switch shows what is really so; and on any DNS
/// setting but Quad9 with malware blocking the feature waits and asks nothing.
/// </summary>
public sealed class BlockNotificationsSwitchTests
{
    private static readonly DnsSettingInUse Quad9 = new(DnsSettingKind.Quad9, "Quad9");

    [Fact]
    public void SwitchingOn_Approved_IsOn_AndAlsoWhenThePermissionWasAlreadyThere()
    {
        Assert.Equal(new BlockNotificationsSwitchResult(true, string.Empty), BlockNotificationsSwitch.DescribeSwitchOn(Responded(ElevatedHelperOutcome.Succeeded)));
        Assert.Equal(new BlockNotificationsSwitchResult(true, string.Empty), BlockNotificationsSwitch.DescribeSwitchOn(Responded(ElevatedHelperOutcome.NoChangeNeeded)));
    }

    [Fact]
    public void SwitchingOn_Declined_StaysOff_WithOnePlainLine()
    {
        ElevatedHelperLaunchResult declined = new(ElevatedHelperLaunchStatus.ElevationDeclinedByUser, null, "The elevation prompt was declined.");

        Assert.Equal(
            new BlockNotificationsSwitchResult(false, "Not switched on: the Windows approval was declined."),
            BlockNotificationsSwitch.DescribeSwitchOn(declined));
    }

    [Theory]
    [InlineData(ElevatedHelperOutcome.Failed)]
    [InlineData(ElevatedHelperOutcome.RejectedUnsafeHelper)]
    [InlineData(ElevatedHelperOutcome.RejectedNotElevated)]
    [InlineData(ElevatedHelperOutcome.RejectedInvalidRequest)]
    [InlineData(ElevatedHelperOutcome.Unknown)]
    public void SwitchingOn_WhenTheHelperCouldNotDoIt_StaysOff_WithTheHelpersReason(ElevatedHelperOutcome outcome)
    {
        BlockNotificationsSwitchResult result = BlockNotificationsSwitch.DescribeSwitchOn(Responded(outcome, "Windows did not say who is signed in. Nothing was changed."));

        Assert.False(result.IsOnAfterwards);
        Assert.Equal("Not switched on: Windows did not say who is signed in. Nothing was changed.", result.Reason);
    }

    [Theory]
    [InlineData(ElevatedHelperLaunchStatus.HelperFailedToStart, "Not switched on: the helper that asks Windows did not finish.")]
    [InlineData(ElevatedHelperLaunchStatus.HelperDidNotRespond, "Not switched on: the helper that asks Windows did not finish.")]
    [InlineData(ElevatedHelperLaunchStatus.UnexpectedPeerRejected, "Not switched on: the helper that asks Windows did not finish.")]
    [InlineData(ElevatedHelperLaunchStatus.HelperExecutableMissing, "Not switched on: a part of DNS Guardian is missing. Install the app again.")]
    public void SwitchingOn_WhenTheHelperDidNotRun_StaysOff(ElevatedHelperLaunchStatus status, string expectedReason)
    {
        Assert.Equal(new BlockNotificationsSwitchResult(false, expectedReason), BlockNotificationsSwitch.DescribeSwitchOn(new ElevatedHelperLaunchResult(status, null, "detail")));
    }

    [Fact]
    public void SwitchingOff_Declined_StaysOn_BecauseThePermissionIsStillThere()
    {
        ElevatedHelperLaunchResult declined = new(ElevatedHelperLaunchStatus.ElevationDeclinedByUser, null, "The elevation prompt was declined.");

        Assert.Equal(
            new BlockNotificationsSwitchResult(true, "Still on: the Windows approval was declined."),
            BlockNotificationsSwitch.DescribeSwitchOff(declined));
        Assert.Equal(new BlockNotificationsSwitchResult(false, string.Empty), BlockNotificationsSwitch.DescribeSwitchOff(Responded(ElevatedHelperOutcome.Succeeded)));
        Assert.Equal(new BlockNotificationsSwitchResult(false, string.Empty), BlockNotificationsSwitch.DescribeSwitchOff(Responded(ElevatedHelperOutcome.NoChangeNeeded)));
    }

    [Fact]
    public void TheSwitch_ShowsWhatIsReallySo()
    {
        // Not chosen: off, whatever else is true.
        Assert.Equal(new BlockNotificationsView(false, string.Empty), BlockNotificationsSwitch.Describe(isChosen: false, LookupEventListening.Listening, inactiveReason: null));

        Assert.Equal(
            new BlockNotificationsView(true, "On. You get a notification when Quad9 blocks a name looked up on this PC."),
            BlockNotificationsSwitch.Describe(isChosen: true, LookupEventListening.Listening, inactiveReason: null));

        // Chosen, but Windows refuses to let the app listen: the approval is gone, so the switch stands at off.
        BlockNotificationsView refused = BlockNotificationsSwitch.Describe(isChosen: true, LookupEventListening.RefusedByWindows, inactiveReason: null);
        Assert.False(refused.IsOn);
        Assert.Equal("Switched off: Windows no longer lets DNS Guardian see lookups. Switch it on to approve it again.", refused.StatusText);

        BlockNotificationsView failed = BlockNotificationsSwitch.Describe(isChosen: true, LookupEventListening.Failed, inactiveReason: null);
        Assert.True(failed.IsOn);
        Assert.StartsWith("On, but not working:", failed.StatusText, StringComparison.Ordinal);

        // Waiting for the right DNS setting: on, with the reason, and nothing is listened for.
        Assert.Equal(
            new BlockNotificationsView(true, "Waiting: lookups do not go straight to Quad9 just now."),
            BlockNotificationsSwitch.Describe(isChosen: true, LookupEventListening.NotStarted, "Waiting: lookups do not go straight to Quad9 just now."));
    }

    [Fact]
    public void TheFeatureWorks_OnlyOnQuad9WithMalwareBlocking_WithLookupsGoingStraightToIt()
    {
        Assert.Null(BlockNotificationsSwitch.FindInactiveReason(Quad9, DnsProtectionState.DnsSecured));

        Assert.Equal(
            "Waiting: lookups do not go straight to Quad9 just now.",
            BlockNotificationsSwitch.FindInactiveReason(Quad9, DnsProtectionState.DnsViaVpn));
        Assert.NotNull(BlockNotificationsSwitch.FindInactiveReason(Quad9, DnsProtectionState.NoInternet));
        Assert.NotNull(BlockNotificationsSwitch.FindInactiveReason(Quad9, null));
    }

    [Theory]
    [InlineData(DnsSettingKind.Quad9WithoutMalwareBlocking, "Quad9 without malware blocking", "Waiting: this works while this PC uses Quad9 with malware blocking. In use: Quad9 without malware blocking.")]
    [InlineData(DnsSettingKind.Automatic, "automatic, from your network", "Waiting: this works while this PC uses Quad9 with malware blocking. In use: automatic, from your network.")]
    [InlineData(DnsSettingKind.ProviderSetInWindows, "Cloudflare, set in Windows", "Waiting: this works while this PC uses Quad9 with malware blocking. In use: Cloudflare, set in Windows.")]
    [InlineData(DnsSettingKind.ProviderSetInWindows, "Quad9, set in Windows", "Waiting: this works while this PC uses Quad9 with malware blocking. In use: Quad9, set in Windows.")]
    [InlineData(DnsSettingKind.ServersSetInWindows, "DNS servers set in Windows", "Waiting: this works while this PC uses Quad9 with malware blocking. In use: DNS servers set in Windows.")]
    [InlineData(DnsSettingKind.DifferentOnDifferentConnections, "different settings on different connections", "Waiting: this works while this PC uses Quad9 with malware blocking. In use: different settings on different connections.")]
    [InlineData(DnsSettingKind.NoConnection, "No active Wi-Fi or Ethernet connection", "Waiting: there is no active Wi-Fi or Ethernet connection.")]
    public void OnAnyOtherDnsSetting_TheFeatureWaits_AndSaysWhy(DnsSettingKind kind, string name, string expectedReason)
    {
        Assert.Equal(expectedReason, BlockNotificationsSwitch.FindInactiveReason(new DnsSettingInUse(kind, name), DnsProtectionState.DnsSecured));
    }

    private static ElevatedHelperLaunchResult Responded(ElevatedHelperOutcome outcome, string detail = "detail")
    {
        return new ElevatedHelperLaunchResult(
            ElevatedHelperLaunchStatus.HelperResponded,
            new ElevatedHelperResponse(Guid.NewGuid(), outcome, IsHelperProcessElevated: true, detail),
            "The helper answered.");
    }
}
