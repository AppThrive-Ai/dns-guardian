namespace DnsGuardian.Core.Windowing;

/// <summary>
/// Works out the size the window is given while Home is shown: 640 units wide at Text
/// size 100%, wider in step with Text size, and as tall as Home's content. Arithmetic only.
/// </summary>
/// <remarks>
/// <para>
/// The rule (owner, 2026-12-10; it replaces "opens at 460 by 640"): the window is 640
/// units wide multiplied by Windows' Text size factor (640 at 100%, 960 at 150%, 1280
/// at 200%), so that Home's lines break in the same places at every Text size, or as
/// wide as the work area less the usual margin at each side where that is less. Its
/// height fits Home's content, so that nothing scrolls and no empty
/// space is left under the last card: never less than the smallest height, never more
/// than the work area. Past that the page scrolls.
/// </para>
/// <para>
/// The usual margin above and below is not kept from Home (owner, 2026-12-14): on a
/// 1280x800 screen the first Home needed 19 units more than the work area less the
/// margins, and scrolled with its last card cut, while 24 units of the screen stood
/// empty (acceptance run on build 0.1.1197.0, point GV). A window shorter than the
/// work area is still placed a margin from its edge by the caller.
/// </para>
/// <para>
/// Whether the window is fitted at all is decided by the caller: not while it is
/// maximized, and not on a page other than Home. A window the person resized by hand
/// is only made larger, never smaller, and the size chosen here becomes the smallest
/// the window may be given (decision 181, <see cref="SmallestWindowSize"/>).
/// </para>
/// </remarks>
public static class HomeWindowFit
{
    /// <summary>The width while Home is shown at Text size 100%, in the units a person sees.</summary>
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
    /// <param name="textScaleFactor">Windows' Text size as a factor: 1 for 100%, 2 for 200%.</param>
    /// <param name="smallestSize">The smallest size the window may have (<see cref="SmallestWindowSize"/>), in pixels.</param>
    /// <param name="workAreaWidth">The width of the work area, in pixels. Zero or less when it is not known.</param>
    /// <param name="workAreaHeight">The height of the work area, in pixels. Zero or less when it is not known.</param>
    /// <param name="margin">The usual margin between the window and the edge of the work area, in pixels. It limits the width only.</param>
    public static WindowSizeInPixels Choose(
        int currentWindowHeight,
        double heightTheContentLacks,
        double displayScale,
        double textScaleFactor,
        WindowSizeInPixels smallestSize,
        int workAreaWidth,
        int workAreaHeight,
        int margin)
    {
        double scaleUsed = displayScale > 0 && double.IsFinite(displayScale) ? displayScale : 1.0;
        double lackUsed = double.IsFinite(heightTheContentLacks) ? heightTheContentLacks : 0;

        // The width grows with Text size, so that the same words fit on a line. A
        // factor Windows cannot report (it offers 100% to 225%) counts as 100%.
        double textScaleUsed = double.IsFinite(textScaleFactor) && textScaleFactor >= 1.0 ? Math.Min(textScaleFactor, 2.25) : 1.0;
        int width = (int)Math.Round(WidthInUnits * textScaleUsed * scaleUsed);
        if (workAreaWidth > 0)
        {
            width = Math.Min(width, workAreaWidth - (2 * Math.Max(0, margin)));
        }

        // The smallest width wins over the work area's limit: the smallest size already
        // fits the work area.
        width = Math.Max(width, smallestSize.Width);

        // Rounded up, so that the last pixel of the last card is never under the edge.
        int height = currentWindowHeight + (int)Math.Ceiling(lackUsed * scaleUsed);
        if (workAreaHeight > 0)
        {
            height = Math.Min(height, workAreaHeight);
        }

        // The smallest height wins over the work area's limit: the smallest size already
        // fits the work area.
        height = Math.Max(height, smallestSize.Height);
        return new WindowSizeInPixels(width, height);
    }
}
