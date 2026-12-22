using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class SmallestWindowSizeTests
{
    [Theory]
    [InlineData(1.0, 360, 480)]
    [InlineData(1.25, 450, 600)]
    [InlineData(1.5, 540, 720)]
    [InlineData(2.0, 720, 960)]
    public void The_smallest_size_is_the_same_number_of_units_at_every_display_scale(double displayScale, int expectedWidth, int expectedHeight)
    {
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale, textScaleFactor: 1.0, workAreaWidth: 3840, workAreaHeight: 2160);

        Assert.Equal(new WindowSizeInPixels(expectedWidth, expectedHeight), smallestSize);
    }

    [Theory]
    [InlineData(1.0, 360)]
    [InlineData(1.5, 410)]
    [InlineData(2.0, 460)]
    [InlineData(2.25, 485)]
    public void A_larger_Text_size_makes_the_smallest_window_wider_and_no_taller(double textScaleFactor, int expectedWidthInUnits)
    {
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 1.0, textScaleFactor, workAreaWidth: 1920, workAreaHeight: 1080);

        Assert.Equal(new WindowSizeInPixels(expectedWidthInUnits, 480), smallestSize);
    }

    [Fact]
    public void Display_scale_and_Text_size_are_both_counted()
    {
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 1.5, textScaleFactor: 2.0, workAreaWidth: 1920, workAreaHeight: 1152);

        Assert.Equal(new WindowSizeInPixels(690, 720), smallestSize);
    }

    [Fact]
    public void The_smallest_size_is_never_larger_than_the_work_area()
    {
        // A 1280 by 720 screen at 200% with Text size 200%: 920 by 960 would not fit.
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 2.0, textScaleFactor: 2.0, workAreaWidth: 1280, workAreaHeight: 672);

        Assert.Equal(new WindowSizeInPixels(920, 672), smallestSize);

        WindowSizeInPixels onANarrowScreen = SmallestWindowSize.Choose(displayScale: 2.0, textScaleFactor: 2.25, workAreaWidth: 800, workAreaHeight: 1232);

        Assert.Equal(new WindowSizeInPixels(800, 960), onANarrowScreen);
    }

    [Theory]
    [InlineData(0.5, 360)]
    [InlineData(double.NaN, 360)]
    [InlineData(5.0, 485)]
    public void A_Text_size_outside_what_Windows_offers_is_brought_inside_it(double textScaleFactor, int expectedWidthInUnits)
    {
        Assert.Equal(expectedWidthInUnits, SmallestWindowSize.WidthInUnits(textScaleFactor));
    }

    [Fact]
    public void An_unknown_work_area_or_display_scale_limits_nothing()
    {
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 0, textScaleFactor: 1.0, workAreaWidth: 0, workAreaHeight: 0);

        Assert.Equal(new WindowSizeInPixels(360, 480), smallestSize);
    }

    // Owner decision 181 (2026-12-22): the window never shrinks below the size the app
    // fitted it to for Home. Home fitted at Text size 200% on a 3840 by 2160 screen at display
    // scale 125%, whose work area is 2100 pixels tall, was measured at 1600 by 1075 pixels:
    // 1280 by 860 units.
    private static readonly HomeFittedSize HomeAtTextSize200 = new(WidthInUnits: 1280, HeightInUnits: 860, TextScaleFactor: 2.0);

    [Fact]
    public void Once_Home_is_fitted_the_window_never_shrinks_below_that_size()
    {
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 1.25, textScaleFactor: 2.0, workAreaWidth: 3840, workAreaHeight: 2100, HomeAtTextSize200);

        Assert.Equal(new WindowSizeInPixels(1600, 1075), smallestSize);
    }

    [Fact]
    public void Home_s_fitted_size_stays_the_same_size_as_a_person_sees_it_on_a_screen_with_another_display_scale()
    {
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 1.5, textScaleFactor: 2.0, workAreaWidth: 2560, workAreaHeight: 1392, HomeAtTextSize200);

        Assert.Equal(new WindowSizeInPixels(1920, 1290), smallestSize);
    }

    [Fact]
    public void Home_s_fitted_size_is_never_larger_than_the_work_area()
    {
        // Moved to a 1366 by 768 screen at 100%, whose work area is 728 pixels tall.
        WindowSizeInPixels smallestSize = SmallestWindowSize.Choose(displayScale: 1.0, textScaleFactor: 2.0, workAreaWidth: 1366, workAreaHeight: 728, HomeAtTextSize200);

        Assert.Equal(new WindowSizeInPixels(1280, 728), smallestSize);
    }

    [Fact]
    public void A_size_fitted_at_another_Text_size_or_no_fit_yet_leaves_the_floor()
    {
        HomeFittedSize homeAtTextSize100 = new(WidthInUnits: 640, HeightInUnits: 652, TextScaleFactor: 1.0);

        WindowSizeInPixels afterTextSizeWentTo200 = SmallestWindowSize.Choose(displayScale: 1.0, textScaleFactor: 2.0, workAreaWidth: 1920, workAreaHeight: 1032, homeAtTextSize100);
        WindowSizeInPixels beforeTheFirstFit = SmallestWindowSize.Choose(displayScale: 1.0, textScaleFactor: 2.0, workAreaWidth: 1920, workAreaHeight: 1032, homeFittedSize: null);

        Assert.Equal(new WindowSizeInPixels(460, 480), afterTextSizeWentTo200);
        Assert.Equal(new WindowSizeInPixels(460, 480), beforeTheFirstFit);
    }
}
