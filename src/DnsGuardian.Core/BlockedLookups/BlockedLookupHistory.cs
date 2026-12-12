using System.Text.Json;
using System.Text.Json.Serialization;
using DnsGuardian.Core.Home;

namespace DnsGuardian.Core.BlockedLookups;

/// <summary>One name Quad9 blocked, as History keeps it.</summary>
/// <param name="Name">The blocked name, normalized.</param>
/// <param name="FirstBlockedAtUtc">When the run of blocks this entry counts began.</param>
/// <param name="LastBlockedAtUtc">When the name was last blocked in that run.</param>
/// <param name="TimesBlocked">How often in that run.</param>
/// <param name="Quad9Text">What Quad9 said about it, already made safe to show, or empty.</param>
public sealed record BlockedLookupEntry(string Name, DateTimeOffset FirstBlockedAtUtc, DateTimeOffset LastBlockedAtUtc, int TimesBlocked, string Quad9Text);

/// <summary>
/// The names Quad9 blocked, newest first: the only lookups DNS Guardian ever keeps.
/// </summary>
/// <remarks>
/// PRIVACY: a name is in here only when Quad9 confirmed that it blocked it. No other
/// name this PC looks up is kept anywhere, and no process, program or person is noted
/// with a name. The list is bounded in number and in age, and <c>Clear this list</c> on
/// History empties it.
/// </remarks>
/// <param name="Entries">The entries, newest first.</param>
public sealed record BlockedLookupHistory(IReadOnlyList<BlockedLookupEntry> Entries)
{
    /// <summary>The most entries kept.</summary>
    public const int MaximumEntryCount = 100;

    /// <summary>An entry older than this is dropped.</summary>
    public static readonly TimeSpan MaximumAge = TimeSpan.FromDays(30);

    /// <summary>A history with nothing in it.</summary>
    public static BlockedLookupHistory Empty { get; } = new([]);

    /// <summary>
    /// The history with one confirmed block added: a repeat within the same run raises
    /// that entry's count, anything else is a new entry at the top. Entries beyond the
    /// number and age kept are dropped.
    /// </summary>
    public BlockedLookupHistory With(ConfirmedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        List<BlockedLookupEntry> entries = Entries
            .Where(entry => !(entry.Name == block.Name && entry.FirstBlockedAtUtc == block.Decision.FirstBlockedAt))
            .ToList();
        entries.Insert(0, new BlockedLookupEntry(block.Name, block.Decision.FirstBlockedAt, block.ConfirmedAtUtc, block.Decision.TimesBlocked, block.Quad9Text));
        return new BlockedLookupHistory(entries).WithoutOldEntries(block.ConfirmedAtUtc);
    }

    /// <summary>The history without entries beyond the number and age kept.</summary>
    public BlockedLookupHistory WithoutOldEntries(DateTimeOffset now)
    {
        List<BlockedLookupEntry> kept = Entries
            .Where(entry => now - entry.LastBlockedAtUtc < MaximumAge)
            .Take(MaximumEntryCount)
            .ToList();
        return kept.Count == Entries.Count ? this : new BlockedLookupHistory(kept);
    }
}

/// <summary>The words for a block: the notification, and its row on History. Pure.</summary>
public static class BlockedLookupDescriber
{
    /// <summary>The notification's title.</summary>
    public const string NotificationTitle = "Quad9 blocked a name";

    /// <summary>The heading over the blocked names on History.</summary>
    public const string HistoryHeading = "Blocked by Quad9";

    /// <summary>History's first line while no blocked name is kept and the feature is off: as it always was.</summary>
    public const string HistoryIntroduction = "Changes to DNS settings seen on this PC. Settings only, never your lookups or the websites you visit.";

    /// <summary>History's first line while blocked names are kept or can be: it no longer says "never your lookups" without saying which.</summary>
    public const string HistoryIntroductionWithBlockedNames =
        "Changes to DNS settings seen on this PC, and the names Quad9 blocked while protection notifications are on. No other lookup and no website you visit is kept.";

