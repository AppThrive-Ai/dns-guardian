using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The size the window is given while Home is shown (owner, 2026-12-10): 640 units wide
/// at every Text size and display scale, and as tall as Home's content, between the
/// smallest height and the work area less the usual margin.
/// </summary>
public sealed class HomeWindowFitTests
{
    private static readonly WindowSizeInPixels SmallestAt100 = new(360, 480);

    [Theory]
    [InlineData(1.0, 640)]
    [InlineData(1.25, 800)]
    [InlineData(1.5, 960)]
    public void TheWindowIs640UnitsWide_AtEveryDisplayScale(double displayScale, int expectedWidth)
    {
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(displayScale, 1.0, 2560, 1400);

        Assert.Equal(expectedWidth, HomeWindowFit.Choose(700, 0, displayScale, smallest, 2560, 1400, 12).Width);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    [InlineData(2.25)]
    public void TheWidthDoesNotGrowWithTextSize(double textScaleFactor)
    {
        // The smallest width grows with Text size (460 units at 200%) and stays under 640.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.0, textScaleFactor, 1920, 1040);

        Assert.Equal(640, HomeWindowFit.Choose(700, 0, 1.0, smallest, 1920, 1040, 12).Width);
    }

    [Fact]
    public void OnAWorkAreaNarrowerThan640Units_TheWindowIsAsWideAsTheWorkArea()
    {
        // 150% on a screen 800 pixels wide: 640 units would be 960 pixels.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.5, 1.0, 800, 560);

        Assert.Equal(800, HomeWindowFit.Choose(560, 0, 1.5, smallest, 800, 560, 18).Width);
    }

    [Fact]
    public void TheHeightGrowsByWhatTheContentLacks_AndShrinksByWhatIsLeftOver()
    {
        Assert.Equal(760, HomeWindowFit.Choose(640, 120, 1.0, SmallestAt100, 1920, 1040, 12).Height);
        Assert.Equal(560, HomeWindowFit.Choose(640, -80, 1.0, SmallestAt100, 1920, 1040, 12).Height);

        // In pixels at the display scale, rounded up so that nothing is under the edge.
        Assert.Equal(791, HomeWindowFit.Choose(640, 120.5, 1.25, new WindowSizeInPixels(450, 600), 1920, 1040, 15).Height);
    }

    [Fact]
    public void TheHeightIsNeverLessThanTheSmallestHeight()
    {
        Assert.Equal(480, HomeWindowFit.Choose(640, -400, 1.0, SmallestAt100, 1920, 1040, 12).Height);
    }

    [Fact]
    public void TheHeightIsNeverMoreThanTheWorkAreaLessTheMargin_PastThatThePageScrolls()
    {
        // Text size 200% on a short screen: the content wants far more than there is.
        WindowSizeInPixels fitted = HomeWindowFit.Choose(640, 900, 1.0, SmallestAt100, 1366, 728, 12);

        Assert.Equal(728 - 24, fitted.Height);
    }

    [Fact]
    public void OnAWorkAreaTooShortEvenForTheSmallestHeight_TheSmallestSizeStands()
    {
        // The smallest size is already limited to the work area by its own rule.
        WindowSizeInPixels smallest = SmallestWindowSize.Choose(1.0, 1.0, 800, 440);

        WindowSizeInPixels fitted = HomeWindowFit.Choose(440, 300, 1.0, smallest, 800, 440, 12);

        Assert.Equal(440, fitted.Height);
        Assert.Equal(640, fitted.Width);
    }

    [Fact]
    public void WhenNothingIsLacking_TheSizeStaysAsItIs_SoFittingSettles()
    {
        WindowSizeInPixels first = HomeWindowFit.Choose(640, 37.4, 1.25, new WindowSizeInPixels(450, 600), 1920, 1040, 15);
        WindowSizeInPixels second = HomeWindowFit.Choose(first.Height, 0, 1.25, new WindowSizeInPixels(450, 600), 1920, 1040, 15);

        Assert.Equal(first, second);

        // Less than a pixel left over, from rounding up, changes nothing.
        Assert.Equal(first, HomeWindowFit.Choose(first.Height, -0.2, 1.25, new WindowSizeInPixels(450, 600), 1920, 1040, 15));
    }

    [Fact]
    public void AnUnknownWorkAreaOrScale_LimitsNothing_AndDoesNotThrow()
    {
        WindowSizeInPixels fitted = HomeWindowFit.Choose(640, double.NaN, 0, SmallestAt100, 0, 0, 12);

        Assert.Equal(new WindowSizeInPixels(640, 640), fitted);
    }
}
