using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Raises an event whenever anything beneath one registry key changes, using the Windows
/// <c>RegNotifyChangeKeyValue</c> notification instead of polling.
/// </summary>
/// <remarks>
/// The key is opened read-only. The notification says only that something changed; it does
/// not say what changed or which process changed it.
/// </remarks>
internal sealed class RegistryKeyChangeWatcher : IDisposable
{
    private readonly RegistryKey watchedKey;
    private readonly AutoResetEvent changeSignal = new(initialState: false);
    private readonly RegisteredWaitHandle registeredWait;
    private readonly Lock disposeLock = new();
    private bool isDisposed;

    /// <summary>Starts watching <paramref name="watchedKey"/> and its whole subtree. Takes ownership of the key.</summary>
    internal RegistryKeyChangeWatcher(RegistryKey watchedKey)
    {
        this.watchedKey = watchedKey;

        registeredWait = ThreadPool.RegisterWaitForSingleObject(
            changeSignal,
            (_, _) => OnChangeSignaled(),
            state: null,
            Timeout.Infinite,
            executeOnlyOnce: false);

        if (!TryRequestNextNotification())
        {
            Dispose();
            throw new InvalidOperationException("Windows refused the registry change notification request.");
        }
    }

    /// <summary>Raised on a thread-pool thread after a change beneath the key.</summary>
    internal event EventHandler? Changed;

    /// <summary>
    /// Raised once if Windows stops delivering notifications for this key, for example because
    /// the key was deleted and re-created during a network stack reset. No further
    /// <see cref="Changed"/> events follow. Owners must not assume they are still being told
    /// about changes.
    /// </summary>
    internal event EventHandler? NotificationsLost;

    public void Dispose()
    {
        lock (disposeLock)
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
        }

        registeredWait.Unregister(waitObject: null);
        // Closing the key cancels the pending notification.
        watchedKey.Dispose();
        changeSignal.Dispose();
    }

    private void OnChangeSignaled()
    {
        bool isRenewed;
        lock (disposeLock)
        {
            if (isDisposed)
            {
                return;
            }

            // A registration reports one change only, so it is renewed before handlers run.
            // Changes that happen while handlers run are therefore not missed.
            isRenewed = TryRequestNextNotification();
        }

        // This runs on a thread-pool thread, where an unhandled exception would end the
        // whole app. A failed renewal is therefore reported as an event, never thrown.
        Changed?.Invoke(this, EventArgs.Empty);
        if (!isRenewed)
        {
            NotificationsLost?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool TryRequestNextNotification()
    {
        const REG_NOTIFY_FILTER notifyFilter =
            REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_NAME
            | REG_NOTIFY_FILTER.REG_NOTIFY_CHANGE_LAST_SET
            // Without this flag Windows cancels the registration when the registering
            // thread exits, which would silently stop notifications on thread-pool threads.
            | REG_NOTIFY_FILTER.REG_NOTIFY_THREAD_AGNOSTIC;

        WIN32_ERROR result = PInvoke.RegNotifyChangeKeyValue(
            watchedKey.Handle,
            bWatchSubtree: true,
            notifyFilter,
            changeSignal.SafeWaitHandle,
            fAsynchronous: true);

        return result == WIN32_ERROR.NO_ERROR;
    }
}
