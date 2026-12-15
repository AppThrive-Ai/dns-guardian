using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The size the window is given while Home is shown (owner, 2026-12-10): 640 units wide
/// multiplied by Windows' Text size factor, at every display scale, and as tall as
/// Home's content, between the smallest height and the work area less the usual margin.
/// </summary>
public sealed class HomeWindowFitTests
{
    private static readonly WindowSizeInPixels SmallestAt100 = new(360, 480);

    [Theory]
    [InlineData(1.0, 640)]
    [InlineData(1.25, 800)]
    [InlineData(1.5, 960)]
    public void AtTextSize100_TheWindowIs640UnitsWide_AtEveryDisplayScale(double displayScale, int expectedWidth)
    {
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(displayScale, 1.0, 2560, 1400);

        Assert.Equal(expectedWidth, HomeWindowFit.Choose(700, 0, displayScale, 1.0, smallest, 2560, 1400, 12).Width);
    }

    [Theory]
    [InlineData(1.0, 640)]
    [InlineData(1.5, 960)]
    [InlineData(2.0, 1280)]
    [InlineData(2.25, 1440)]
    public void TheWidthGrowsWithTextSize_SoThatLinesBreakInTheSamePlaces(double textScaleFactor, int expectedWidth)
    {
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.0, textScaleFactor, 2560, 1400);

        Assert.Equal(expectedWidth, HomeWindowFit.Choose(700, 0, 1.0, textScaleFactor, smallest, 2560, 1400, 12).Width);
    }

    [Fact]
    public void TextSizeAndDisplayScaleMultiply()
    {
        // 640 units at Text size 150% and display scale 125%: 960 units, 1200 pixels.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.25, 1.5, 2560, 1400);

        Assert.Equal(1200, HomeWindowFit.Choose(700, 0, 1.25, 1.5, smallest, 2560, 1400, 15).Width);
    }

    [Fact]
    public void WhereTheWorkAreaIsNarrower_TheWidthIsTheWorkAreaLessTheMarginAtEachSide()
    {
        // Text size 200% on a screen 1280 wide: 1280 units do not fit with the margin.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.0, 2.0, 1280, 680);

        Assert.Equal(1280 - 24, HomeWindowFit.Choose(680, 0, 1.0, 2.0, smallest, 1280, 680, 12).Width);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(double.NaN)]
    public void ATextSizeWindowsCannotReport_CountsAs100(double textScaleFactor)
    {
        Assert.Equal(640, HomeWindowFit.Choose(700, 0, 1.0, textScaleFactor, SmallestAt100, 1920, 1040, 12).Width);
    }

    [Fact]
    public void OnAWorkAreaNarrowerThan640Units_TheWindowIsAsWideAsTheWorkAreaLessTheMargin()
    {
        // 150% on a screen 800 pixels wide: 640 units would be 960 pixels.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.5, 1.0, 800, 560);

        Assert.Equal(800 - 36, HomeWindowFit.Choose(560, 0, 1.5, 1.0, smallest, 800, 560, 18).Width);
    }

    [Fact]
    public void TheHeightGrowsByWhatTheContentLacks_AndShrinksByWhatIsLeftOver()
    {
        Assert.Equal(760, HomeWindowFit.Choose(640, 120, 1.0, 1.0, SmallestAt100, 1920, 1040, 12).Height);
        Assert.Equal(560, HomeWindowFit.Choose(640, -80, 1.0, 1.0, SmallestAt100, 1920, 1040, 12).Height);

        // In pixels at the display scale, rounded up so that nothing is under the edge.
        Assert.Equal(791, HomeWindowFit.Choose(640, 120.5, 1.25, 1.0, new WindowSizeInPixels(450, 600), 1920, 1040, 15).Height);
    }

    [Fact]
    public void TheHeightIsNeverLessThanTheSmallestHeight()
    {
        Assert.Equal(480, HomeWindowFit.Choose(640, -400, 1.0, 1.0, SmallestAt100, 1920, 1040, 12).Height);
    }

    [Fact]
    public void TheHeightIsNeverMoreThanTheWorkArea_PastThatThePageScrolls()
    {
        // Text size 200% on a short screen: the content wants far more than there is.
        WindowSizeInPixels fitted = HomeWindowFit.Choose(640, 900, 1.0, 1.0, SmallestAt100, 1366, 728, 12);

        Assert.Equal(728, fitted.Height);
    }

    [Fact]
    public void WhereHomeNeedsTheMarginsToo_ItGetsThem()
    {
        // The first Home on a 1280x800 screen: 19 units more than the work area less
        // the margins above and below (build 0.1.1197.0).
        WindowSizeInPixels fitted = HomeWindowFit.Choose(752 - 24, 19, 1.0, 1.0, SmallestAt100, 1280, 752, 12);

        Assert.Equal(747, fitted.Height);
    }

    [Fact]
    public void OnAWorkAreaTooShortEvenForTheSmallestHeight_TheSmallestSizeStands()
    {
        // The smallest size is already limited to the work area by its own rule.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.0, 1.0, 800, 440);

        WindowSizeInPixels fitted = HomeWindowFit.Choose(440, 300, 1.0, 1.0, smallest, 800, 440, 12);

        Assert.Equal(440, fitted.Height);
        Assert.Equal(640, fitted.Width);
    }

    [Fact]
    public void WhenNothingIsLacking_TheSizeStaysAsItIs_SoFittingSettles()
    {
        WindowSizeInPixels first = HomeWindowFit.Choose(640, 37.4, 1.25, 1.0, new WindowSizeInPixels(450, 600), 1920, 1040, 15);
        WindowSizeInPixels second = HomeWindowFit.Choose(first.Height, 0, 1.25, 1.0, new WindowSizeInPixels(450, 600), 1920, 1040, 15);

        Assert.Equal(first, second);

        // Less than a pixel left over, from rounding up, changes nothing.
        Assert.Equal(first, HomeWindowFit.Choose(first.Height, -0.2, 1.25, 1.0, new WindowSizeInPixels(450, 600), 1920, 1040, 15));
    }

    [Fact]
    public void AnUnknownWorkAreaOrScale_LimitsNothing_AndDoesNotThrow()
    {
        WindowSizeInPixels fitted = HomeWindowFit.Choose(640, double.NaN, 0, 1.0, SmallestAt100, 0, 0, 12);

        Assert.Equal(new WindowSizeInPixels(640, 640), fitted);
    }
}
