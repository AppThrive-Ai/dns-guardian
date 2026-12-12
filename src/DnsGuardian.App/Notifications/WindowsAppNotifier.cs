using System.Runtime.InteropServices;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace DnsGuardian.App.Notifications;

/// <summary>
/// Shows notifications as Windows app notifications, which stay in the Windows notification
/// center after they leave the screen. Selecting one, there or on screen, raises
/// <see cref="OpenRequested"/>.
/// </summary>
/// <remarks>
/// A notification from the tray icon (<c>Shell_NotifyIcon</c>) is on screen for a few seconds
/// and is then gone: Windows does not keep it in the notification center. Someone away from
/// the PC when DNS stopped being secured would never see it. That is why this class exists.
/// A notification only informs. Nothing in it can change DNS; its button and its body both
/// only open the window.
/// </remarks>
internal sealed class WindowsAppNotifier
{
    /// <summary>The group all notifications about blocked names share in the notification center.</summary>
    private const string BlockedNamesGroup = "blocked-by-quad9";

    private readonly bool isRegistered;

    /// <summary>
    /// Registers with Windows so that a selected notification reaches this process. Must be
    /// created before the app reads how it was started, as Windows requires.
    /// </summary>
    internal WindowsAppNotifier()
    {
        try
        {
            if (!AppNotificationManager.IsSupported())
            {
                return;
            }

            AppNotificationManager.Default.NotificationInvoked += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
            AppNotificationManager.Default.Register();
            isRegistered = true;
        }
        catch (Exception registrationException) when (registrationException is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            // Without registration the app falls back to the tray icon's notification.
            isRegistered = false;
        }
    }

    /// <summary>
    /// Raised, on a thread that is not the window's, when the user selects a notification
    /// or its button.
    /// </summary>
    internal event EventHandler? OpenRequested;

    /// <summary>
    /// Shows a notification. Returns false when Windows did not take it, so that the caller
    /// can show it another way.
    /// </summary>
    /// <param name="title">A few words that state what happened.</param>
    /// <param name="message">One or two sentences.</param>
    /// <param name="stateIconName">
    /// The state mark to show beside the text, such as "StateSecured", so that the state
    /// is not carried by words alone; null for none. The image comes from the app's own
    /// package, drawn for a light or a dark notification like the tray icon.
    /// </param>
    internal bool TryShow(string title, string message, string? stateIconName)
    {
        if (!isRegistered)
        {
            return false;
        }

        try
        {
            AppNotificationBuilder notificationBuilder = new AppNotificationBuilder()
                .AddText(title)
                .AddText(message)
                .AddButton(new AppNotificationButton("Open DNS Guardian").AddArgument("action", "open"));

            if (stateIconName is not null)
            {
                // Notifications are drawn by Windows in its own light or dark mode, the
                // same one the taskbar follows.
                string themeSuffix = Tray.TaskbarTheme.IsLight() ? Tray.TaskbarTheme.LightTaskbarFileNameSuffix : string.Empty;
                notificationBuilder.SetAppLogoOverride(new Uri($"ms-appx:///Assets/{stateIconName}{themeSuffix}Notification.png"));
            }

            AppNotificationManager.Default.Show(notificationBuilder.BuildNotification());
            return true;
        }
        catch (Exception showException) when (showException is COMException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Shows, or quietly brings up to date, the notification that Quad9 blocked a name.
    /// Returns false when Windows did not take it.
    /// </summary>
    /// <remarks>
    /// The text is plain text. Windows draws a notification's text as it is given and
    /// makes no link of a name in it; the only thing that can be selected is the
    /// notification itself and its button, which open DNS Guardian.
    /// </remarks>
    /// <param name="title">A few words that state what happened.</param>
    /// <param name="message">The name, how often, and Quad9's own words when it sent any.</param>
    /// <param name="tag">Names this notification: one with the same tag is replaced, not added to.</param>
    /// <param name="isQuietUpdate">True to replace the earlier one in the notification center without a pop-up or a sound.</param>
    /// <param name="stateIconName">The state mark to show beside the text, or null.</param>
    internal bool TryShowBlockedName(string title, string message, string tag, bool isQuietUpdate, string? stateIconName)
    {
        if (!isRegistered)
        {
            return false;
        }

        try
        {
            AppNotificationBuilder notificationBuilder = new AppNotificationBuilder()
                .AddText(title)
                .AddText(message)
                .SetTag(tag)
                .SetGroup(BlockedNamesGroup)
                .AddButton(new AppNotificationButton("Open DNS Guardian").AddArgument("action", "open"));
            if (isQuietUpdate)
            {
                notificationBuilder.MuteAudio();
            }

            if (stateIconName is not null)
            {
                string themeSuffix = Tray.TaskbarTheme.IsLight() ? Tray.TaskbarTheme.LightTaskbarFileNameSuffix : string.Empty;
                notificationBuilder.SetAppLogoOverride(new Uri($"ms-appx:///Assets/{stateIconName}{themeSuffix}Notification.png"));
            }

            AppNotification notification = notificationBuilder.BuildNotification();
            notification.SuppressDisplay = isQuietUpdate;
            AppNotificationManager.Default.Show(notification);
            return true;
        }
        catch (Exception showException) when (showException is COMException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Tells Windows this process no longer answers selected notifications.</summary>
    internal void Unregister()
    {
        if (!isRegistered)
        {
            return;
        }

        try
        {
            AppNotificationManager.Default.Unregister();
        }
        catch (COMException)
        {
            // The process is exiting. There is nothing useful to do about it.
        }
    }
}
