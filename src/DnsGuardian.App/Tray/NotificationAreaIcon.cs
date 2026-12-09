using Microsoft.UI.Dispatching;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace DnsGuardian.App.Tray;

/// <summary>
/// The DNS Guardian icon in the Windows notification area (system tray) and its menu.
/// </summary>
/// <remarks>
/// <para>
/// WinUI 3 and the Windows App SDK have no notification-area API, so this uses the Win32
/// <c>Shell_NotifyIcon</c> function and a genuine Win32 popup menu.
/// </para>
/// <para>
/// The icon and menu are owned by a dedicated hidden top-level window, not by the app's main
/// window and not by a message-only window. Windows only shows and dismisses a tray menu
/// correctly when its owner is the foreground window, and a message-only window can never be
/// the foreground window.
/// </para>
/// <para>
/// Interaction: a left or right click opens the menu; a double-click opens DNS Guardian.
/// </para>
/// <para>
/// Notifications are shown through the same icon. Windows presents them as ordinary
/// notifications and applies the user's Do Not Disturb settings to them. Selecting one opens
/// DNS Guardian; it can do nothing else.
/// </para>
/// </remarks>
internal sealed class NotificationAreaIcon : IDisposable
{
    private const uint IconIdentifier = 1;
    private const uint IconCallbackMessage = PInvoke.WM_APP + 1;
    private const nuint WindowSubclassIdentifier = 1;
    private const nuint OpenMenuCommand = 1;
    private const nuint CheckAgainMenuCommand = 3;
    private const nuint ExitMenuCommand = 2;
    private const int MaximumTooltipLength = 127;
    private const int MaximumNotificationTitleLength = 63;
    private const int MaximumNotificationMessageLength = 255;

    private readonly HWND ownerWindowHandle;
    private readonly SUBCLASSPROC windowMessageHandler;
    private readonly uint taskbarCreatedMessage;
    private HICON iconHandle;

    // The state icon last asked for, kept so that it can be drawn again for the other
    // taskbar theme. Null until the first state is known; the app icon shows until then.
    private string? currentStateIconName;
    private readonly DispatcherQueueTimer pendingLeftClickTimer;
    private System.Drawing.Point pendingLeftClickPosition;
    private bool ignoreNextLeftButtonUp;
    private string tooltipText;

    // The first item of the menu: the state in words. Until the first check it says so.
    private string stateLine = "Checking";
    private bool isDisposed;

    /// <summary>Adds the icon to the notification area. Must be called on the UI thread.</summary>
    /// <param name="tooltipText">Text shown when the pointer rests on the icon. Status must always be available as text, not only as color.</param>
    internal NotificationAreaIcon(string tooltipText)
    {
        this.tooltipText = tooltipText;

        ownerWindowHandle = CreateHiddenOwnerWindow();
        iconHandle = LoadIconFromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

        // The delegate is kept in a field so the garbage collector cannot collect it while
        // Windows still holds a pointer to it.
        windowMessageHandler = HandleWindowMessage;
        PInvoke.SetWindowSubclass(ownerWindowHandle, windowMessageHandler, WindowSubclassIdentifier, 0);

        // Explorer broadcasts this message when it restarts; icons must then be added again.
        taskbarCreatedMessage = PInvoke.RegisterWindowMessage("TaskbarCreated");

        // A left click is also the first half of every double-click. The menu therefore
        // waits for the user's own double-click time before it opens.
        pendingLeftClickTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        pendingLeftClickTimer.Interval = TimeSpan.FromMilliseconds(PInvoke.GetDoubleClickTime());
        pendingLeftClickTimer.IsRepeating = false;
        pendingLeftClickTimer.Tick += (_, _) => ShowContextMenu(pendingLeftClickPosition);

        AddOrUpdateIcon(NOTIFY_ICON_MESSAGE.NIM_ADD);
    }

    /// <summary>The user asked to open the DNS Guardian window.</summary>
    internal event EventHandler? OpenRequested;

    /// <summary>The user asked to exit DNS Guardian completely.</summary>
    internal event EventHandler? ExitRequested;

    /// <summary>The user asked for a fresh check. A check reads Windows and changes nothing.</summary>
    internal event EventHandler? CheckAgainRequested;

    /// <summary>Sets the state in words, shown as the first item of the menu.</summary>
    internal void SetStateLine(string newStateLine)
    {
        stateLine = newStateLine;
    }

    /// <summary>Changes the tooltip, which carries the current status as text.</summary>
    internal void SetTooltipText(string newTooltipText)
    {
        tooltipText = newTooltipText;
        AddOrUpdateIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
    }

