using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// The app's own note that DNS Guardian made a change that was kept and can still be
/// undone: when, and on which connections. It exists so that <c>Restore previous
/// settings</c> is offered only when there is something to restore.
/// </summary>
/// <remarks>
/// <para>
/// This is a hint for what the window shows, and nothing else. The elevated helper keeps
/// the saved settings and does not read this note; it alone decides what can be restored.
/// The note holds no DNS server address: only the identifiers Windows gives the
/// connections, which the change history holds as well.
/// </para>
/// <para>
/// The note does not depend on the change history, which the person can clear, or on the
/// app having stayed running: it is kept with the preferences.
/// </para>
/// </remarks>
/// <param name="MadeAtUtc">When the change was kept.</param>
/// <param name="AdapterIds">The connections DNS Guardian changed.</param>
public sealed record KeptDnsChange(DateTimeOffset MadeAtUtc, IReadOnlyList<Guid> AdapterIds)
{
    /// <summary>The most connections one note may name. A file that names more is not believed.</summary>
    public const int MaximumAdapterCount = 32;

    /// <summary>
    /// The note after a change the user asked for has ended.
    /// </summary>
    /// <param name="current">The note before, or null.</param>
    /// <param name="outcome">How the change ended.</param>
    /// <param name="wasRestore">True for <c>Restore previous settings</c>; false for any other change.</param>
    /// <param name="observationAfterChange">What Windows reported after the change.</param>
    /// <returns>
    /// A new note after a change that was made and kept; no note after a restore, or
    /// after the helper answered that there was nothing to restore; otherwise the note as
    /// it was. A declined prompt, a failure, or a change that was put back leaves it as it
    /// was: the settings saved by an earlier kept change are then still the ones a
    /// restore would put back.
    /// </returns>
    public static KeptDnsChange? AfterOwnChange(KeptDnsChange? current, DnsChangeOutcome outcome, bool wasRestore, DnsObservation observationAfterChange)
    {
        ArgumentNullException.ThrowIfNull(observationAfterChange);

        if (wasRestore)
        {
            return outcome is DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded ? null : current;
        }

        if (outcome != DnsChangeOutcome.Completed)
        {
            return current;
        }

        List<Guid> changedAdapterIds = observationAfterChange.ManagementCandidates
            .Select(adapter => adapter.Configuration.AdapterId)
            .Take(MaximumAdapterCount)
            .ToList();
        return changedAdapterIds.Count == 0 ? current : new KeptDnsChange(observationAfterChange.ObservedAtUtc, changedAdapterIds);
    }

    /// <summary>
    /// The note for a change the app was ended during and that was found in place at the
    /// next start (<see cref="UncheckedChangeFinding.InPlace"/>): the helper saved the
    /// settings from before it when it applied the change, so they can be restored, and
    /// <c>Restore previous settings</c> is the way back from a change nobody checked.
    /// </summary>
    /// <param name="current">The note before, or null.</param>
    /// <param name="observationAtNextStart">What Windows reported when the app had started again.</param>
    /// <param name="appliedAtUtc">When the change had been applied.</param>
    /// <returns>A new note naming the connections DNS Guardian changes, or the note as it was when there is none.</returns>
    public static KeptDnsChange? AfterChangeFoundInPlace(KeptDnsChange? current, DnsObservation observationAtNextStart, DateTimeOffset appliedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(observationAtNextStart);

        List<Guid> changedAdapterIds = observationAtNextStart.ManagementCandidates
            .Select(adapter => adapter.Configuration.AdapterId)
            .Take(MaximumAdapterCount)
            .ToList();
        return changedAdapterIds.Count == 0 ? current : new KeptDnsChange(appliedAtUtc, changedAdapterIds);
    }

    /// <summary>
    /// The note after changes of DNS settings were noticed. It is dropped when something
    /// other than DNS Guardian changed the settings of a connection it names: the saved
    /// settings are from before DNS Guardian's change, not from before that one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A change on another connection, or a connection that is new, does not touch the
    /// note. Neither does a network supplying different servers, which nobody set.
    /// </para>
    /// <para>
    /// Nor does a change that leaves the connection holding the same choice of DNS
    /// Guardian's as before. Seen on build 0.1.1148.0 (issue 34): Use Quad9 was chosen
    /// with IPv6 switched off for the connection, then IPv6 was switched on again in
    /// Windows. Windows then listed Quad9's IPv6 servers, which the helper had stored
    /// with the change, and the note was dropped as if somebody had set other servers:
    /// "Your previous settings" was gone after a change DNS Guardian itself had made.
    /// What the helper saved is still what was there before that change, so it is still
    /// right to offer it.
    /// </para>
    /// </remarks>
    public static KeptDnsChange? AfterChangesWereNoticed(KeptDnsChange? current, IEnumerable<DnsConfigurationChangeEvent> newChanges)
    {
        ArgumentNullException.ThrowIfNull(newChanges);

        if (current is null)
        {
            return null;
        }

        bool wasANamedConnectionChangedByOthers = newChanges.Any(change =>
            change.Attribution == DnsChangeAttribution.Unknown
            && change.PreviousConfiguration is not null
            && current.AdapterIds.Contains(change.NewConfiguration.AdapterId)
            && !HoldsTheSameChoiceAsBefore(change));
        return wasANamedConnectionChangedByOthers ? null : current;
    }

    private static bool HoldsTheSameChoiceAsBefore(DnsConfigurationChangeEvent change)
    {
        Profiles.DnsProfile? choiceBefore = DnsSettingDescriber.FindChoiceItHolds(change.PreviousConfiguration!);
        return choiceBefore is not null && choiceBefore == DnsSettingDescriber.FindChoiceItHolds(change.NewConfiguration);
    }

    /// <summary>
    /// The note for a PC upgraded from a build that kept none: started once from the
    /// change history. There is one when the newest entries of the history are DNS
    /// Guardian's own change.
    /// </summary>
    /// <remarks>
    /// The history cannot say whether that change was itself a restore. Then the row is
    /// offered once too often, the helper answers that there is nothing to restore, and
    /// the note is dropped.
    /// </remarks>
    public static KeptDnsChange? StartFromHistory(IReadOnlyList<DnsConfigurationChangeEvent> recentChanges)
    {
        ArgumentNullException.ThrowIfNull(recentChanges);

        if (recentChanges.Count == 0 || recentChanges[^1].Attribution != DnsChangeAttribution.DnsGuardian)
        {
            return null;
        }

        DateTimeOffset madeAtUtc = recentChanges[^1].ObservedAtUtc;
        List<Guid> adapterIds = recentChanges
            .Reverse()
            .TakeWhile(change => change.Attribution == DnsChangeAttribution.DnsGuardian && change.ObservedAtUtc == madeAtUtc)
            .Select(change => change.NewConfiguration.AdapterId)
            .Distinct()
            .Take(MaximumAdapterCount)
            .ToList();
        return new KeptDnsChange(madeAtUtc, adapterIds);
    }
}