    /// <summary>
    /// The notification's text: the name as plain text, how often, and Quad9's own words
    /// when it sent any.
    /// </summary>
    public static string DescribeNotification(ConfirmedBlock block, DateTimeOffset now, IFormatProvider formatProvider)
    {
        ArgumentNullException.ThrowIfNull(block);
        string blocked = block.Decision.TimesBlocked <= 1
            ? $"{block.Name} was looked up on this PC. Quad9 blocked it as harmful."
            : $"{block.Name} was looked up on this PC {block.Decision.TimesBlocked} times since {block.Decision.FirstBlockedAt.ToOffset(now.Offset).ToString("t", formatProvider)}. Quad9 blocked it as harmful.";
        return block.Quad9Text.Length == 0 ? blocked : $"{blocked} Quad9 says: {block.Quad9Text}";
    }

    /// <summary>One row of History: "today at 9:14 PM · bad.example · blocked 3 times".</summary>
    public static string DescribeHistoryRow(BlockedLookupEntry entry, DateTimeOffset now, IFormatProvider formatProvider)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string when = HomeDescriber.DescribeDayAndTime(entry.LastBlockedAtUtc, now, formatProvider);
        string row = $"{char.ToUpperInvariant(when[0])}{when[1..]} · {entry.Name}";
        row = entry.TimesBlocked <= 1 ? row : $"{row} · blocked {entry.TimesBlocked} times";
        return entry.Quad9Text.Length == 0 ? row : $"{row} · Quad9 says: {entry.Quad9Text}";
    }
}

/// <summary>
/// Reads and writes the blocked names as a small JSON file in the user's own data folder.
/// </summary>
/// <remarks>
/// SECURITY: any program running as the user can edit the file, so it is read strictly
/// and every value is checked again: an entry whose name is not a normalized DNS name,
/// whose text is not already clean, or whose count or times make no sense makes the
/// whole file unusable, and an unusable file is an empty history.
/// </remarks>
public sealed class BlockedLookupHistoryStore
{
    private const int MaximumFileSizeInBytes = 256 * 1024;

    private readonly string filePath;

    /// <summary>Creates a store for the given file. Nothing is read until <see cref="Load"/>.</summary>
    public BlockedLookupHistoryStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        this.filePath = filePath;
    }

    /// <summary>The history on disk without its old entries, or an empty one when there is none or it is unusable.</summary>
    public BlockedLookupHistory Load(DateTimeOffset now)
    {
        try
        {
            FileInfo fileInformation = new(filePath);
            if (!fileInformation.Exists || fileInformation.Length > MaximumFileSizeInBytes)
            {
                return BlockedLookupHistory.Empty;
            }

            BlockedLookupHistory? history = JsonSerializer.Deserialize(File.ReadAllBytes(filePath), BlockedLookupHistoryJsonContext.Default.BlockedLookupHistory);
            return history is not null && IsUsable(history) ? history.WithoutOldEntries(now) : BlockedLookupHistory.Empty;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return BlockedLookupHistory.Empty;
        }
    }

    /// <summary>Writes the history, or removes the file when it is empty, so that an unused feature leaves no file. False when that failed.</summary>
    public bool TrySave(BlockedLookupHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        try
        {
            if (history.Entries.Count == 0)
            {
                File.Delete(filePath);
                return true;
            }

            string temporaryFilePath = filePath + ".new";
            File.WriteAllBytes(temporaryFilePath, JsonSerializer.SerializeToUtf8Bytes(history, BlockedLookupHistoryJsonContext.Default.BlockedLookupHistory));
            File.Move(temporaryFilePath, filePath, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsUsable(BlockedLookupHistory history)
    {
        return history.Entries is { Count: <= BlockedLookupHistory.MaximumEntryCount }
            && history.Entries.All(entry =>
                entry is { Name: not null, Quad9Text: not null, TimesBlocked: >= 1 }
                && LookupName.TryNormalize(entry.Name, out string normalizedName)
                && normalizedName == entry.Name
                && ExtraTextSanitizer.Sanitize(entry.Quad9Text) == entry.Quad9Text
                && entry.FirstBlockedAtUtc <= entry.LastBlockedAtUtc);
    }
}

/// <summary>Strict JSON settings for the file of blocked names.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(BlockedLookupHistory))]
internal sealed partial class BlockedLookupHistoryJsonContext : JsonSerializerContext;