    /// <summary>
    /// Changes the icon. The icon shows the state by symbol as well as by color, and the
    /// tooltip always carries the state as text.
    /// </summary>
    /// <remarks>
    /// Each state has two icons: bright colors for a dark taskbar, darker ones for a light
    /// taskbar. The one that suits the taskbar is shown, and it is chosen again when the
    /// person changes the Windows mode.
    /// </remarks>
    /// <param name="stateIconName">The name of a state icon in the app's Assets folder, without ".ico", for example "StateSecured".</param>
    internal void SetIcon(string stateIconName)
    {
        currentStateIconName = stateIconName;
        string iconFileName = TaskbarTheme.IsLight()
            ? $"{stateIconName}{TaskbarTheme.LightTaskbarFileNameSuffix}.ico"
            : $"{stateIconName}.ico";

        HICON newIconHandle = LoadIconFromFile(Path.Combine(AppContext.BaseDirectory, "Assets", iconFileName));
        if (newIconHandle.IsNull)
        {
            // Keep showing the current icon rather than a blank space.
            return;
        }

        HICON previousIconHandle = iconHandle;
        iconHandle = newIconHandle;
        AddOrUpdateIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY);
        PInvoke.DestroyIcon(previousIconHandle);
    }

    /// <summary>
    /// Shows a notification from the icon. Selecting it raises <see cref="OpenRequested"/>.
    /// </summary>
    /// <param name="title">A few words. Windows shows at most 63 characters.</param>
    /// <param name="message">One or two sentences. Windows shows at most 255 characters.</param>
    /// <param name="isWarning">True to show the warning symbol next to the text, false for the information symbol.</param>
    internal void ShowNotification(string title, string message, bool isWarning)
    {
        NOTIFYICONDATAW iconData = CreateIconData();
        iconData.uFlags |= NOTIFY_ICON_DATA_FLAGS.NIF_INFO;
        iconData.szInfoTitle = title.Length > MaximumNotificationTitleLength ? title[..MaximumNotificationTitleLength] : title;
        iconData.szInfo = message.Length > MaximumNotificationMessageLength ? message[..MaximumNotificationMessageLength] : message;

        // NIIF_RESPECT_QUIET_TIME: Windows holds notifications back during the first hour
        // after a new user signs in for the first time. Nothing DNS Guardian reports is
        // urgent enough to break that.
        iconData.dwInfoFlags = (isWarning ? NOTIFY_ICON_INFOTIP_FLAGS.NIIF_WARNING : NOTIFY_ICON_INFOTIP_FLAGS.NIIF_INFO)
            | NOTIFY_ICON_INFOTIP_FLAGS.NIIF_RESPECT_QUIET_TIME;

        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, iconData);
    }

    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;
        pendingLeftClickTimer.Stop();

        // Without an explicit removal the icon lingers until the pointer moves over it.
        NOTIFYICONDATAW iconData = CreateIconData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, iconData);
        PInvoke.RemoveWindowSubclass(ownerWindowHandle, windowMessageHandler, WindowSubclassIdentifier);
        PInvoke.DestroyWindow(ownerWindowHandle);
        PInvoke.DestroyIcon(iconHandle);
    }

    /// <summary>
    /// Creates a top-level window that is never shown. The built-in "STATIC" window class is
    /// used so that no custom window class has to be registered.
    /// </summary>
    private static unsafe HWND CreateHiddenOwnerWindow()
    {
        return PInvoke.CreateWindowEx(
            0,
            "STATIC",
            "DnsGuardian.NotificationAreaOwner",
            WINDOW_STYLE.WS_POPUP,
            0,
            0,
            0,
            0,
            HWND.Null,
            null,
            null,
            null);
    }

    /// <summary>Loads the icon at the size Windows uses for small icons. The caller destroys it.</summary>
    private static unsafe HICON LoadIconFromFile(string iconFilePath)
    {
        fixed (char* iconFilePathPointer = iconFilePath)
        {
            HANDLE loadedImage = PInvoke.LoadImage(
                HINSTANCE.Null,
                iconFilePathPointer,
                GDI_IMAGE_TYPE.IMAGE_ICON,
                PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON),
                PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYSMICON),
                IMAGE_FLAGS.LR_LOADFROMFILE);

            return new HICON(loadedImage.Value);
        }
    }

    private NOTIFYICONDATAW CreateIconData()
    {
        NOTIFYICONDATAW iconData = new()
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NOTIFYICONDATAW>(),
            hWnd = ownerWindowHandle,
            uID = IconIdentifier,
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP,
            uCallbackMessage = IconCallbackMessage,
            hIcon = iconHandle,
        };
        // The tooltip field holds 127 characters plus a terminator.
        iconData.szTip = tooltipText.Length > MaximumTooltipLength ? tooltipText[..MaximumTooltipLength] : tooltipText;
        return iconData;
    }

    private void AddOrUpdateIcon(NOTIFY_ICON_MESSAGE notifyIconMessage)
    {
        NOTIFYICONDATAW iconData = CreateIconData();
        PInvoke.Shell_NotifyIcon(notifyIconMessage, iconData);
    }

    private LRESULT HandleWindowMessage(HWND windowHandle, uint message, WPARAM wParam, LPARAM lParam, nuint subclassIdentifier, nuint referenceData)
    {
        if (message == IconCallbackMessage)
        {
            // For this (classic) callback style the mouse message is in the low word of lParam.
            HandleIconMouseMessage((uint)(lParam.Value & 0xFFFF));
            return new LRESULT(0);
        }

        if (message == taskbarCreatedMessage)
        {
            AddOrUpdateIcon(NOTIFY_ICON_MESSAGE.NIM_ADD);
        }

        // Windows sends this to every top-level window when a setting changes, the light or
        // dark mode among them. It does not say reliably which one, so the icon is simply
        // chosen again: that reads one value and changes nothing when the theme is the same.
        if (message == PInvoke.WM_SETTINGCHANGE && currentStateIconName is not null)
        {
            SetIcon(currentStateIconName);
        }

        return PInvoke.DefSubclassProc(windowHandle, message, wParam, lParam);
    }

    private void HandleIconMouseMessage(uint mouseMessage)
    {
        switch (mouseMessage)
        {
            case PInvoke.WM_RBUTTONUP:
                PInvoke.GetCursorPos(out System.Drawing.Point rightClickPosition);
                ShowContextMenu(rightClickPosition);
                break;

            case PInvoke.WM_LBUTTONUP:
                // A double-click arrives as down, up, double-click, up. The second "up"
                // must not start another pending menu on top of the window just opened.
                if (ignoreNextLeftButtonUp)
                {
                    ignoreNextLeftButtonUp = false;
                    break;
                }

                // Two things are captured now rather than when the timer fires. Windows
                // grants the right to become the foreground window only around the input
                // event itself, and the menu belongs at the icon that was clicked, not
                // wherever the pointer has drifted to since.
                PInvoke.SetForegroundWindow(ownerWindowHandle);
                PInvoke.GetCursorPos(out pendingLeftClickPosition);
                pendingLeftClickTimer.Stop();
                pendingLeftClickTimer.Start();
                break;

            case PInvoke.WM_LBUTTONDBLCLK:
                pendingLeftClickTimer.Stop();
                ignoreNextLeftButtonUp = true;
                OpenRequested?.Invoke(this, EventArgs.Empty);
                break;

            case PInvoke.NIN_BALLOONUSERCLICK:
                // The user selected a notification. It offers one thing: opening the app.
                OpenRequested?.Invoke(this, EventArgs.Empty);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// Shows the menu using the sequence the Windows Shell documentation prescribes: make the
    /// owner the foreground window, track the menu, then post WM_NULL. Skipping the first
    /// step produces a menu that never appears or cannot be dismissed.
    /// </summary>
    private void ShowContextMenu(System.Drawing.Point menuPosition)
    {
        using DestroyMenuSafeHandle menuHandle = PInvoke.CreatePopupMenu_SafeHandle();
        // The first item is the state in words, so the menu answers the question the icon
        // raises. Selecting it opens the window; it is shown as the default because that
        // is also what a click on the icon does. Nothing in this menu can change DNS.
        // An ampersand gives an item an access key, so one inside a provider's name is
        // doubled to be shown as itself.
        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_STRING, OpenMenuCommand, stateLine.Replace("&", "&&", StringComparison.Ordinal));
        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_STRING, CheckAgainMenuCommand, "&Check again");
        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_STRING, ExitMenuCommand, "E&xit");
        PInvoke.SetMenuDefaultItem(menuHandle, (uint)OpenMenuCommand, 0);

        PInvoke.SetForegroundWindow(ownerWindowHandle);

        // TPM_RETURNCMD makes the call return the chosen command, or zero when the user
        // dismissed the menu, which is not an error.
        BOOL selectedCommand = PInvoke.TrackPopupMenuEx(
            menuHandle,
            (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON),
            menuPosition.X,
            menuPosition.Y,
            ownerWindowHandle,
            null);

        PInvoke.PostMessage(ownerWindowHandle, PInvoke.WM_NULL, 0, 0);

        if ((nuint)selectedCommand.Value == OpenMenuCommand)
        {
            OpenRequested?.Invoke(this, EventArgs.Empty);
        }
        else if ((nuint)selectedCommand.Value == CheckAgainMenuCommand)
        {
            CheckAgainRequested?.Invoke(this, EventArgs.Empty);
        }
        else if ((nuint)selectedCommand.Value == ExitMenuCommand)
        {
            ExitRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
