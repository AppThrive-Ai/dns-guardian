namespace DnsGuardian.Core.Windowing;

/// <summary>
/// Tells when Windows is ending the app, from the window messages it sends for that.
/// </summary>
/// <remarks>
/// <para>
/// Windows sends a window WM_ENDSESSION with "yes, it is ending" when the person signs
/// out, when Windows shuts down or restarts, and when Windows closes the app to update
/// or remove its package. In the last case the app must end by itself: Windows waits
/// about half a minute, then ends it by force and records an "Application Hang" (seen on
/// build 0.1.1148.0 at an update, and reproduced on 2026-12-12).
/// </para>
/// <para>
/// A close request (WM_CLOSE) is not such a sign. The window's own Close button leads
/// to the same message, and for it the app goes to the notification area and keeps
/// running. Task Manager's "End task" was seen to send the "close" command of the
/// window's system menu and then that message (2026-12-12), which is what Alt+F4 does
/// too, so it cannot be told from a person closing the window; Task Manager then ends
/// the app by force.
/// </para>
/// </remarks>
public static class EndOfSessionMessage
{
    /// <summary>The number of the message WM_ENDSESSION (winuser.h).</summary>
    public const uint EndSessionMessageNumber = 0x0016;

    /// <summary>
    /// True when the message says that Windows is ending the app now: WM_ENDSESSION whose
    /// first parameter is not zero. With zero, an end that was asked about is called off
    /// and the app goes on.
    /// </summary>
    /// <param name="messageNumber">The window message's number.</param>
    /// <param name="firstParameter">The message's wParam.</param>
    public static bool MeansWindowsIsEndingTheApp(uint messageNumber, nuint firstParameter) =>
        messageNumber == EndSessionMessageNumber && firstParameter != 0;
}
