using DnsGuardian.Core.NotificationArea;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Where the window goes when it is opened from the notification-area icon: the corner
/// by the icon, inside the work area (request 7 of the design session, 2026-12-09).
/// </summary>
public sealed class NotificationAreaWindowPlacementTests
{
    // A 1920 by 1080 screen with a 48-pixel taskbar at the bottom.
    private static readonly ScreenRectangle WorkAreaAboveTaskbar = new(0, 0, 1920, 1032);

    [Fact]
    public void WithTheTaskbarAtTheBottom_TheWindowSitsInTheLowerRightCorner_AMarginInside()
    {
        ScreenRectangle placed = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            WorkAreaAboveTaskbar, iconCenterX: 1700, iconCenterY: 1056, windowWidth: 460, windowHeight: 640, margin: 12);

        Assert.Equal(new ScreenRectangle(1448, 380, 460, 640), placed);
        Assert.Equal(WorkAreaAboveTaskbar.Right - 12, placed.Right);
        Assert.Equal(WorkAreaAboveTaskbar.Bottom - 12, placed.Bottom);
    }

    [Theory]
    [InlineData(100, 1056, 12, 380)]
    [InlineData(100, 10, 12, 12)]
    [InlineData(1900, 10, 1448, 12)]
    public void TheCornerIsTheOneNearestToTheIcon(int iconCenterX, int iconCenterY, int expectedLeft, int expectedTop)
    {
        ScreenRectangle placed = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            WorkAreaAboveTaskbar, iconCenterX, iconCenterY, windowWidth: 460, windowHeight: 640, margin: 12);

        Assert.Equal(new ScreenRectangle(expectedLeft, expectedTop, 460, 640), placed);
    }

    [Fact]
    public void OnASecondMonitor_TheWindowStaysOnThatMonitor()
    {
        // A monitor to the left of the main one, so its pixels count from a negative number.
        ScreenRectangle workAreaOfLeftMonitor = new(-1280, 0, 1280, 984);

        ScreenRectangle placed = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            workAreaOfLeftMonitor, iconCenterX: -100, iconCenterY: 1004, windowWidth: 460, windowHeight: 640, margin: 12);

        Assert.Equal(new ScreenRectangle(-472, 332, 460, 640), placed);
    }

    [Fact]
    public void OnAShortScreen_TheWindowIsMadeLower_AndNeverLeavesTheWorkArea()
    {
        ScreenRectangle shortWorkArea = new(0, 0, 1024, 552);

        ScreenRectangle placed = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            shortWorkArea, iconCenterX: 900, iconCenterY: 576, windowWidth: 460, windowHeight: 640, margin: 12);

        // The whole height of the work area, with no margin above or below.
        Assert.Equal(new ScreenRectangle(552, 0, 460, 552), placed);
        Assert.True(placed.Top >= shortWorkArea.Top);
        Assert.True(placed.Bottom <= shortWorkArea.Bottom);
    }

    [Fact]
    public void AWindowThatNeedsPartOfTheMargins_SharesWhatIsLeftAboveAndBelow()
    {
        ScreenRectangle workArea = new(0, 0, 1280, 752);

        ScreenRectangle placed = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            workArea, iconCenterX: 1200, iconCenterY: 776, windowWidth: 640, windowHeight: 747, margin: 12);

        Assert.Equal(new ScreenRectangle(628, 3, 640, 747), placed);
    }

    [Fact]
    public void OnAWorkAreaTooSmallForTheMargin_TheWindowFillsIt()
    {
        ScreenRectangle tinyWorkArea = new(0, 0, 20, 20);

        ScreenRectangle placed = NotificationAreaWindowPlacement.PlaceAtIconCorner(
            tinyWorkArea, iconCenterX: 15, iconCenterY: 15, windowWidth: 460, windowHeight: 640, margin: 12);

        Assert.Equal(tinyWorkArea, placed);
    }

    [Fact]
    public void ARectangleHoldsThePointsInsideIt_NotThoseOnItsFarEdges()
    {
        ScreenRectangle rectangle = new(10, 20, 30, 40);

        Assert.True(rectangle.Contains(10, 20));
        Assert.True(rectangle.Contains(39, 59));
        Assert.False(rectangle.Contains(40, 59));
        Assert.False(rectangle.Contains(39, 60));
        Assert.False(rectangle.Contains(9, 20));
    }
}
