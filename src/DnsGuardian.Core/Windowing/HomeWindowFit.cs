namespace DnsGuardian.Core.Windowing;

/// <summary>
/// Works out the size the window is given while Home is shown: 640 units wide and as
/// tall as Home's content. Arithmetic only.
/// </summary>
/// <remarks>
/// <para>
/// The rule (owner, 2026-12-10; it replaces "opens at 460 by 640"): the window is 640
/// units wide at every Text size and display scale, or as wide as the work area where
/// that is less. Its height fits Home's content, so that nothing scrolls and no empty
/// space is left under the last card: never less than the smallest height, never more
/// than the work area less the usual margin above and below. Past that the page scrolls.
/// </para>
/// <para>
/// Whether the window is fitted at all is decided by the caller: not after the person
/// resized it by hand, not while it is maximized, and not on a page other than Home.
/// </para>
/// </remarks>
public static class HomeWindowFit
{
    /// <summary>The width while Home is shown, in the units a person sees.</summary>
    public const int WidthInUnits = 640;

    /// <summary>The height the window is made with, before Home's content has been measured, in the units a person sees.</summary>
    public const int HeightBeforeTheFirstFitInUnits = 480;

    /// <summary>Chooses the window's size in pixels.</summary>
    /// <param name="currentWindowHeight">The window's height now, in pixels.</param>
    /// <param name="heightTheContentLacks">
    /// How much taller Home's content is than the room it has now, in the units a person
    /// sees. Negative when room is left over under the last card.
    /// </param>
    /// <param name="displayScale">The display scale: 1 for 100%, 1.5 for 150%.</param>
    /// <param name="smallestSize">The smallest size the window may have (<see cref="SmallestWindowSize"/>), in pixels.</param>
    /// <param name="workAreaWidth">The width of the work area, in pixels. Zero or less when it is not known.</param>
    /// <param name="workAreaHeight">The height of the work area, in pixels. Zero or less when it is not known.</param>
    /// <param name="margin">The usual margin between the window and the edge of the work area, in pixels.</param>
    public static WindowSizeInPixels Choose(
        int currentWindowHeight,
        double heightTheContentLacks,
        double displayScale,
        WindowSizeInPixels smallestSize,
        int workAreaWidth,
        int workAreaHeight,
        int margin)
    {
        double scaleUsed = displayScale > 0 && double.IsFinite(displayScale) ? displayScale : 1.0;
        double lackUsed = double.IsFinite(heightTheContentLacks) ? heightTheContentLacks : 0;

        // The width does not grow with Text size: it is the same 640 units at 100% and
        // at 200%. Only where the smallest width is larger, or the work area smaller.
        int width = Math.Max((int)Math.Round(WidthInUnits * scaleUsed), smallestSize.Width);
        if (workAreaWidth > 0)
        {
            width = Math.Min(width, workAreaWidth);
        }

        // Rounded up, so that the last pixel of the last card is never under the edge.
        int height = currentWindowHeight + (int)Math.Ceiling(lackUsed * scaleUsed);
        if (workAreaHeight > 0)
        {
            height = Math.Min(height, workAreaHeight - (2 * Math.Max(0, margin)));
        }

        // The smallest height wins over the work area's limit: the smallest size already
        // fits the work area.
        height = Math.Max(height, smallestSize.Height);
        return new WindowSizeInPixels(width, height);
    }
}
