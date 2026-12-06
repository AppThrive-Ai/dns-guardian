using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace DnsGuardian.App;

/// <summary>
/// Entry point. Ensures only one DNS Guardian runs per user session before any UI exists.
/// </summary>
public static class Program
{
    private const string SingleInstanceKey = "DnsGuardian.App.SingleInstance";

    [STAThread]
    private static int Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        AppInstance singleInstance = AppInstance.FindOrRegisterForKey(SingleInstanceKey);
        if (!singleInstance.IsCurrent)
        {
            // Another DNS Guardian is already running (typically in the tray). Hand this
            // launch to it so it can show its window, then exit.
            AppActivationArguments activationArguments = AppInstance.GetCurrent().GetActivatedEventArgs();
            Task.Run(() => singleInstance.RedirectActivationToAsync(activationArguments).AsTask()).GetAwaiter().GetResult();
            return 0;
        }

        Application.Start(initializationParameters =>
        {
            DispatcherQueueSynchronizationContext synchronizationContext = new(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(synchronizationContext);
            _ = new App();
        });

        return 0;
    }
}
