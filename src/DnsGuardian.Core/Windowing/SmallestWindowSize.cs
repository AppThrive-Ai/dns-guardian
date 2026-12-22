namespace DnsGuardian.Core.Windowing;

/// <summary>A window size in the pixels Windows counts in.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct WindowSizeInPixels(int Width, int Height);

/// <summary>
/// The size the window was last fitted to while Home was shown (<see cref="HomeWindowFit"/>),
/// in the units a person sees, and the Text size it was fitted at.
/// </summary>
/// <param name="WidthInUnits">The width.</param>
/// <param name="HeightInUnits">The height.</param>
/// <param name="TextScaleFactor">Windows' Text size when it was fitted: 1 for 100%, 2 for 200%.</param>
public readonly record struct HomeFittedSize(double WidthInUnits, double HeightInUnits, double TextScaleFactor);

/// <summary>
/// Works out the smallest size the window may be given. Arithmetic only.
/// </summary>
/// <remarks>
/// The rule (owner, 2026-12-10): at the smallest size the window allows, at every
/// display scale and every Text size, no text or control is cut off or covers another,
/// and that smallest size fits the screen's work area. On build 0.1.1107.0 the size was
/// worked out once, when the window was made: after the display scale was changed to
/// 150% the window could still be made 360 by 480 pixels, and at Text size 200% a
/// window 360 units wide cut a button's text.
/// <para>
/// Once Home has been fitted, the window never shrinks below that size (owner,
/// 2026-12-22, decision 181), so that at a large Text size the eye's panel has room to
/// show whole, without a scroll bar. The numbers below are then a floor only.
/// </para>
/// </remarks>
public static class SmallestWindowSize
{
    /// <summary>The smallest width at Text size 100%, in the units a person sees.</summary>
    public const int WidthAtTextSize100 = 360;

    /// <summary>
    /// What is added to the smallest width for each whole step of Text size: at 200% the
    /// width is 460 units, the width at which every page was seen whole at that Text size
    /// (acceptance report on 0.1.1107.0).
    /// </summary>
    public const int WidthAddedPerWholeTextSizeStep = 100;

    /// <summary>
    /// The smallest height, in the units a person sees, before Home has been fitted at the
    /// Text size in use. It does not grow with Text size.
    /// </summary>
    public const int Height = 480;

    /// <summary>
    /// The smallest width in the units a person sees, before the display scale and the
    /// work area are taken into account.
    /// </summary>
    /// <param name="textScaleFactor">Windows' Text size: 1 for 100%, up to 2.25.</param>
    public static int WidthInUnits(double textScaleFactor)
    {
        double textScaleFactorUsed = double.IsNaN(textScaleFactor) ? 1.0 : Math.Clamp(textScaleFactor, 1.0, 2.25);
        double textSizeAboveNormal = textScaleFactorUsed - 1.0;
        return WidthAtTextSize100 + (int)Math.Round(WidthAddedPerWholeTextSizeStep * textSizeAboveNormal);
    }

    /// <summary>
    /// The smallest size in pixels, for the screen the window is on. Never larger than
    /// that screen's work area, so the whole window can always be on the screen.
    /// </summary>
    /// <param name="displayScale">The display scale: 1 for 100%, 1.5 for 150%.</param>
    /// <param name="textScaleFactor">Windows' Text size: 1 for 100%, up to 2.25.</param>
    /// <param name="workAreaWidth">The width of the work area, in pixels.</param>
    /// <param name="workAreaHeight">The height of the work area, in pixels.</param>
    public static WindowSizeInPixels Choose(double displayScale, double textScaleFactor, int workAreaWidth, int workAreaHeight)
    {
        double scaleUsed = displayScale > 0 && double.IsFinite(displayScale) ? displayScale : 1.0;
        int width = (int)Math.Round(WidthInUnits(textScaleFactor) * scaleUsed);
        int height = (int)Math.Round(Height * scaleUsed);

        // A work area that is not known (zero or less) limits nothing.
        if (workAreaWidth > 0)
        {
            width = Math.Min(width, workAreaWidth);
        }

        if (workAreaHeight > 0)
        {
            height = Math.Min(height, workAreaHeight);
        }

        return new WindowSizeInPixels(width, height);
    }

    /// <summary>
    /// The smallest size in pixels once Home has been fitted: Home's fitted size, never
    /// less than <see cref="Choose(double, double, int, int)"/> and never larger than the
    /// work area, so the whole window can always be on the screen.
    /// </summary>
    /// <remarks>
    /// A size fitted at another Text size is not used: Home's content has another height
    /// there, and Home is fitted again when it is next shown. Sizes are kept in units, so a
    /// move to a screen with another display scale keeps the same size as a person sees it.
    /// </remarks>
    /// <param name="displayScale">The display scale: 1 for 100%, 1.5 for 150%.</param>
    /// <param name="textScaleFactor">Windows' Text size: 1 for 100%, up to 2.25.</param>
    /// <param name="workAreaWidth">The width of the work area, in pixels.</param>
    /// <param name="workAreaHeight">The height of the work area, in pixels.</param>
    /// <param name="homeFittedSize">The size Home was last fitted to, or null before the first fit.</param>
    public static WindowSizeInPixels Choose(double displayScale, double textScaleFactor, int workAreaWidth, int workAreaHeight, HomeFittedSize? homeFittedSize)
    {
        WindowSizeInPixels floor = Choose(displayScale, textScaleFactor, workAreaWidth, workAreaHeight);
        if (homeFittedSize is not HomeFittedSize home || Math.Abs(home.TextScaleFactor - textScaleFactor) > 0.001)
        {
            return floor;
        }

        double scaleUsed = displayScale > 0 && double.IsFinite(displayScale) ? displayScale : 1.0;
        int width = Math.Max(floor.Width, (int)Math.Round(home.WidthInUnits * scaleUsed));
        int height = Math.Max(floor.Height, (int)Math.Round(home.HeightInUnits * scaleUsed));
        if (workAreaWidth > 0)
        {
            width = Math.Min(width, workAreaWidth);
        }

        if (workAreaHeight > 0)
        {
            height = Math.Min(height, workAreaHeight);
        }

        return new WindowSizeInPixels(width, height);
    }
}
