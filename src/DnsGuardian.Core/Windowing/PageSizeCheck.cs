namespace DnsGuardian.Core.Windowing;

/// <summary>
/// Tells whether the page has the size of the window it is shown in. Arithmetic only.
/// </summary>
/// <remarks>
/// <para>
/// Windows keeps a window's content in a window of its own inside it, and resizes
/// that one when the outer window is resized. When the app resizes its window twice
/// within a tenth of a second, as it does after Text size changes (first for the new
/// width, then for the height the content has at that width), the content's window
/// sometimes follows the first size only. The page then keeps the old size inside
/// the new window: cut at the right, or with an empty band, until the window is
/// resized again (acceptance run on build 0.1.1202.0, draft 44; on the developer's
/// guest 4 of 18 changes of Text size, with the sizes below). The app cannot prevent
/// that; it checks after each resize of its own and resizes once more where the page
/// did not follow (MainWindow).
/// </para>
/// <para>
/// A page that has followed is as wide as the window's client area and as tall, less
/// the one or two pixels of the window's upper edge (seen: 752 by 721 against 752 by
/// 720). Anything further off has not followed.
/// </para>
/// </remarks>
public static class PageSizeCheck
{
    /// <summary>The most pixels the page may be lower than the window's client area and still have followed it.</summary>
    public const int MostPixelsThePageIsLowerThanTheWindow = 2;

    /// <summary>True when the page has not the size of the window's client area.</summary>
    /// <param name="clientWidth">The width of the window's client area, in pixels.</param>
    /// <param name="clientHeight">The height of the window's client area, in pixels.</param>
    /// <param name="pageWidth">The page's width, in the units a person sees.</param>
    /// <param name="pageHeight">The page's height, in the units a person sees.</param>
    /// <param name="displayScale">How many pixels one such unit is: 1 for 100%, 1.5 for 150%.</param>
    public static bool HasThePageNotFollowedTheWindow(int clientWidth, int clientHeight, double pageWidth, double pageHeight, double displayScale)
    {
        // Sizes that say nothing: a window not yet shown, or a scale Windows cannot have.
        if (clientWidth <= 0 || clientHeight <= 0 || pageWidth <= 0 || pageHeight <= 0 || !double.IsFinite(displayScale) || displayScale <= 0)
        {
            return false;
        }

        int pageWidthInPixels = (int)Math.Round(pageWidth * displayScale);
        int pageHeightInPixels = (int)Math.Round(pageHeight * displayScale);
        int pixelsNarrowerOrWider = Math.Abs(clientWidth - pageWidthInPixels);
        int pixelsLower = clientHeight - pageHeightInPixels;
        return pixelsNarrowerOrWider > 1 || pixelsLower < 0 || pixelsLower > MostPixelsThePageIsLowerThanTheWindow;
    }
}
