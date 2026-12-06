using DnsGuardian.Core.Observation;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class ObservationDebouncerTests
{
    private static readonly TimeSpan SettleInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaximumDelay = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider fakeTime = new();
    private int settledCount;

    private ObservationDebouncer CreateDebouncer() => new(fakeTime, SettleInterval, MaximumDelay, () => settledCount++);

    [Fact]
    public void NothingHappensWithoutASignal()
    {
        using ObservationDebouncer debouncer = CreateDebouncer();

        fakeTime.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(0, settledCount);
    }

    [Fact]
    public void ABurstOfSignals_ProducesOneCallback_AfterTheSignalsStop()
    {
        using ObservationDebouncer debouncer = CreateDebouncer();

        for (int signalIndex = 0; signalIndex < 5; signalIndex++)
        {
            debouncer.Signal();
            fakeTime.Advance(TimeSpan.FromMilliseconds(500));
        }

        Assert.Equal(0, settledCount);

        fakeTime.Advance(SettleInterval);

        Assert.Equal(1, settledCount);
    }

    [Fact]
    public void SeparateBursts_EachProduceACallback()
    {
        using ObservationDebouncer debouncer = CreateDebouncer();

        debouncer.Signal();
        fakeTime.Advance(SettleInterval);
        debouncer.Signal();
        fakeTime.Advance(SettleInterval);

        Assert.Equal(2, settledCount);
    }

    [Fact]
    public void SignalsThatNeverStop_CannotPostponeTheCallbackBeyondTheMaximumDelay()
    {
        using ObservationDebouncer debouncer = CreateDebouncer();

        // A signal every second never leaves a two-second quiet gap.
        for (int second = 0; second < 10; second++)
        {
            debouncer.Signal();
            fakeTime.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(1, settledCount);
    }

    [Fact]
    public void AfterDispose_SignalsAreIgnored()
    {
        ObservationDebouncer debouncer = CreateDebouncer();
        debouncer.Signal();
        debouncer.Dispose();

        debouncer.Signal();
        fakeTime.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(0, settledCount);
    }
}
