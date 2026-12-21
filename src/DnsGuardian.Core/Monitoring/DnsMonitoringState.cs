using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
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
/// <param name="LastDnsServerKey">The DNS server addresses in use then, for comparison, or null when there was no such evaluation yet.</param>
/// <param name="RecentChanges">The change history, oldest first, at most <see cref="MaximumChangeCount"/> entries.</param>
public sealed record DnsMonitoringState(
    bool HasObservedBefore,
    IReadOnlyList<RecordedAdapterDnsConfiguration> LastObservedAdapters,
    DnsProtectionState? LastStateWithInternet,
    string? LastProviderKey,
    string? LastProviderDescription,
    string? LastDnsServerKey,
    IReadOnlyList<DnsConfigurationChangeEvent> RecentChanges)
{
    /// <summary>The most changes kept. Older ones are dropped.</summary>
    public const int MaximumChangeCount = 100;

    /// <summary>
    /// False until an observation has been compared for a name-resolution rule for
    /// every name: in a file written before this was kept, and on a new PC. The first
    /// comparison then records nothing, because there is nothing to compare with.
    /// </summary>
    public bool HasLookedForARuleForEveryName { get; init; }

    /// <summary>The DNS servers of the rule for every name as last seen, joined with "|", or null when there was none.</summary>
    public string? LastRuleForEveryNameServers { get; init; }

    /// <summary>Where that rule sent lookups, in Home's words, for the entry written when it is gone. Null when there was none.</summary>
    public string? LastRuleForEveryNameDescription { get; init; }

    /// <summary>
    /// False until an observation has been compared for VPNs asked for some names: in a
    /// file written before this was kept, and on a new PC. The first comparison then
    /// records nothing.
    /// </summary>
    public bool HasLookedForVpnsAskedForSomeNames { get; init; }

    /// <summary>The VPNs or virtual networks that rules sent some names to, as last seen: adapter, name and how many names. Never a name.</summary>
    public IReadOnlyList<VpnAskedForSomeNames> LastVpnsAskedForSomeNames { get; init; } = [];

    /// <summary>
    /// False until a reading has been compared for name-resolution rules for particular
    /// names: in a file written before this was kept, and on a new PC. The first
    /// comparison then records nothing: the rules found are where the history starts.
    /// </summary>
    public bool HasLookedForRulesForSomeNames { get; init; }

    /// <summary>
    /// The name-resolution rules for particular names as last seen (owner, 2026-12-11).
    /// Those that lead to no VPN with their names and DNS servers, for the entry
    /// written when one goes; those that lead to a VPN by a digest alone, never a name.
    /// </summary>
    public IReadOnlyList<RememberedNameResolutionRule> LastRulesForSomeNames { get; init; } = [];

    /// <summary>The most Wi-Fi networks remembered as seen. The oldest are forgotten first.</summary>
    public const int MaximumWifiNetworksRemembered = 200;

    /// <summary>
    /// False until an observation with Internet access has been compared for Wi-Fi
    /// networks seen before: in a file written before this was kept, and on a new PC.
    /// The first comparison then notifies about no network: the ones found are where
    /// the list starts.
    /// </summary>
    public bool HasLookedForWifiNetworks { get; init; }

    /// <summary>
    /// Digests of the Wi-Fi networks seen with normal Internet access, oldest first, at
    /// most <see cref="MaximumWifiNetworksRemembered"/>. Never a network's name
    /// (<see cref="Connectivity.NetworkNameDigest"/>).
    /// </summary>
    public IReadOnlyList<string> SeenWifiNetworkDigests { get; init; } = [];

    /// <summary>
    /// True from the reading that found a Wi-Fi adapter on another network until the first
    /// reading with Internet access. A move usually passes through readings without it
    /// (Windows is still checking, or a sign-in page is open), and the reading that does
    /// have it must still be taken for the move and not compared with the network before.
    /// </summary>
    public bool IsAwaitingFirstReadingAfterMove { get; init; }

    /// <summary>
    /// The most names kept in the whole history. When rules with very many names would
    /// pass it, the oldest entries go first, as they do past <see cref="MaximumChangeCount"/>.
    /// It bounds the file: one too large to be read again would lose the whole history.
    /// </summary>
    public const int MaximumNamesKeptInHistory = 20000;

    /// <summary>Nothing seen yet.</summary>
    public static DnsMonitoringState Empty { get; } = new(false, [], null, null, null, null, []);

    /// <summary>Drops the oldest entries until the history is within its bounds: its number of entries and of names kept.</summary>
    internal static void KeepWithinBounds(List<DnsConfigurationChangeEvent> recentChanges)
    {
        if (recentChanges.Count > MaximumChangeCount)
        {
            recentChanges.RemoveRange(0, recentChanges.Count - MaximumChangeCount);
        }

        int namesKept = recentChanges.Sum(change => change.NumberOfNamesKept);
        while (namesKept > MaximumNamesKeptInHistory && recentChanges.Count > 0)
        {
            namesKept -= recentChanges[0].NumberOfNamesKept;
            recentChanges.RemoveAt(0);
        }
    }

    /// <summary>
    /// Adds one entry to the history for a change DNS Guardian made and put back. It
    /// names the first connection DNS Guardian changes, with the settings that are in
    /// place again. Nothing else that is remembered changes.
    /// </summary>
    /// <param name="observationAfterPutBack">What Windows reported after the settings were put back.</param>
    /// <param name="observationBeforeChange">
    /// What Windows reported before the change, or null. A change is often put back
    /// because the connection went away, and Windows then reports no connection
    /// afterwards (seen with a cable pulled, build 0.1.1099.0). The connection is then
    /// taken from before the change: its settings then are the ones that were put back.
    /// </param>
    public DnsMonitoringState WithChangeThatWasPutBack(DnsObservation observationAfterPutBack, DnsObservation? observationBeforeChange = null)
    {
        ArgumentNullException.ThrowIfNull(observationAfterPutBack);

        ObservedNetworkAdapter? connection = observationAfterPutBack.ManagementCandidates.FirstOrDefault()
            ?? observationBeforeChange?.ManagementCandidates.FirstOrDefault();
        if (connection is null)
        {
            return this;
        }

        RecordedAdapterDnsConfiguration settingsInPlaceAgain = RecordedAdapterDnsConfiguration.FromObservedAdapter(connection);
        List<DnsConfigurationChangeEvent> recentChanges =
        [
            .. RecentChanges,
            new DnsConfigurationChangeEvent(
                observationAfterPutBack.ObservedAtUtc,
                settingsInPlaceAgain,
                settingsInPlaceAgain,
                observationAfterPutBack.Trigger,
                DnsChangeAttribution.DnsGuardianPutBack),
        ];
        KeepWithinBounds(recentChanges);

        return this with { RecentChanges = recentChanges };
    }

    /// <summary>
    /// Gives the entries just recorded as DNS Guardian's own change the time that change
    /// was applied. Used when the app was ended during the change's check and finds the
    /// change in place at its next start: the entries are written at that start, and
    /// would otherwise carry its time.
    /// </summary>
    /// <param name="newChanges">The entries the reading just added, as <see cref="DnsMonitoringStep.NewChanges"/> gives them.</param>
    /// <param name="appliedAtUtc">When the change had been applied.</param>
    public DnsMonitoringState WithOwnChangesDatedAt(IReadOnlyList<DnsConfigurationChangeEvent> newChanges, DateTimeOffset appliedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(newChanges);

        List<DnsConfigurationChangeEvent> recentChanges = RecentChanges
            .Select(change => change.Attribution == DnsChangeAttribution.DnsGuardian && newChanges.Any(newChange => ReferenceEquals(newChange, change))
                ? change with { ObservedAtUtc = appliedAtUtc }
                : change)
            .ToList();
        return this with { RecentChanges = recentChanges };
    }

    /// <summary>
    /// Adds one entry to the history for a change DNS Guardian made and did not get to
    /// check, because the app was ended first, and that was not in place when the app
    /// started again. It names the first connection DNS Guardian changes, with the
    /// settings found at that start. Nothing else that is remembered changes.
    /// </summary>
    /// <param name="observationAtNextStart">What Windows reported when the app had started again.</param>
    /// <param name="changedAtUtc">When the change had been applied.</param>
    public DnsMonitoringState WithChangeThatWasNotKept(DnsObservation observationAtNextStart, DateTimeOffset changedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(observationAtNextStart);

        ObservedNetworkAdapter? connection = observationAtNextStart.ManagementCandidates.FirstOrDefault();
        if (connection is null)
        {
            return this;
        }

        RecordedAdapterDnsConfiguration settingsFound = RecordedAdapterDnsConfiguration.FromObservedAdapter(connection);
        List<DnsConfigurationChangeEvent> recentChanges =
        [
            .. RecentChanges,
            new DnsConfigurationChangeEvent(
                changedAtUtc,
                settingsFound,
                settingsFound,
                observationAtNextStart.Trigger,
                DnsChangeAttribution.DnsGuardianNotKept),
        ];
        KeepWithinBounds(recentChanges);

        return this with { RecentChanges = recentChanges };
    }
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
    /// at the user's request. Decides how the change is recorded.
    /// </param>
    /// <param name="isResultOfUsersOwnChange">
    /// True from the end of such a change until the first observation with Internet access.
    /// The user asked for that change and is shown its result, so the state it led to is
    /// taken as the one to compare with, without a notification.
    /// </param>
    public static DnsMonitoringStep Advance(
        DnsMonitoringState state,
        DnsObservation observation,
        DnsProtectionEvaluation evaluation,
        bool wasChangeMadeByDnsGuardian,
        bool isResultOfUsersOwnChange)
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
        string? dnsServerKey = state.LastDnsServerKey;
        ProtectionNotification? notification = null;
        bool hasLookedForWifiNetworks = state.HasLookedForWifiNetworks;
        List<string> seenWifiNetworkDigests = [.. state.SeenWifiNetworkDigests];
        bool isMoveNotYetSeenWithInternet = drift.HasMovedToAnotherWifiNetwork || state.IsAwaitingFirstReadingAfterMove;

        // While Windows reports no Internet access DNS is not evaluated, so the last state
        // with Internet access stays the one to compare with (PRD section 14A).
        if (evaluation.State != DnsProtectionState.NoInternet)
        {
            string currentDnsServerKey = ComposeDnsServerKey(drift.LastObservedAdapters, observation);

            // Moving to another Wi-Fi network changes what the adapter reports, because
            // Quad9 is set for one network at a time. Nobody changed a setting, so the
            // difference is neither compared nor attributed; the only thing said about a
            // move is the once-per-network notification below.
            if (!isResultOfUsersOwnChange && !isMoveNotYetSeenWithInternet)
            {
                // A VPN or virtual network does not count towards the state, so it is
                // never the cause of a change of state. A connection seen for the
                // first time has not changed: it is new.
                // An entry about the rule for every name is not about a connection.
                List<DnsConfigurationChangeEvent> changesByOthersOnOwnConnections = drift.Changes
                    .Where(change => change.Attribution != DnsChangeAttribution.DnsGuardian && !change.NewConfiguration.IsVpnOrVirtualNetwork)
                    .ToList();
                List<string> namesOfAdaptersChangedByOthers = changesByOthersOnOwnConnections
                    .Where(change => change.PreviousConfiguration is not null)
                    .Select(change => change.NewConfiguration.AdapterDisplayName)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                List<string> namesOfConnectionsSeenForTheFirstTime = changesByOthersOnOwnConnections
                    .Where(change => change.PreviousConfiguration is null)
                    .Select(change => change.NewConfiguration.AdapterDisplayName)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                notification = ProtectionNotificationPolicy.Decide(
                    state.LastStateWithInternet,
                    state.LastProviderKey,
                    state.LastProviderDescription,
                    evaluation,
                    namesOfAdaptersChangedByOthers,
                    haveDnsServersChanged: state.LastDnsServerKey is not null && state.LastDnsServerKey != currentDnsServerKey,
                    namesOfConnectionsSeenForTheFirstTime,
                    changesByOthersOnOwnConnections
                        .Where(change => change.PreviousConfiguration is not null)
                        .GroupBy(change => change.NewConfiguration.AdapterId)
                        .Select(changesOfOneConnection => ProtectionNotificationPolicy.DescribeChangedConnection(changesOfOneConnection.Last()))
                        .ToList());
            }

            // A Wi-Fi network is new when its digest is not in the list. It is said once,
            // and only while DNS is not secured: that is the case where Use Quad9 would
            // change something. Said by no other means than this notification, and
            // nothing is changed because of it.
            List<string> digestsOfWifiNetworksInUse = observation.Adapters
                .Where(adapter => adapter.Assessment.Category == AdapterCategory.PhysicalWifi
                    && adapter.Configuration.IsOperational
                    && adapter.InternetAccess == AdapterInternetAccess.InternetAccess
                    && adapter.NetworkNameDigest is not null)
                .Select(adapter => adapter.NetworkNameDigest!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            List<string> newWifiNetworkDigests = digestsOfWifiNetworksInUse
                .Where(digest => !seenWifiNetworkDigests.Contains(digest, StringComparer.Ordinal))
                .ToList();
            if (hasLookedForWifiNetworks
                && newWifiNetworkDigests.Count > 0
                && notification is null
                && !isResultOfUsersOwnChange
                && evaluation.State == DnsProtectionState.DnsNotSecured)
            {
                notification = ProtectionNotificationPolicy.DescribeNewWifiNetworkNotSecured();
            }

            seenWifiNetworkDigests.AddRange(newWifiNetworkDigests);
            if (seenWifiNetworkDigests.Count > DnsMonitoringState.MaximumWifiNetworksRemembered)
            {
                seenWifiNetworkDigests.RemoveRange(0, seenWifiNetworkDigests.Count - DnsMonitoringState.MaximumWifiNetworksRemembered);
            }

            hasLookedForWifiNetworks = true;
            isMoveNotYetSeenWithInternet = false;
            dnsServerKey = currentDnsServerKey;

            bool isEncrypted = evaluation.State is DnsProtectionState.DnsSecured or DnsProtectionState.DnsPartlySecured;
            stateWithInternet = evaluation.State;
            providerKey = isEncrypted ? ProtectionNotificationPolicy.ComposeProviderKey(evaluation) : null;
            providerDescription = isEncrypted ? DnsProtectionDescriber.DescribeProviders(evaluation) : null;
        }

        // The rule for every name: its appearing, changing and going are configuration
        // drift too, recorded like a connection's and never repaired.
        NameResolutionRule? ruleForEveryName = observation.RuleForEveryNameNotThroughAVpn;
        DnsConfigurationChangeEvent? ruleChange = state.HasLookedForARuleForEveryName
            ? DnsConfigurationChangeEvent.ForRuleForEveryName(state.LastRuleForEveryNameServers, state.LastRuleForEveryNameDescription, observation)
            : null;
        List<DnsConfigurationChangeEvent> newChanges = ruleChange is null ? [.. drift.Changes] : [.. drift.Changes, ruleChange];

        // A VPN that starts or stops being asked for some names: a row in History and
        // nothing else (owner, 2026-12-10). No notification follows from it.
        IReadOnlyList<VpnAskedForSomeNames> vpnsAskedForSomeNames = VpnAskedForSomeNames.From(observation);
        if (state.HasLookedForVpnsAskedForSomeNames)
        {
            newChanges.AddRange(DnsConfigurationChangeEvent.ForVpnsAskedForSomeNames(state.LastVpnsAskedForSomeNames, observation));
        }

        // Rules for particular names that lead to no VPN: a row in History when one
        // appears or goes, with its names and DNS servers, and nothing else (owner,
        // 2026-12-11). No notification follows from it and the state does not.
        IReadOnlyList<RememberedNameResolutionRule> rulesForSomeNames = RememberedNameResolutionRule.From(observation);
        if (state.HasLookedForRulesForSomeNames
            && DnsConfigurationChangeEvent.ForRulesForSomeNames(state.LastRulesForSomeNames, rulesForSomeNames, observation) is DnsConfigurationChangeEvent rulesChange)
        {
            newChanges.Add(rulesChange);
        }

        string? ruleServers = DnsConfigurationChangeEvent.ComposeRuleServersKey(ruleForEveryName);

        List<DnsConfigurationChangeEvent> recentChanges = [.. state.RecentChanges, .. newChanges];
        DnsMonitoringState.KeepWithinBounds(recentChanges);

        DnsMonitoringState newState = new(
            HasObservedBefore: true,
            drift.LastObservedAdapters,
            stateWithInternet,
            providerKey,
            providerDescription,
            dnsServerKey,
            recentChanges)
        {
            HasLookedForARuleForEveryName = true,
            LastRuleForEveryNameServers = ruleServers,
            LastRuleForEveryNameDescription = ruleForEveryName?.DescribeWhereItSendsLookups(),
            HasLookedForVpnsAskedForSomeNames = true,
            LastVpnsAskedForSomeNames = vpnsAskedForSomeNames,
            HasLookedForRulesForSomeNames = true,
            LastRulesForSomeNames = rulesForSomeNames,
            HasLookedForWifiNetworks = hasLookedForWifiNetworks,
            SeenWifiNetworkDigests = seenWifiNetworkDigests,
            IsAwaitingFirstReadingAfterMove = isMoveNotYetSeenWithInternet,
        };

        bool shouldSave = !state.HasObservedBefore
            || !state.HasLookedForARuleForEveryName
            || ruleServers != state.LastRuleForEveryNameServers
            || !state.HasLookedForVpnsAskedForSomeNames
            || !vpnsAskedForSomeNames.SequenceEqual(state.LastVpnsAskedForSomeNames)
            || !state.HasLookedForRulesForSomeNames
            || !RememberedNameResolutionRule.AreTheSame(rulesForSomeNames, state.LastRulesForSomeNames)
            || hasLookedForWifiNetworks != state.HasLookedForWifiNetworks
            || isMoveNotYetSeenWithInternet != state.IsAwaitingFirstReadingAfterMove
            || !seenWifiNetworkDigests.SequenceEqual(state.SeenWifiNetworkDigests, StringComparer.Ordinal)
            || newChanges.Count > 0
            || stateWithInternet != state.LastStateWithInternet
            || providerKey != state.LastProviderKey
            || dnsServerKey != state.LastDnsServerKey
            || !drift.LastObservedAdapters.SequenceEqual(state.LastObservedAdapters);

        return new DnsMonitoringStep(newState, newChanges, notification, shouldSave);
    }

    /// <summary>
    /// The DNS server addresses of the adapters that are connected now, without duplicates
    /// and in a fixed order, so that only a real difference in servers changes the result.
    /// </summary>
    private static string ComposeDnsServerKey(IReadOnlyList<RecordedAdapterDnsConfiguration> lastObservedAdapters, DnsObservation observation)
    {
        HashSet<Guid> connectedAdapterIds = observation.Adapters
            .Where(adapter => adapter.Configuration.IsOperational)
            .Select(adapter => adapter.Configuration.AdapterId)
            .ToHashSet();

        IEnumerable<string> serverAddresses = lastObservedAdapters
            .Where(adapter => connectedAdapterIds.Contains(adapter.AdapterId))
            .SelectMany(adapter => adapter.Ipv4Servers.Concat(adapter.Ipv6Servers))
            .Select(server => server.ServerAddress)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        return string.Join("|", serverAddresses);
    }
}
