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

        // Exit is offered in the notification-area menu and in the window, and is the same
        // either way. The window may ask whether to go back to automatic DNS first, when
        // the user chose not to keep DNS settings between runs. "Don't exit" keeps the app
        // running.
        async void ExitAfterConfirmation(object? sender, EventArgs eventArguments)
        {
            if (await mainWindow.ConfirmExitAsync())
            {
                ExitApplication();
            }
        }

        notificationAreaIcon.ExitRequested += ExitAfterConfirmation;
        mainWindow.ExitRequested += ExitAfterConfirmation;

        // The tray shows the state by icon (color and symbol) and always as tooltip text.
        mainWindow.EvaluationShown += (_, evaluation) =>
        {
            notificationAreaIcon.SetTooltipText(DnsProtectionDescriber.DescribeForTooltip(evaluation));
            notificationAreaIcon.SetIcon(evaluation.State switch
            {
                DnsProtectionState.DnsSecured => "StateSecured.ico",
                DnsProtectionState.DnsPartlySecured => "StatePartlySecured.ico",
                DnsProtectionState.DnsNotSecured => "StateNotSecured.ico",
                _ => "StateNoInternet.ico",
            });
        };

        // A notification only informs, and selecting it only opens the window. It is shown
        // as a Windows app notification, which stays in the notification center for someone
        // who was away. The tray icon's own notification, which does not stay, is used only
        // when Windows does not take the first kind.
        mainWindow.NotificationRequested += (_, notification) =>
        {
            if (!appNotifier.TryShow(notification.Title, notification.Message))
            {
                notificationAreaIcon.ShowNotification(notification.Title, notification.Message, notification.IsWarning);
            }
        };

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

        // Closing the only window ends the app. Calling Exit() as well asked the
        // framework to shut down twice, and every exit then left an "Application Error"
        // record (CoreMessagingXP.dll, 0xc000027b) in Windows' log, unseen by the user.
        mainWindow?.CloseForExit();
    }
}
