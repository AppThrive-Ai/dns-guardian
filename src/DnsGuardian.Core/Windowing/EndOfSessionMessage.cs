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

    /// <summary>The flag in WM_ENDSESSION's second parameter that says "this app is being closed", as for an update of its package (ENDSESSION_CLOSEAPP, winuser.h).</summary>
    public const long CloseTheAppFlag = 0x00000001;

    /// <summary>The flag that says the app may be ended by force if it does not end (ENDSESSION_CRITICAL).</summary>
    public const long CriticalFlag = 0x40000000;

    /// <summary>The flag that says the person is signing out (ENDSESSION_LOGOFF).</summary>
    public const long SignOutFlag = 0x80000000;

    /// <summary>
    /// The longest the app stays, after Windows said it is ending it, to let a DNS change
    /// that is waiting for its check end by itself.
    /// </summary>
    /// <remarks>
    /// Before decision 123, Windows was seen to wait about half a minute at an update
    /// before it ended the app by force and recorded it as hung. A change was usually
    /// decided about ten seconds after it was applied, and since decision 127 a provider
    /// after about four. Twenty seconds leaves room on both sides; when they are over the app ends, and the helper puts the change back.
    /// </remarks>
    public static readonly TimeSpan LongestWaitForARunningDnsChange = TimeSpan.FromSeconds(20);

    /// <summary>
    /// True when the message says Windows is ending only this app, as it does to update
    /// or remove its package, and not the whole session. Only then may the app stay a
    /// little longer to let a DNS change that waits for its check end
    /// (<see cref="LongestWaitForARunningDnsChange"/>).
    /// </summary>
    /// <remarks>
    /// At a sign-out, a restart or a shutdown the app ends at once, as before: Windows
    /// gives an app a few seconds there and then shows the person a screen that names the
    /// app as what holds them up. Windows ends the helper with the session too, so a
    /// change cut short that way stays in place, unchecked; the app says so at its next
    /// start (<see cref="DnsGuardian.Core.DnsChange.UncheckedChangeFinding.InPlace"/>).
    /// A message with no flag at all is a shutdown or restart.
    /// </remarks>
    /// <param name="messageNumber">The window message's number.</param>
    /// <param name="firstParameter">The message's wParam.</param>
    /// <param name="secondParameter">The message's lParam.</param>
    public static bool MeansWindowsIsEndingOnlyThisApp(uint messageNumber, nuint firstParameter, nint secondParameter)
    {
        long flags = secondParameter & 0xFFFFFFFFL;
        return MeansWindowsIsEndingTheApp(messageNumber, firstParameter)
            && (flags & CloseTheAppFlag) != 0
            && (flags & (SignOutFlag | CriticalFlag)) == 0;
    }
}
