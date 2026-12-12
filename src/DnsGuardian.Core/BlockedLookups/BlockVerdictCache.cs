namespace DnsGuardian.Core.BlockedLookups;

/// <summary>
/// Remembers for a short while what was learned about a name, so that one follow-up
/// question is asked per name and not one per lookup. Not thread-safe: the watcher that
/// owns it handles one lookup at a time.
/// </summary>
/// <remarks>
/// Bounded on purpose. A program can look up any number of made-up names, and each would
/// otherwise stay here: at the limit the entry that was written longest ago is dropped.
/// Nothing in it is ever written to disk.
/// </remarks>
public sealed class BlockVerdictCache
{
    private readonly int maximumEntryCount;
    private readonly TimeSpan lifetime;
    private readonly Dictionary<string, (BlockClassification Classification, DateTimeOffset LearnedAt)> entries = new(StringComparer.Ordinal);

    /// <summary>Creates an empty cache.</summary>
    /// <param name="maximumEntryCount">How many names are remembered at most.</param>
    /// <param name="lifetime">How long a verdict is believed. Short, because a block list changes.</param>
    public BlockVerdictCache(int maximumEntryCount, TimeSpan lifetime)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumEntryCount, 1);
        this.maximumEntryCount = maximumEntryCount;
        this.lifetime = lifetime;
    }

    /// <summary>How many names are remembered now.</summary>
    public int Count => entries.Count;

    /// <summary>The verdict learned for the name less than the lifetime ago, or null.</summary>
    public BlockClassification? Find(string normalizedName, DateTimeOffset now)
    {
        if (!entries.TryGetValue(normalizedName, out (BlockClassification Classification, DateTimeOffset LearnedAt) entry))
        {
            return null;
        }

        if (now - entry.LearnedAt < lifetime && now >= entry.LearnedAt)
        {
            return entry.Classification;
        }

        entries.Remove(normalizedName);
        return null;
    }

    /// <summary>Remembers a verdict, dropping the oldest entry when the cache is full.</summary>
    public void Remember(string normalizedName, BlockClassification classification, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(classification);
        if (!entries.ContainsKey(normalizedName) && entries.Count >= maximumEntryCount)
        {
            // A few hundred entries at most, and only when full: a plain search is enough.
            entries.Remove(entries.MinBy(entry => entry.Value.LearnedAt).Key);
        }

        entries[normalizedName] = (classification, now);
    }

    /// <summary>Forgets everything, as when the feature is switched off.</summary>
    public void Clear() => entries.Clear();
}
