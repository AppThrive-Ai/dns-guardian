using System.Security.Cryptography;

namespace DnsGuardian.Core.BlockedLookups;

/// <summary>
/// One lookup that Windows answered "no such name", as the listener reports it. The
/// smallest record that lets the watcher do its work; it is never stored.
/// </summary>
/// <param name="ObservedAtUtc">When the lookup completed.</param>
/// <param name="QueryName">The name, as the program asked for it. UNTRUSTED text.</param>
/// <param name="QueryType">The record type asked for.</param>
/// <param name="ProcessId">The process that made the lookup.</param>
public sealed record FailedLookup(DateTimeOffset ObservedAtUtc, string QueryName, uint QueryType, uint ProcessId);

/// <summary>
/// Asks the resolver Windows already uses one DNS question in wire format and returns
/// its answer in wire format, or null when no answer came. The only thing this feature
/// ever sends.
/// </summary>
public interface IBlockFollowUpQuery
{
    /// <summary>Sends the question and returns the raw answer, or null on any failure or timeout.</summary>
    Task<byte[]?> AskAsync(byte[] query, CancellationToken cancellationToken);
}

/// <summary>A block the follow-up question confirmed.</summary>
/// <param name="Name">The blocked name, normalized.</param>
/// <param name="Quad9Text">What Quad9 said about it, already made safe to show, or empty.</param>
/// <param name="Decision">Whether and how to notify.</param>
/// <param name="ConfirmedAtUtc">When it was confirmed.</param>
public sealed record ConfirmedBlock(string Name, string Quad9Text, BlockNotificationDecision Decision, DateTimeOffset ConfirmedAtUtc);

/// <summary>The limits the watcher works within.</summary>
/// <param name="VerdictLifetime">How long a verdict about a name is believed.</param>
/// <param name="MaximumVerdictsRemembered">How many names' verdicts are kept in memory.</param>
/// <param name="RepeatWindow">How long repeats of one blocked name are one notification.</param>
/// <param name="MaximumNewNotificationsPerMinute">The cap over all names.</param>
/// <param name="MaximumBlockedNamesTracked">How many blocked names are counted at once.</param>
public sealed record BlockedLookupWatcherLimits(
    TimeSpan VerdictLifetime,
    int MaximumVerdictsRemembered,
    TimeSpan RepeatWindow,
    int MaximumNewNotificationsPerMinute,
    int MaximumBlockedNamesTracked)
{
    /// <summary>The limits the app uses.</summary>
    public static BlockedLookupWatcherLimits Default { get; } = new(
        VerdictLifetime: TimeSpan.FromMinutes(5),
        MaximumVerdictsRemembered: 512,
        RepeatWindow: TimeSpan.FromMinutes(10),
        MaximumNewNotificationsPerMinute: 3,
        MaximumBlockedNamesTracked: 256);
}

/// <summary>
/// Turns "Windows answered no such name" into "Quad9 blocked this name", or into nothing.
/// It asks at most one follow-up question per name per few minutes, and it is the only
/// place that decides that a block is announced.
/// </summary>
/// <remarks>
/// <para>
/// Why a follow-up question is needed: the event from Windows says only that the name
/// does not exist. Most such answers are ordinary: a mistyped address, a program probing
/// for a server. Only the resolver can say that it withheld an answer, and it says so in
/// a part of the answer Windows does not pass on (see <see cref="DnsWireMessage"/>).
/// </para>
/// <para>
/// PRIVACY: names pass through here in memory only. A name that is not blocked is
/// forgotten with its cache entry after a few minutes and is never written anywhere. The
/// follow-up goes to the resolver that already received the original lookup a moment
/// before, so it tells no one anything new.
/// </para>
/// <para>
/// Not thread-safe: the owner handles one lookup at a time, in the order they arrive.
/// </para>
/// </remarks>
public sealed class BlockedLookupWatcher
{
    private readonly IBlockFollowUpQuery followUpQuery;
    private readonly Func<IReadOnlyList<string>> readSearchSuffixes;
    private readonly IReadOnlySet<uint> ownProcessIds;
    private readonly BlockVerdictCache verdicts;
    private readonly BlockNotificationLimiter limiter;

