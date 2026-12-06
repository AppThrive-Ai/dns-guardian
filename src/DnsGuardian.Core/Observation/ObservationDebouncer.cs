namespace DnsGuardian.Core.Observation;

/// <summary>
/// Turns a burst of change signals into one callback after the signals stop.
/// </summary>
/// <remarks>
/// Windows raises several notifications in quick succession when a network changes. Reading
/// the configuration on every one would show half-settled states. The callback therefore
/// runs once the signals have been quiet for the settle interval. So that a never-ending
/// stream of signals cannot postpone it forever, it also runs no later than the maximum
/// delay after the first signal of a burst.
/// </remarks>
public sealed class ObservationDebouncer : IDisposable
{
    private readonly TimeProvider timeProvider;
    private readonly TimeSpan settleInterval;
    private readonly TimeSpan maximumDelay;
    private readonly Action onSettled;
    private readonly ITimer timer;
    private readonly Lock stateLock = new();
    private DateTimeOffset? firstPendingSignalTime;
    private bool isDisposed;

    /// <summary>Creates a debouncer. Nothing happens until <see cref="Signal"/> is called.</summary>
    /// <param name="timeProvider">The clock and timer source. Tests supply a controllable one.</param>
    /// <param name="settleInterval">How long signals must be quiet before the callback runs.</param>
    /// <param name="maximumDelay">The longest the callback may be postponed after the first signal of a burst.</param>
    /// <param name="onSettled">Runs on a timer thread once per burst.</param>
    public ObservationDebouncer(TimeProvider timeProvider, TimeSpan settleInterval, TimeSpan maximumDelay, Action onSettled)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(onSettled);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumDelay, settleInterval);

        this.timeProvider = timeProvider;
        this.settleInterval = settleInterval;
        this.maximumDelay = maximumDelay;
        this.onSettled = onSettled;
        timer = timeProvider.CreateTimer(_ => OnTimerElapsed(), state: null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Reports that something changed. Safe to call from any thread.</summary>
    public void Signal()
    {
        lock (stateLock)
        {
            if (isDisposed)
            {
                return;
            }

            DateTimeOffset now = timeProvider.GetUtcNow();
            firstPendingSignalTime ??= now;

            TimeSpan remainingBeforeMaximumDelay = firstPendingSignalTime.Value + maximumDelay - now;
            TimeSpan delay = remainingBeforeMaximumDelay < settleInterval ? remainingBeforeMaximumDelay : settleInterval;
            timer.Change(delay < TimeSpan.Zero ? TimeSpan.Zero : delay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (stateLock)
        {
            if (isDisposed)
            {
                return;
            }

            isDisposed = true;
        }

        timer.Dispose();
    }

    private void OnTimerElapsed()
    {
        lock (stateLock)
        {
            if (isDisposed || firstPendingSignalTime is null)
            {
                return;
            }

            firstPendingSignalTime = null;
        }

        onSettled();
    }
}
