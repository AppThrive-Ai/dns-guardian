using DnsGuardian.App.Notifications;
using DnsGuardian.App.Tray;
using DnsGuardian.Core.Evaluation;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace DnsGuardian.App;

/// <summary>
/// Application lifecycle: one hidden-by-default window plus a notification-area (tray) icon.
/// The process keeps running in the tray when the window is closed.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The tray icon lives for the whole process and is disposed in ExitApplication. A XAML Application object is never disposed by the framework.")]
public partial class App : Application
{
    private MainWindow? mainWindow;
    private NotificationAreaIcon? notificationAreaIcon;
    private WindowsAppNotifier? appNotifier;

    /// <summary>Creates the application object.</summary>
    public App()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Created first: Windows requires the registration before the app reads how it was
        // started (below), or a notification selected while the app was closed is lost.
        appNotifier = new WindowsAppNotifier();

        mainWindow = new MainWindow();
        appNotifier.OpenRequested += (_, _) => mainWindow.DispatcherQueue.TryEnqueue(mainWindow.ShowAndBringToFront);

        notificationAreaIcon = new NotificationAreaIcon("DNS Guardian");
        notificationAreaIcon.OpenRequested += (_, _) => mainWindow.ShowAndBringToFront();

        // From the icon and its menu the window opens at the corner where the icon is.
        // The menu's one action item is whatever the window offers at that moment, and
        // choosing it only opens the window: no DNS change starts from the icon.
        notificationAreaIcon.OpenAtIconRequested += (_, request) =>
            mainWindow.ShowFromNotificationArea(notificationAreaIcon.FindIconRectangle(), request.MayBeFollowedByASecondClick);
        notificationAreaIcon.UseAutomaticDnsQuestionRequested += (_, _) =>
            mainWindow.AskAboutAutomaticDnsFromNotificationArea(notificationAreaIcon.FindIconRectangle());
        notificationAreaIcon.ChooseMenuAction = mainWindow.ChooseNotificationAreaMenuAction;

        // Exit is in the notification-area menu only, and it just exits: nothing is asked
        // and nothing is changed in Windows. The one exception is while a DNS change is
        // still running, when the window comes forward instead (MainWindow.MayExitNow).
        void ExitUnlessAChangeIsRunning(object? sender, EventArgs eventArguments)
        {
            if (mainWindow.MayExitNow())
            {
                ExitApplication();
            }
        }

        notificationAreaIcon.ExitRequested += ExitUnlessAChangeIsRunning;

        // The tray shows the state by icon (color and symbol) and always as tooltip text.
        mainWindow.EvaluationShown += (_, evaluation) =>
        {
            notificationAreaIcon.SetTooltipText(DnsProtectionDescriber.DescribeForTooltip(evaluation));
            notificationAreaIcon.SetStateLine(DnsProtectionDescriber.DescribeStateLine(evaluation));
            notificationAreaIcon.SetIcon(MainWindow.GetStateIconName(evaluation.StateAtTheTop));
        };

        // A notification only informs, and selecting it only opens the window. It is shown
        // as a Windows app notification, which stays in the notification center for someone
        // who was away. The tray icon's own notification, which does not stay, is used only
        // when Windows does not take the first kind.
        mainWindow.NotificationRequested += (_, notification) =>
        {
            if (!appNotifier.TryShow(notification.Title, notification.Message, notification.StateIconName))
            {
                notificationAreaIcon.ShowNotification(notification.Title, notification.Message, notification.IsWarning);
            }
        };

        // A name Quad9 blocked. A repeat within a few minutes replaces the first
        // notification quietly; one that Windows does not take falls back to the tray
        // icon's notification, but only when it is new.
        mainWindow.BlockedNameNotificationRequested += (_, notification) =>
        {
            if (!appNotifier.TryShowBlockedName(notification.Title, notification.Message, notification.Tag, notification.IsQuietUpdate, notification.StateIconName)
                && !notification.IsQuietUpdate)
            {
                notificationAreaIcon.ShowNotification(notification.Title, notification.Message, isWarning: true);
            }
        };

        // A tracing session belongs to Windows and would keep running after the app.
        // Exit stops it (MainWindow.CloseForExit); these two cover the ways out that do
        // not pass there. An app that is killed leaves the session, and the next start
        // stops it before starting its own.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => mainWindow.StopBlockNotificationsForExit();
        UnhandledException += (_, _) => mainWindow.StopBlockNotificationsForExit();

        mainWindow.StartObserving();

        // A second launch (for example from the Start menu) is redirected here by Program.Main.
        AppInstance.GetCurrent().Activated += (_, _) =>
            mainWindow.DispatcherQueue.TryEnqueue(mainWindow.ShowAndBringToFront);

        // When Windows starts the app at sign-in, stay quietly in the tray. On startup the
        // app only observes; it never changes DNS because it launched (PRD section 26).
        bool wasStartedByWindowsAtSignIn =
            AppInstance.GetCurrent().GetActivatedEventArgs().Kind == ExtendedActivationKind.StartupTask;

        if (!wasStartedByWindowsAtSignIn)
        {
            mainWindow.ShowAndBringToFront();
        }
    }

    private void ExitApplication()
    {
        appNotifier?.Unregister();
        notificationAreaIcon?.Dispose();
        mainWindow?.CloseForExit();
        Exit();
    }
}