    /// <summary>Creates a watcher.</summary>
    /// <param name="followUpQuery">How the follow-up question is asked.</param>
    /// <param name="readSearchSuffixes">Reads Windows' current search suffixes.</param>
    /// <param name="ownProcessIds">
    /// DNS Guardian's own processes. Their lookups are ignored: the follow-up question is
    /// itself a lookup that ends in "no such name", and must not start another.
    /// </param>
    /// <param name="limits">The limits to work within.</param>
    public BlockedLookupWatcher(
        IBlockFollowUpQuery followUpQuery,
        Func<IReadOnlyList<string>> readSearchSuffixes,
        IReadOnlySet<uint> ownProcessIds,
        BlockedLookupWatcherLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        this.followUpQuery = followUpQuery ?? throw new ArgumentNullException(nameof(followUpQuery));
        this.readSearchSuffixes = readSearchSuffixes ?? throw new ArgumentNullException(nameof(readSearchSuffixes));
        this.ownProcessIds = ownProcessIds ?? throw new ArgumentNullException(nameof(ownProcessIds));
        verdicts = new BlockVerdictCache(limits.MaximumVerdictsRemembered, limits.VerdictLifetime);
        limiter = new BlockNotificationLimiter(limits.RepeatWindow, limits.MaximumNewNotificationsPerMinute, limits.MaximumBlockedNamesTracked);
    }

    /// <summary>How many follow-up questions were sent since the watcher was made. For diagnostics and tests.</summary>
    public int FollowUpQuestionsSent { get; private set; }

    /// <summary>
    /// Handles one failed lookup. Returns the confirmed block, or null when the name is
    /// not blocked, not a name worth asking about, or DNS Guardian's own.
    /// </summary>
    public async Task<ConfirmedBlock?> HandleAsync(FailedLookup lookup, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        if (ownProcessIds.Contains(lookup.ProcessId) || !LookupName.TryNormalize(lookup.QueryName, out string name))
        {
            return null;
        }

        // "bad.example.lan" after "bad.example": the same lookup with a search suffix.
        name = LookupName.RemoveSearchSuffix(name, readSearchSuffixes());

        BlockClassification? classification = verdicts.Find(name, now);
        if (classification is null)
        {
            classification = await AskAsync(name, lookup.QueryType, cancellationToken).ConfigureAwait(false);
            verdicts.Remember(name, classification, now);
        }

        return classification.Verdict == BlockVerdict.BlockedByQuad9
            ? new ConfirmedBlock(name, ExtraTextSanitizer.Sanitize(classification.ExtraText), limiter.Record(name, now), now)
            : null;
    }

    /// <summary>Forgets every name, as when the feature is switched off or the DNS setting changes.</summary>
    public void Clear()
    {
        verdicts.Clear();
        limiter.Clear();
    }

    private async Task<BlockClassification> AskAsync(string name, uint observedQueryType, CancellationToken cancellationToken)
    {
        // The same record type the program asked for, so that the resolver is asked what
        // it was asked a moment ago. An unusable type falls back to an IPv4 address.
        ushort queryType = observedQueryType is > 0 and <= ushort.MaxValue ? (ushort)observedQueryType : (ushort)1;
        ushort transactionId = (ushort)RandomNumberGenerator.GetInt32(ushort.MaxValue + 1);
        FollowUpQuestionsSent++;
        byte[]? answer = await followUpQuery.AskAsync(DnsWireMessage.EncodeQuery(name, queryType, transactionId), cancellationToken).ConfigureAwait(false);
        DnsWireResponse? response = answer is null ? null : DnsWireMessage.TryParseResponse(answer);

        // An answer to some other question is no answer.
        return response is null || response.TransactionId != transactionId
            ? BlockClassification.NotBlocked
            : Quad9BlockClassifier.Classify(response);
    }
}
