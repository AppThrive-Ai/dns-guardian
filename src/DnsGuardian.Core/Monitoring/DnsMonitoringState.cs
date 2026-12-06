using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>
/// What DNS Guardian remembers in order to notice changes: the DNS configuration and
/// protection state it last saw, and a short history of configuration changes.
/// </summary>
/// <remarks>
/// Kept between runs, so that a change made while DNS Guardian was not running is noticed
/// the next time it starts. Holds configuration only, never lookups or websites
/// (PRD sections 14B and 23).
/// </remarks>
/// <param name="HasObservedBefore">False until the first observation has been recorded.</param>
/// <param name="LastObservedAdapters">Each adapter's DNS configuration as last seen while it was connected.</param>
/// <param name="LastStateWithInternet">The state when Windows last reported Internet access, or null when there was no such evaluation yet.</param>
/// <param name="LastProviderKey">Who provided DNS then, for comparison, or null when DNS was not secured.</param>
/// <param name="LastProviderDescription">The same, in words for the user.</param>
/// <param name="RecentChanges">The change history, oldest first, at most <see cref="MaximumChangeCount"/> entries.</param>
public sealed record DnsMonitoringState(
    bool HasObservedBefore,
    IReadOnlyList<RecordedAdapterDnsConfiguration> LastObservedAdapters,
    DnsProtectionState? LastStateWithInternet,
    string? LastProviderKey,
    string? LastProviderDescription,
    IReadOnlyList<DnsConfigurationChangeEvent> RecentChanges)
{
    /// <summary>The most changes kept. Older ones are dropped.</summary>
    public const int MaximumChangeCount = 100;

    /// <summary>Nothing seen yet.</summary>
    public static DnsMonitoringState Empty { get; } = new(false, [], null, null, null, []);
}

/// <summary>What one observation led to.</summary>
/// <param name="NewState">What to remember from now on.</param>
/// <param name="NewChanges">The configuration changes found in this observation.</param>
/// <param name="Notification">The notification to show, or null to stay quiet.</param>
/// <param name="ShouldSave">True when <paramref name="NewState"/> differs from the state before and is worth writing to disk.</param>
public sealed record DnsMonitoringStep(
    DnsMonitoringState NewState,
    IReadOnlyList<DnsConfigurationChangeEvent> NewChanges,
    ProtectionNotification? Notification,
    bool ShouldSave);

/// <summary>
/// Takes each observation in turn, records configuration changes, and decides whether the
/// user is notified.
/// </summary>
/// <remarks>
/// Observation only. Nothing here can change DNS, and neither a change it finds nor a
/// notification it asks for leads to one (AGENTS.md, "Network-change event rule" and
/// "DNS drift and attribution rule").
/// </remarks>
public static class DnsProtectionWatch
{
    /// <summary>Processes one observation and its evaluation.</summary>
    /// <param name="state">What was remembered before this observation.</param>
    /// <param name="observation">What Windows reports now.</param>
    /// <param name="evaluation">The evaluation of <paramref name="observation"/>.</param>
    /// <param name="wasChangeMadeByDnsGuardian">
    /// True only for the observation made at the end of a change DNS Guardian itself made
    /// at the user's request. The user asked for that change and is shown its result, so it
    /// is recorded but not announced.
    /// </param>
    public static DnsMonitoringStep Advance(
        DnsMonitoringState state,
        DnsObservation observation,
        DnsProtectionEvaluation evaluation,
        bool wasChangeMadeByDnsGuardian)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(evaluation);

        DriftDetectionResult drift = DnsConfigurationDriftDetector.FindChanges(
            state.LastObservedAdapters,
            state.HasObservedBefore,
            observation,
            wasChangeMadeByDnsGuardian);

        DnsProtectionState? stateWithInternet = state.LastStateWithInternet;
        string? providerKey = state.LastProviderKey;
        string? providerDescription = state.LastProviderDescription;
        ProtectionNotification? notification = null;

        // While Windows reports no Internet access DNS is not evaluated, so the last state
        // with Internet access stays the one to compare with (PRD section 14A).
        if (evaluation.State != DnsProtectionState.NoInternet)
        {
            if (!wasChangeMadeByDnsGuardian)
            {
                List<string> namesOfAdaptersChangedByOthers = drift.Changes
                    .Where(change => change.Attribution != DnsChangeAttribution.DnsGuardian)
                    .Select(change => change.NewConfiguration.AdapterDisplayName)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                notification = ProtectionNotificationPolicy.Decide(
                    state.LastStateWithInternet,
                    state.LastProviderKey,
                    state.LastProviderDescription,
                    evaluation,
                    namesOfAdaptersChangedByOthers);
            }

            bool isEncrypted = evaluation.State is DnsProtectionState.DnsSecured or DnsProtectionState.DnsPartlySecured;
            stateWithInternet = evaluation.State;
            providerKey = isEncrypted ? ProtectionNotificationPolicy.ComposeProviderKey(evaluation) : null;
            providerDescription = isEncrypted ? DnsProtectionDescriber.DescribeProviders(evaluation) : null;
        }

        List<DnsConfigurationChangeEvent> recentChanges = [.. state.RecentChanges, .. drift.Changes];
        if (recentChanges.Count > DnsMonitoringState.MaximumChangeCount)
        {
            recentChanges.RemoveRange(0, recentChanges.Count - DnsMonitoringState.MaximumChangeCount);
        }

        DnsMonitoringState newState = new(
            HasObservedBefore: true,
            drift.LastObservedAdapters,
            stateWithInternet,
            providerKey,
            providerDescription,
            recentChanges);

        bool shouldSave = !state.HasObservedBefore
            || drift.Changes.Count > 0
            || stateWithInternet != state.LastStateWithInternet
            || providerKey != state.LastProviderKey
            || !drift.LastObservedAdapters.SequenceEqual(state.LastObservedAdapters);

        return new DnsMonitoringStep(newState, drift.Changes, notification, shouldSave);
    }
}
