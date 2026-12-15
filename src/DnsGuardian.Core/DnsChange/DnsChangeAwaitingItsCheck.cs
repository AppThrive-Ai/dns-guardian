using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.DnsChange;

/// <summary>What the next start of the app finds of a change that was left awaiting its check.</summary>
public enum UncheckedChangeFinding
{
    /// <summary>No active Wi-Fi or Ethernet connection was found, so nothing can be said yet.</summary>
    NotYetKnown = 0,

    /// <summary>
    /// What was chosen is not what Windows holds: the change was not kept. The elevated
    /// helper puts a change back when the app goes away and the helper itself is still
    /// running, which is the expected reason; the app did not see it happen.
    /// </summary>
    NotInPlace = 1,

    /// <summary>
    /// What was chosen is what Windows holds: the change stayed, although it was never
    /// checked. This is what a sign-out or a shutdown during the check leaves, because
    /// Windows ends the helper together with the app, before it can put anything back
    /// (seen in the acceptance run on build 0.1.1158.0, step af3). The change is then
    /// DNS Guardian's own, made at the person's request, and is recorded as that.
    /// </summary>
    InPlace = 2,

    /// <summary>
    /// The note names a choice this build does not know. Nothing is said: whatever
    /// differs from before is found as any change is.
    /// </summary>
    ChoiceNotKnown = 3,
}

/// <summary>
/// The app's own note that a DNS change the person chose has been applied and is waiting
/// for its check (does Windows still report Internet access, does a DNS server answer).
/// It is written when the wait begins and removed when the change has ended either way.
/// </summary>
/// <remarks>
/// <para>
/// A note that is still there when the app starts means the app was ended during that
/// wait: by Windows for an update or a sign-out, by Task Manager, by a crash, or by the
/// PC losing power. The person approved a change and would otherwise find nothing true
/// about what became of it. When the helper put it back, History has no row, because
/// the app was gone before it could record one (acceptance run on build 0.1.1155.0, step
/// ac8). When the helper was ended too, the change is still in place, and without this
/// note the app takes its own change for one made outside DNS Guardian while it was not
/// running, says so in a notification, and does not offer the previous settings
/// (acceptance run on build 0.1.1158.0, step af3).
/// </para>
/// <para>
/// This is a hint for what History says, and nothing else. It never leads to a DNS
/// change: a change that was not finished is not taken up again, because the approval
/// the person gave ended with the app, and the network may be another one by now. The
/// elevated helper does not read this note; it puts an unconfirmed change back by
/// itself. The note holds no DNS server address.
/// </para>
/// </remarks>
/// <param name="AppliedAtUtc">When the change was applied and the wait began.</param>
/// <param name="ProfileId">
/// The fixed identifier of the profile that was applied, or null for <c>Use Windows Defaults</c>.
/// </param>
public sealed record DnsChangeAwaitingItsCheck(DateTimeOffset AppliedAtUtc, string? ProfileId)
{
    /// <summary>The longest profile identifier a note may hold. A file with a longer one is not believed.</summary>
    public const int MaximumProfileIdLength = 64;

    /// <summary>
    /// Says, from what Windows holds now, whether the change this note is about was kept.
    /// </summary>
    /// <param name="observation">What was read from Windows after the app started again.</param>
    public UncheckedChangeFinding Find(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        if (!observation.ManagementCandidates.Any())
        {
            return UncheckedChangeFinding.NotYetKnown;
        }

        if (ProfileId is null)
        {
            return DnsChangeOffers.IsAutomaticDnsInUse(observation)
                ? UncheckedChangeFinding.InPlace
                : UncheckedChangeFinding.NotInPlace;
        }

        DnsProfile? profile = DnsProfile.BuiltIn.FirstOrDefault(builtInProfile => string.Equals(builtInProfile.ProfileId, ProfileId, StringComparison.Ordinal));
        if (profile is null)
        {
            return UncheckedChangeFinding.ChoiceNotKnown;
        }

        return DnsChangeOffers.IsProfileInUse(observation, profile)
            ? UncheckedChangeFinding.InPlace
            : UncheckedChangeFinding.NotInPlace;
    }

    /// <summary>
    /// The time History gives the row: when the change was applied, or the time of the
    /// reading when the note's time is later than that, which only a clock set back or an
    /// edited file can cause.
    /// </summary>
    /// <param name="observation">The reading the finding was made from.</param>
    public DateTimeOffset TimeForHistory(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return AppliedAtUtc <= observation.ObservedAtUtc ? AppliedAtUtc : observation.ObservedAtUtc;
    }
}
