namespace DnsGuardian.Core.Windowing;

/// <summary>A window size in the pixels Windows counts in.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct WindowSizeInPixels(int Width, int Height);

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
    /// The smallest height, in the units a person sees. It does not grow with Text size:
    /// every page scrolls.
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
}
