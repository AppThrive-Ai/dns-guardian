namespace DnsGuardian.Core.BlockedLookups;

/// <summary>What to do about one confirmed block.</summary>
public enum BlockAnnouncement
{
    /// <summary>Show a new notification.</summary>
    ShowNew = 0,

    /// <summary>
    /// The name was announced a moment ago: change that notification's count in place,
    /// without a new pop-up or sound.
    /// </summary>
    UpdateCountQuietly = 1,

    /// <summary>Too many notifications in the last minute: show nothing. The block is still counted and recorded.</summary>
    Suppressed = 2,
}

/// <summary>The limiter's answer for one confirmed block.</summary>
/// <param name="Announcement">Whether and how to notify.</param>
/// <param name="TimesBlocked">How often the name was blocked in the current window, this time included.</param>
/// <param name="FirstBlockedAt">When the current window for the name began.</param>
public sealed record BlockNotificationDecision(BlockAnnouncement Announcement, int TimesBlocked, DateTimeOffset FirstBlockedAt);

/// <summary>
/// Keeps notifications about blocked names few. A page that is blocked is often asked
/// for again and again by the program that wants it, and a page full of advertisements
/// can ask for many blocked names at once. Not thread-safe; owned by the watcher.
/// </summary>
/// <remarks>
/// Two limits: one notification per name per window, whose count rises quietly for each
/// repeat; and at most a few new notifications per minute over all names. Both are
/// bounded in memory.
/// </remarks>
public sealed class BlockNotificationLimiter
{
    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    private readonly TimeSpan repeatWindow;
    private readonly int maximumNewPerMinute;
    private readonly int maximumNamesTracked;
    private readonly Dictionary<string, (DateTimeOffset FirstBlockedAt, int TimesBlocked, bool WasAnnounced)> windowsByName = new(StringComparer.Ordinal);
    private readonly Queue<DateTimeOffset> recentNewNotifications = new();

    /// <summary>Creates a limiter.</summary>
    /// <param name="repeatWindow">How long repeats of one name are folded into one notification.</param>
    /// <param name="maximumNewPerMinute">How many new notifications may be shown in any one minute.</param>
    /// <param name="maximumNamesTracked">How many names are tracked at most.</param>
    public BlockNotificationLimiter(TimeSpan repeatWindow, int maximumNewPerMinute, int maximumNamesTracked)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumNewPerMinute, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumNamesTracked, 1);
        this.repeatWindow = repeatWindow;
        this.maximumNewPerMinute = maximumNewPerMinute;
        this.maximumNamesTracked = maximumNamesTracked;
    }

    /// <summary>Counts one confirmed block of a name and says what to show for it.</summary>
    public BlockNotificationDecision Record(string normalizedName, DateTimeOffset now)
    {
        while (recentNewNotifications.Count > 0 && now - recentNewNotifications.Peek() >= OneMinute)
        {
            recentNewNotifications.Dequeue();
        }

        if (windowsByName.TryGetValue(normalizedName, out (DateTimeOffset FirstBlockedAt, int TimesBlocked, bool WasAnnounced) window)
            && now - window.FirstBlockedAt < repeatWindow
            && now >= window.FirstBlockedAt)
        {
            int timesBlocked = window.TimesBlocked + 1;
            bool canAnnounceNow = window.WasAnnounced || recentNewNotifications.Count < maximumNewPerMinute;
            if (canAnnounceNow && !window.WasAnnounced)
            {
                recentNewNotifications.Enqueue(now);
            }

            windowsByName[normalizedName] = (window.FirstBlockedAt, timesBlocked, canAnnounceNow);
            return new BlockNotificationDecision(
                !canAnnounceNow ? BlockAnnouncement.Suppressed : window.WasAnnounced ? BlockAnnouncement.UpdateCountQuietly : BlockAnnouncement.ShowNew,
                timesBlocked,
                window.FirstBlockedAt);
        }

        if (!windowsByName.ContainsKey(normalizedName) && windowsByName.Count >= maximumNamesTracked)
        {
            windowsByName.Remove(windowsByName.MinBy(entry => entry.Value.FirstBlockedAt).Key);
        }

        bool isAnnounced = recentNewNotifications.Count < maximumNewPerMinute;
        if (isAnnounced)
        {
            recentNewNotifications.Enqueue(now);
        }

        windowsByName[normalizedName] = (now, 1, isAnnounced);
        return new BlockNotificationDecision(isAnnounced ? BlockAnnouncement.ShowNew : BlockAnnouncement.Suppressed, 1, now);
    }

    /// <summary>Forgets everything, as when the feature is switched off.</summary>
    public void Clear()
    {
        windowsByName.Clear();
        recentNewNotifications.Clear();
    }
}
