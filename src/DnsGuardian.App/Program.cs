using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Windows.Win32.Foundation;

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
            RedirectActivationToRunningCopy(singleInstance);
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

    /// <summary>
    /// Redirects this start to the running copy as Microsoft's single-instance sample does
    /// (applifecycle-single-instance): the redirect runs on another thread and this one
    /// waits with CoWaitForMultipleObjects, which keeps pumping COM messages for this
    /// single-threaded apartment; then the running copy's window is put in front.
    /// </summary>
    /// <remarks>
    /// Windows lets a process take the foreground only when it was started by the person's
    /// last input, so the new process, which has just been started from Start, passes that
    /// right to the running copy first (AllowSetForegroundWindow). A hidden window has no
    /// main window handle to bring forward here; the running copy shows it on its own.
    /// </remarks>
    private static void RedirectActivationToRunningCopy(AppInstance runningInstance)
    {
        AppActivationArguments activationArguments = AppInstance.GetCurrent().GetActivatedEventArgs();
        _ = global::Windows.Win32.PInvoke.AllowSetForegroundWindow(runningInstance.ProcessId);

        using Microsoft.Win32.SafeHandles.SafeFileHandle redirectFinished = global::Windows.Win32.PInvoke.CreateEvent(null, true, false, (string?)null);
        _ = Task.Run(() =>
        {
            try
            {
                runningInstance.RedirectActivationToAsync(activationArguments).AsTask().GetAwaiter().GetResult();
            }
            finally
            {
                _ = global::Windows.Win32.PInvoke.SetEvent(redirectFinished);
            }
        });

        bool wasAddedRef = false;
        try
        {
            redirectFinished.DangerousAddRef(ref wasAddedRef);
            HANDLE[] handles = [new HANDLE(redirectFinished.DangerousGetHandle())];
            _ = global::Windows.Win32.PInvoke.CoWaitForMultipleObjects(0, uint.MaxValue, handles, out _);
        }
        finally
        {
            if (wasAddedRef)
            {
                redirectFinished.DangerousRelease();
            }
        }

        try
        {
            using Process runningProcess = Process.GetProcessById((int)runningInstance.ProcessId);
            nint mainWindowHandle = runningProcess.MainWindowHandle;
            if (mainWindowHandle != 0)
            {
                _ = global::Windows.Win32.PInvoke.SetForegroundWindow(new HWND(mainWindowHandle));
            }
        }
        catch (ArgumentException)
        {
            // The running copy ended meanwhile; there is no window to bring forward.
        }
    }
}
