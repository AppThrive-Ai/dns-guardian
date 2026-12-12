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
}
