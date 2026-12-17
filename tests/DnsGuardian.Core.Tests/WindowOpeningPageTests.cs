using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The page a window shows when it comes forward (owner, 2026-12-17: starting DNS Guardian
/// again must bring the open window forward on the page it shows). A hidden window opens
/// on Home, as does anything from the tray icon or a notification (decision 38); a
/// relaunch of a window that is open or minimized keeps its page; a running DNS change
/// keeps its page in every case.
/// </summary>
public sealed class WindowOpeningPageTests
{
    [Fact]
    public void RelaunchWithTheWindowHiddenInTheTray_OpensHome()
    {
        Assert.True(WindowOpeningPage.ShouldShowHome(isRelaunch: true, windowWasHidden: true, isDnsChangeRunning: false));
    }

    [Fact]
    public void RelaunchWithTheWindowOpenOrMinimized_KeepsThePage()
    {
        Assert.False(WindowOpeningPage.ShouldShowHome(isRelaunch: true, windowWasHidden: false, isDnsChangeRunning: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TrayIconOrNotification_OpensHomeWhetherOrNotTheWindowWasHidden(bool windowWasHidden)
    {
        Assert.True(WindowOpeningPage.ShouldShowHome(isRelaunch: false, windowWasHidden, isDnsChangeRunning: false));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void DuringADnsChange_ThePageStays(bool isRelaunch, bool windowWasHidden)
    {
        Assert.False(WindowOpeningPage.ShouldShowHome(isRelaunch, windowWasHidden, isDnsChangeRunning: true));
    }
}
