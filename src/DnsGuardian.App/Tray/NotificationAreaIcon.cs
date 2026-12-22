using DnsGuardian.Core.NotificationArea;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Controls;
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
/// Interaction: a left click opens the window at once, at the corner of the screen where
/// the icon is, and so do Enter and Space when the icon has the keyboard focus. A
/// double-click is two left clicks: the second finds the window open and only brings it
/// forward. A right click, the context-menu key and Shift+F10 show the menu. Until 2026-12-09
/// a left click waited for a possible double-click and then showed the menu,
/// which on the owner's PC looked like nothing happening.
/// </para>
/// <para>
/// Nothing here changes DNS. The menu's one action item opens the window at the place
/// where that change is confirmed.
/// </para>
/// <para>
/// Each menu item has a tooltip. A Windows menu has none of its own, so while the menu is
/// open this shows one ordinary Windows tooltip beside the item that is highlighted, by
/// the pointer or by the arrow keys. A screen reader reads the items' names and not the
/// tooltips: the annotation Windows documents for menu items
/// (<c>IAccPropServices::SetHmenuPropStr</c>) was tried on build 0.1.709.0 and was not
/// passed on to a reader of the menu, so it is not used. The window says the same before
/// any change.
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
    private const nuint ExitMenuCommand = 2;
    private const nuint ActionMenuCommand = 4;
    private const nuint MenuTooltipToolIdentifier = 1;

    // "The icon was activated with the keyboard": NIN_SELECT (WM_USER) with the
    // keyboard flag (1), which the Windows headers define only as a macro.
    private const uint IconSelectedByKeyboard = 0x0401;

    // In the units a person sees; multiplied by the display scale where used.
    private const int MenuTooltipMaximumWidth = 300;
    private const int MenuTooltipGap = 4;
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
    private string tooltipText;

    // True when Windows accepted the current style of icon messages, in which it says
    // where the icon was clicked and reports the keyboard separately from the mouse.
    private bool usesCurrentMessageStyle;


    // The tooltip of each item of the menu that is open, by the item's place in the menu
    // (a separator has none), and the menu itself. Empty and null while no menu is open.
    private readonly List<string?> openMenuItemTooltips = [];
    private HMENU openMenuHandle;
    private DestroyMenuSafeHandle? openMenuSafeHandle;
    private HWND menuTooltipWindowHandle;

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

        AddIcon();
    }

    /// <summary>The user selected a notification. The window opens as it does from the Start menu.</summary>
    internal event EventHandler? OpenRequested;

    /// <summary>
    /// The user asked for the window from the icon or its menu. The window opens at the
    /// corner of the screen where the icon is (<see cref="FindIconRectangle"/>).
    /// </summary>
    internal event EventHandler<OpenAtIconEventArgs>? OpenAtIconRequested;

    /// <summary>
    /// The user chose <c>Use Windows Defaults…</c> in the menu. The window opens and asks its
    /// question; this changes nothing by itself.
    /// </summary>
    internal event EventHandler? UseAutomaticDnsQuestionRequested;

    /// <summary>The user asked to exit DNS Guardian completely.</summary>
    internal event EventHandler? ExitRequested;

    /// <summary>
    /// Asked each time the menu is shown: which action item it holds, from what the
    /// window offers at that moment. Without it the menu has no action item.
    /// </summary>
    internal Func<NotificationAreaMenuAction>? ChooseMenuAction { get; set; }

    /// <summary>
    /// Where the icon is on the screen, or null when Windows does not say. For an icon in
    /// the overflow, Windows gives the place of the overflow.
    /// </summary>
    internal ScreenRectangle? FindIconRectangle()
    {
        NOTIFYICONIDENTIFIER iconIdentifier = new()
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
            hWnd = ownerWindowHandle,
            uID = IconIdentifier,
        };

        return PInvoke.Shell_NotifyIconGetRect(iconIdentifier, out RECT iconRectangle).Succeeded
            ? new ScreenRectangle(iconRectangle.left, iconRectangle.top, iconRectangle.Width, iconRectangle.Height)
            : null;
    }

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

        // Without an explicit removal the icon lingers until the pointer moves over it.
        NOTIFYICONDATAW iconData = CreateIconData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, iconData);
        PInvoke.RemoveWindowSubclass(ownerWindowHandle, windowMessageHandler, WindowSubclassIdentifier);
        if (!menuTooltipWindowHandle.IsNull)
        {
            PInvoke.DestroyWindow(menuTooltipWindowHandle);
        }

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
            // NIF_SHOWTIP: with the current style of icon messages Windows shows the
            // tooltip only when asked to.
            uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP,
            uCallbackMessage = IconCallbackMessage,
            hIcon = iconHandle,
        };
        // The tooltip field holds 127 characters plus a terminator.
        iconData.szTip = tooltipText.Length > MaximumTooltipLength ? tooltipText[..MaximumTooltipLength] : tooltipText;
        return iconData;
    }

    /// <summary>
    /// Adds the icon and asks for the current style of icon messages. Without that style
    /// Windows reports Enter and Space on the icon as mouse clicks, and does not say
    /// where the icon is when the menu is asked for by keyboard.
    /// </summary>
    private void AddIcon()
    {
        AddOrUpdateIcon(NOTIFY_ICON_MESSAGE.NIM_ADD);

        NOTIFYICONDATAW iconData = CreateIconData();
        iconData.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        usesCurrentMessageStyle = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, iconData);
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
            // The event is in the low word of lParam in both styles. In the current
            // style wParam holds where on the screen the icon was clicked, or where the
            // icon is when the keyboard was used.
            System.Drawing.Point eventPosition;
            if (usesCurrentMessageStyle)
            {
                eventPosition = new System.Drawing.Point(
                    unchecked((short)(wParam.Value & 0xFFFF)),
                    unchecked((short)((wParam.Value >> 16) & 0xFFFF)));
            }
            else
            {
                PInvoke.GetCursorPos(out eventPosition);
            }

            HandleIconEvent((uint)(lParam.Value & 0xFFFF), eventPosition);
            return new LRESULT(0);
        }

        if (message == taskbarCreatedMessage)
        {
            AddIcon();
        }

        // Sent to the menu's owner while the menu is open, each time another item is
        // highlighted by the pointer or the arrow keys, and when the menu closes.
        if (message == PInvoke.WM_MENUSELECT)
        {
            ShowTooltipOfHighlightedMenuItem(wParam, lParam);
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

    private void HandleIconEvent(uint iconEvent, System.Drawing.Point eventPosition)
    {
        switch (iconEvent)
        {
            case PInvoke.WM_LBUTTONUP:
                // At once: a click that shows nothing makes the icon look dead. The
                // second click of a double-click arrives here as well and finds the
                // window open, so it only brings it forward. It may also land on the
                // window itself, when the icon was in the overflow and the window opened
                // under the pointer; the window is told, and ignores that one click.
                OpenAtIconRequested?.Invoke(this, new OpenAtIconEventArgs(MayBeFollowedByASecondClick: true));
                break;

            case IconSelectedByKeyboard:
                // Enter or Space with the icon focused. Windows sends this twice for
                // Enter; the second finds the window open.
                OpenAtIconRequested?.Invoke(this, new OpenAtIconEventArgs(MayBeFollowedByASecondClick: false));
                break;

            case PInvoke.WM_CONTEXTMENU:
                // A right click, the context-menu key or Shift+F10, in the current style.
                ShowContextMenu(eventPosition);
                break;

            case PInvoke.WM_RBUTTONUP:
                // In the current style WM_CONTEXTMENU follows, and shows the menu.
                if (!usesCurrentMessageStyle)
                {
                    ShowContextMenu(eventPosition);
                }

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
        openMenuItemTooltips.Clear();

        // The first item is the state in words, so the menu answers the question the icon
        // raises. Selecting it opens the window; it is shown as the default because that
        // is also what a click on the icon does. Nothing in this menu can change DNS.
        // An ampersand gives an item an access key, so one inside a provider's name is
        // doubled to be shown as itself.
        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_STRING, OpenMenuCommand, stateLine.Replace("&", "&&", StringComparison.Ordinal));
        openMenuItemTooltips.Add(NotificationAreaMenu.StateLineTooltip);

        // An action that does not apply is left out, not greyed out.
        NotificationAreaMenuAction menuActionShown = ChooseMenuAction?.Invoke() ?? NotificationAreaMenuAction.None;
        if (NotificationAreaMenu.DescribeLabel(menuActionShown) is string actionLabel)
        {
            PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_STRING, ActionMenuCommand, actionLabel);
            openMenuItemTooltips.Add(NotificationAreaMenu.DescribeTooltip(menuActionShown));
        }

        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
        openMenuItemTooltips.Add(null);
        PInvoke.AppendMenu(menuHandle, MENU_ITEM_FLAGS.MF_STRING, ExitMenuCommand, NotificationAreaMenu.ExitLabel);
        openMenuItemTooltips.Add(NotificationAreaMenu.ExitTooltip);
        PInvoke.SetMenuDefaultItem(menuHandle, (uint)OpenMenuCommand, 0);

        openMenuHandle = new HMENU(menuHandle.DangerousGetHandle());
        openMenuSafeHandle = menuHandle;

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

        HideMenuTooltip();
        openMenuHandle = HMENU.Null;
        openMenuSafeHandle = null;
        openMenuItemTooltips.Clear();

        if ((nuint)selectedCommand.Value == OpenMenuCommand)
        {
            OpenAtIconRequested?.Invoke(this, new OpenAtIconEventArgs(MayBeFollowedByASecondClick: false));
        }
        else if ((nuint)selectedCommand.Value == ActionMenuCommand && menuActionShown == NotificationAreaMenuAction.UseQuad9)
        {
            // Home is where Secure my DNS and its two lines are. Nothing is chosen for the person.
            OpenAtIconRequested?.Invoke(this, new OpenAtIconEventArgs(MayBeFollowedByASecondClick: false));
        }
        else if ((nuint)selectedCommand.Value == ActionMenuCommand && menuActionShown == NotificationAreaMenuAction.UseAutomaticDns)
        {
            UseAutomaticDnsQuestionRequested?.Invoke(this, EventArgs.Empty);
        }
        else if ((nuint)selectedCommand.Value == ExitMenuCommand)
        {
            ExitRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Shows the tooltip of the menu item that has just been highlighted, beside the
    /// menu, or hides it when the highlight is on a separator or the menu has closed.
    /// </summary>
    private unsafe void ShowTooltipOfHighlightedMenuItem(WPARAM wParam, LPARAM lParam)
    {
        uint highlightedCommand = (uint)(wParam.Value & 0xFFFF);
        uint itemFlags = (uint)((wParam.Value >> 16) & 0xFFFF);
        bool hasMenuClosed = itemFlags == 0xFFFF && lParam.Value == 0;
        if (hasMenuClosed || openMenuHandle.IsNull || lParam.Value != (nint)openMenuHandle.Value || openMenuSafeHandle is null)
        {
            HideMenuTooltip();
            return;
        }

        int itemIndex = FindOpenMenuItemIndex(highlightedCommand, itemFlags);
        if (itemIndex < 0
            || openMenuItemTooltips[itemIndex] is not string itemTooltip
            || !PInvoke.GetMenuItemRect(HWND.Null, openMenuSafeHandle, (uint)itemIndex, out RECT itemRectangle))
        {
            HideMenuTooltip();
            return;
        }

        if (menuTooltipWindowHandle.IsNull && !CreateMenuTooltipWindow())
        {
            return;
        }

        double displayScale = PInvoke.GetDpiForWindow(menuTooltipWindowHandle) / 96.0;
        fixed (char* itemTooltipPointer = itemTooltip)
        {
            TTTOOLINFOW tool = CreateMenuTooltipTool();
            tool.lpszText = itemTooltipPointer;
            PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_SETMAXTIPWIDTH, 0, (nint)(MenuTooltipMaximumWidth * displayScale));
            PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_UPDATETIPTEXTW, 0, (nint)(&tool));

            // Placed, shown, and placed again: the control only knows the size of the
            // new text for certain once it has shown it (on build 0.1.707.0 the first
            // tooltip of a menu was measured as empty and lay over the menu).
            PlaceMenuTooltipBeside(itemRectangle, &tool, displayScale);
            PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_TRACKACTIVATE, 1, (nint)(&tool));
            PlaceMenuTooltipBeside(itemRectangle, &tool, displayScale);
        }

        // A menu is above every ordinary window, so the tooltip is put above it. It is
        // never activated: the menu would close.
        PInvoke.SetWindowPos(
            menuTooltipWindowHandle,
            new HWND(-1),
            0,
            0,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Puts the tooltip beside the menu item: to its left, where there is room on the
    /// monitor, because the menu of an icon at the right end of the taskbar has no room
    /// to its right.
    /// </summary>
    private unsafe void PlaceMenuTooltipBeside(RECT itemRectangle, TTTOOLINFOW* tool, double displayScale)
    {
        nint bubbleSize = PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_GETBUBBLESIZE, 0, (nint)tool).Value;
        int bubbleWidth = (int)(bubbleSize & 0xFFFF);
        int gap = (int)(MenuTooltipGap * displayScale);
        int tooltipLeft = itemRectangle.left - gap - bubbleWidth;
        MONITORINFO monitorInformation = new() { cbSize = (uint)sizeof(MONITORINFO) };
        HMONITOR monitor = PInvoke.MonitorFromPoint(new System.Drawing.Point(itemRectangle.left, itemRectangle.top), MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (PInvoke.GetMonitorInfo(monitor, ref monitorInformation) && tooltipLeft < monitorInformation.rcMonitor.left)
        {
            tooltipLeft = itemRectangle.right + gap;
        }

        // The position is two 16-bit numbers in one value, each of which may be negative
        // on a monitor left of or above the main one.
        nint position = (nint)(((uint)(ushort)(short)itemRectangle.top << 16) | (ushort)(short)tooltipLeft);
        PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_TRACKPOSITION, 0, position);
    }

    /// <summary>
    /// The place in the open menu of the highlighted item. Windows names the item by its
    /// command, and a separator by nothing, so the place is found from the command.
    /// </summary>
    private int FindOpenMenuItemIndex(uint highlightedCommand, uint itemFlags)
    {
        if ((itemFlags & (uint)MENU_ITEM_FLAGS.MF_SEPARATOR) != 0)
        {
            return -1;
        }

        // The order ShowContextMenu appends in: the state line, the action when there is
        // one, the separator, Exit.
        bool hasActionItem = openMenuItemTooltips.Count == 4;
        return (nuint)highlightedCommand switch
        {
            OpenMenuCommand => 0,
            ActionMenuCommand when hasActionItem => 1,
            ExitMenuCommand => openMenuItemTooltips.Count - 1,
            _ => -1,
        };
    }

    private unsafe void HideMenuTooltip()
    {
        if (!menuTooltipWindowHandle.IsNull)
        {
            TTTOOLINFOW tool = CreateMenuTooltipTool();
            PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_TRACKACTIVATE, 0, (nint)(&tool));
        }
    }

    /// <summary>
    /// Creates the one tooltip window used for the menu's items: the ordinary Windows
    /// tooltip control, placed by this class instead of following a control.
    /// </summary>
    private unsafe bool CreateMenuTooltipWindow()
    {
        menuTooltipWindowHandle = PInvoke.CreateWindowEx(
            WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
            PInvoke.TOOLTIPS_CLASS,
            null,
            WINDOW_STYLE.WS_POPUP | (WINDOW_STYLE)(PInvoke.TTS_NOPREFIX | PInvoke.TTS_ALWAYSTIP),
            0,
            0,
            0,
            0,
            ownerWindowHandle,
            null,
            null,
            null);
        if (menuTooltipWindowHandle.IsNull)
        {
            return false;
        }

        fixed (char* emptyText = string.Empty)
        {
            TTTOOLINFOW tool = CreateMenuTooltipTool();
            tool.lpszText = emptyText;
            if (PInvoke.SendMessage(menuTooltipWindowHandle, PInvoke.TTM_ADDTOOLW, 0, (nint)(&tool)).Value == 0)
            {
                // Every later message names this tool, so without it there is no tooltip.
                PInvoke.DestroyWindow(menuTooltipWindowHandle);
                menuTooltipWindowHandle = HWND.Null;
                return false;
            }
        }

        return true;
    }

    private unsafe TTTOOLINFOW CreateMenuTooltipTool()
    {
        return new TTTOOLINFOW
        {
            // Without the last field, which older versions of the tooltip control do
            // not know and refuse.
            cbSize = (uint)(sizeof(TTTOOLINFOW) - sizeof(void*)),
            uFlags = TOOLTIP_FLAGS.TTF_TRACK | TOOLTIP_FLAGS.TTF_ABSOLUTE,
            hwnd = ownerWindowHandle,
            uId = MenuTooltipToolIdentifier,
        };
    }
}

/// <summary>How the window was asked for from the notification-area icon.</summary>
/// <param name="MayBeFollowedByASecondClick">True for a left click on the icon, which may be the first half of a double-click.</param>
internal sealed record OpenAtIconEventArgs(bool MayBeFollowedByASecondClick);
