using System.Globalization;
using System.Threading.Channels;
using DnsGuardian.Core.BlockedLookups;
using DnsGuardian.Windows.BlockedLookups;

namespace DnsGuardian.App.BlockedLookups;

/// <summary>
/// Runs "notifications when Quad9 blocks a name" inside the unelevated app: the
/// listener, a short line of lookups waiting to be checked, and the watcher that checks
/// them. It listens only between <see cref="EnsureListening"/> and
/// <see cref="StopListening"/>; outside of that, nothing of the feature runs.
/// </summary>
/// <remarks>
/// <para>
/// Why a line in between: Windows hands events over on its own thread, which must not be
/// held up, and checking a name means asking the resolver, which takes time. The line is
/// short and bounded. When it is full the newest lookup is dropped and counted, never
/// waited for: a program that looks up thousands of made-up names costs some missed
/// checks, not memory.
/// </para>
/// <para>
/// PRIVACY: a name lives in the line and in the watcher's short memory only. Stopping
/// clears both.
/// </para>
/// </remarks>
internal sealed class BlockNotificationsController : IDisposable
{
    /// <summary>How many failed lookups may wait to be checked.</summary>
    private const int MaximumLookupsWaiting = 256;

    /// <summary>Windows' search suffixes change with the network; they are read again after this long.</summary>
    private static readonly TimeSpan SearchSuffixLifetime = TimeSpan.FromMinutes(1);

    private readonly Action<ConfirmedBlock> reportConfirmedBlock;
    private readonly object stateLock = new();
    private DnsLookupEventListener? listener;
    private CancellationTokenSource? stopChecking;
    private BlockedLookupWatcher? watcher;
    private IBlockFollowUpQuery? followUpQuery;
    private IReadOnlyList<string> searchSuffixes = [];
    private DateTimeOffset searchSuffixesReadAt = DateTimeOffset.MinValue;
    private long lookupsDroppedWhileWaiting;

    /// <summary>Creates the controller. Nothing runs until <see cref="EnsureListening"/>.</summary>
    /// <param name="reportConfirmedBlock">Called for each confirmed block, on a thread that is not the window's.</param>
    internal BlockNotificationsController(Action<ConfirmedBlock> reportConfirmedBlock)
    {
        this.reportConfirmedBlock = reportConfirmedBlock;
    }

    /// <summary>What became of listening: not started, listening, refused by Windows, or failed.</summary>
    internal LookupEventListening Listening { get; private set; } = LookupEventListening.NotStarted;

    /// <summary>Starts listening unless it already runs. Returns what became of it.</summary>
    internal LookupEventListening EnsureListening()
    {
        lock (stateLock)
        {
            if (listener is { IsRunning: true })
            {
                return Listening;
            }

            if (listener is not null)
            {
                // The session was stopped from outside. What is left of it is put away,
                // and listening starts again below, if Windows still lets it.
                StopListening();
            }

            Channel<FailedLookup> lookupsWaiting = Channel.CreateBounded<FailedLookup>(
                new BoundedChannelOptions(MaximumLookupsWaiting) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true },
                _ => Interlocked.Increment(ref lookupsDroppedWhileWaiting));

            listener = DnsLookupEventListener.TryStart(lookup => lookupsWaiting.Writer.TryWrite(lookup), out LookupEventListening result);
            Listening = result;
            if (listener is null)
            {
                return result;
            }

            // The Windows function where this Windows has it; DNS over HTTPS to Quad9's
            // own address otherwise. Either way only the resolver in use is asked.
            followUpQuery = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100) && WindowsBlockFollowUpQuery.IsSupported
                ? new WindowsBlockFollowUpQuery()
                : new DnsOverHttpsBlockFollowUpQuery();
            watcher = new BlockedLookupWatcher(
                followUpQuery,
                ReadSearchSuffixes,

                // The follow-up question is itself a lookup that ends in "no such name".
                new HashSet<uint> { (uint)Environment.ProcessId },
                BlockedLookupWatcherLimits.Default);
            stopChecking = new CancellationTokenSource();
            _ = Task.Run(() => CheckLookupsAsync(lookupsWaiting.Reader, watcher, stopChecking.Token));
            return result;
        }
    }

    /// <summary>Stops listening, stops the tracing session, and forgets every name held in memory.</summary>
    internal void StopListening()
    {
        lock (stateLock)
        {
            listener?.Dispose();
            listener = null;
            stopChecking?.Cancel();
            stopChecking?.Dispose();
            stopChecking = null;
            watcher?.Clear();
            watcher = null;
            (followUpQuery as IDisposable)?.Dispose();
            followUpQuery = null;
            Listening = LookupEventListening.NotStarted;
        }
    }

    /// <summary>One line for Technical details: what runs, and what was dropped.</summary>
    internal string DescribeForDiagnostics()
    {
        lock (stateLock)
        {
            if (listener is null)
            {
                return $"Not listening ({Listening}). No tracing session of DNS Guardian is running.";
            }

            string lostByWindows = listener.ReadLostEventCount()?.ToString(CultureInfo.InvariantCulture) ?? "not known";
            string sentBy = followUpQuery is WindowsBlockFollowUpQuery windowsQuery && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100)
                ? windowsQuery.LastProtocol switch
                {
                    null => "Windows (none answered yet)",
                    3 => "Windows, by DNS over HTTPS",
                    4 => "Windows, by DNS over TLS",
                    1 or 2 => "Windows, not encrypted",
                    _ => "Windows",
                }
                : "DNS over HTTPS to Quad9";
            return string.Create(
                CultureInfo.InvariantCulture,
                $"Listening through the session \"{DnsLookupEventTracing.SessionName}\". Events Windows dropped because they were not read in time: {lostByWindows}. Failed lookups dropped while waiting to be checked: {Interlocked.Read(ref lookupsDroppedWhileWaiting)}. Follow-up questions sent: {watcher?.FollowUpQuestionsSent ?? 0}, through {sentBy}.");
        }
    }

    /// <inheritdoc />
    public void Dispose() => StopListening();

    private async Task CheckLookupsAsync(ChannelReader<FailedLookup> lookupsWaiting, BlockedLookupWatcher lookupWatcher, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (FailedLookup lookup in lookupsWaiting.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                // One bad lookup must not end the checking of all that follow.
#pragma warning disable CA1031
                try
                {
                    ConfirmedBlock? block = await lookupWatcher.HandleAsync(lookup, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
                    if (block is not null)
                    {
                        reportConfirmedBlock(block);
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // This lookup is not checked. Nothing is announced for it.
                }
#pragma warning restore CA1031
            }
        }
        catch (OperationCanceledException)
        {
            // Listening was stopped.
        }
    }

    private IReadOnlyList<string> ReadSearchSuffixes()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (now - searchSuffixesReadAt >= SearchSuffixLifetime)
        {
            searchSuffixes = WindowsDnsSearchSuffixes.Read();
            searchSuffixesReadAt = now;
        }

        return searchSuffixes;
    }
}
