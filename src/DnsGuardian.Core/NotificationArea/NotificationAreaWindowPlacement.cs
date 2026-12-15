namespace DnsGuardian.Core.NotificationArea;

/// <summary>A rectangle on the screen, in the pixels Windows counts in.</summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct ScreenRectangle(int Left, int Top, int Width, int Height)
{
    /// <summary>The first pixel column to the right of the rectangle.</summary>
    public int Right => Left + Width;

    /// <summary>The first pixel row below the rectangle.</summary>
    public int Bottom => Top + Height;

    /// <summary>True when the point is inside the rectangle.</summary>
    public bool Contains(int x, int y)
    {
        return x >= Left && x < Right && y >= Top && y < Bottom;
    }
}

/// <summary>
/// Works out where the window goes when it is opened from the notification-area icon:
/// at the corner of the screen where the icon is. Arithmetic only.
/// </summary>
public static class NotificationAreaWindowPlacement
{
    /// <summary>
    /// Places the window in the corner of the work area that is nearest to the icon, a
    /// margin away from the work area's edges. The work area is the screen without the
    /// taskbar, so the window never runs under the taskbar or off the screen: when it is
    /// larger than the work area allows, it is made smaller. A window that needs more
    /// height than the margins above and below leave takes it from them, up to the
    /// work area's whole height (<see cref="DnsGuardian.Core.Windowing.HomeWindowFit"/>).
    /// </summary>
    /// <param name="workArea">The work area of the monitor that holds the icon.</param>
    /// <param name="iconCenterX">The middle of the icon, across.</param>
    /// <param name="iconCenterY">The middle of the icon, down.</param>
    /// <param name="windowWidth">The window's width now.</param>
    /// <param name="windowHeight">The window's height now.</param>
    /// <param name="margin">The space kept between the window and the edges of the work area.</param>
    public static ScreenRectangle PlaceAtIconCorner(
        ScreenRectangle workArea,
        int iconCenterX,
        int iconCenterY,
        int windowWidth,
        int windowHeight,
        int margin)
    {
        // On a work area too small for any margin, the margin is given up, not the fit.
        int marginUsed = workArea.Width > 2 * margin && workArea.Height > 2 * margin ? Math.Max(0, margin) : 0;
        int width = Math.Min(windowWidth, workArea.Width - (2 * marginUsed));
        int height = Math.Min(windowHeight, workArea.Height);

        // What the window leaves of the work area's height is shared above and below it.
        int marginAboveAndBelow = Math.Min(marginUsed, (workArea.Height - height) / 2);

        bool isIconInRightHalf = iconCenterX >= workArea.Left + (workArea.Width / 2);
        bool isIconInLowerHalf = iconCenterY >= workArea.Top + (workArea.Height / 2);

        int left = isIconInRightHalf ? workArea.Right - marginUsed - width : workArea.Left + marginUsed;
        int top = isIconInLowerHalf ? workArea.Bottom - marginAboveAndBelow - height : workArea.Top + marginAboveAndBelow;
        return new ScreenRectangle(left, top, width, height);
    }
}
