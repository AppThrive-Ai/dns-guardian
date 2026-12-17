namespace DnsGuardian.Core.Windowing;

/// <summary>
/// Decides which page the window shows when something asks it to come forward.
/// </summary>
public static class WindowOpeningPage
{
    /// <summary>
    /// True when the window should go to Home; false when it keeps the page it shows.
    /// </summary>
    /// <param name="isRelaunch">True when the person started DNS Guardian again (from Start, a shortcut or a command) and Windows handed that start to the running copy. False for the tray icon and a notification, which always open Home (decision 38).</param>
    /// <param name="windowWasHidden">True when the window was hidden in the notification area. A minimized window is not hidden.</param>
    /// <param name="isDnsChangeRunning">True while a DNS change is running: its page stays so that its result is not missed.</param>
    public static bool ShouldShowHome(bool isRelaunch, bool windowWasHidden, bool isDnsChangeRunning)
    {
        if (isDnsChangeRunning)
        {
            return false;
        }

        return windowWasHidden || !isRelaunch;
    }
}
