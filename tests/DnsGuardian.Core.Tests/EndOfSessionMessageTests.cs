using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class EndOfSessionMessageTests
{
    private const uint CloseMessageNumber = 0x0010;
    private const uint QueryEndSessionMessageNumber = 0x0011;

    [Fact]
    public void TheEndOfTheSessionMeansTheAppIsBeingEnded()
    {
        Assert.True(EndOfSessionMessage.MeansWindowsIsEndingTheApp(EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 1));
    }

    [Fact]
    public void AnEndThatWasCalledOffDoesNotEndTheApp()
    {
        // Windows asked every program, one said no, and Windows tells the others so.
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingTheApp(EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 0));
    }

    [Fact]
    public void BeingAskedWhetherTheSessionMayEndDoesNotEndTheApp()
    {
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingTheApp(QueryEndSessionMessageNumber, firstParameter: 1));
    }

    [Fact]
    public void APlainCloseRequestDoesNotEndTheApp()
    {
        // The window's Close button sends it too, and then the app goes to the notification area.
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingTheApp(CloseMessageNumber, firstParameter: 0));
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingTheApp(CloseMessageNumber, firstParameter: 1));
    }

    // ---- When the app may stay a little to let a DNS change end ---------------------------
    // Only when Windows ends this app alone, as for an update of its package. At a
    // sign-out, a restart or a shutdown the app must not hold the person up.

    [Fact]
    public void AnUpdateOfThePackageEndsOnlyThisApp()
    {
        Assert.True(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 1, secondParameter: (nint)EndOfSessionMessage.CloseTheAppFlag));
    }

    [Fact]
    public void AShutdownOrRestartEndsTheWholeSession()
    {
        // Windows sends no flag at all for these.
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 1, secondParameter: 0));
    }

    [Fact]
    public void ASignOutEndsTheWholeSession_AlsoWhenTheCloseFlagIsSetWithIt()
    {
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 1, secondParameter: unchecked((nint)EndOfSessionMessage.SignOutFlag)));
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 1, secondParameter: unchecked((nint)(EndOfSessionMessage.SignOutFlag | EndOfSessionMessage.CloseTheAppFlag))));
    }

    [Fact]
    public void AnEndThatMayBeForcedIsNotWaitedOn()
    {
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 1, secondParameter: (nint)(EndOfSessionMessage.CriticalFlag | EndOfSessionMessage.CloseTheAppFlag)));
    }

    [Fact]
    public void AnEndThatWasCalledOff_OrAnotherMessage_IsNotAnEndOfThisApp()
    {
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            EndOfSessionMessage.EndSessionMessageNumber, firstParameter: 0, secondParameter: (nint)EndOfSessionMessage.CloseTheAppFlag));
        Assert.False(EndOfSessionMessage.MeansWindowsIsEndingOnlyThisApp(
            QueryEndSessionMessageNumber, firstParameter: 1, secondParameter: (nint)EndOfSessionMessage.CloseTheAppFlag));
    }

    [Fact]
    public void TheWaitIsShorterThanTheHalfMinuteAfterWhichWindowsEndsTheAppByForce()
    {
        Assert.True(EndOfSessionMessage.LongestWaitForARunningDnsChange < TimeSpan.FromSeconds(30));
    }
}
