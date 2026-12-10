using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>
/// Which VPNs or virtual networks Windows asked for lookups at one observation: what a
/// later observation is compared with.
/// </summary>
/// <param name="AdapterIdAskedFirst">The one asked first, or null.</param>
/// <param name="NameAskedFirst">Its name, kept because it is gone from Windows once it disconnects and the notification then still names it.</param>
/// <param name="SourceAskedFirst">Where it comes from, as its card said, kept for the same reason.</param>
/// <param name="AdapterIdsAskedForSomeNames">Those that rules send particular names to.</param>
public sealed record VpnLookupRoles(
    Guid? AdapterIdAskedFirst,
    string? NameAskedFirst,
    string? SourceAskedFirst,
    IReadOnlySet<Guid> AdapterIdsAskedForSomeNames)
{
    /// <summary>
    /// The DNS servers of the name-resolution rule for every name that leads to no VPN,
    /// joined with "|", or null when there is no such rule. Like a VPN that is asked
    /// first, such a rule decides who is asked first.
    /// </summary>
    public string? RuleForEveryNameServers { get; init; }

    /// <summary>Where that rule sends lookups, in Home's words, kept for when it is gone.</summary>
    public string? WhereTheRuleSends { get; init; }

    /// <summary>True when the same VPN, or the same rule, or neither, is asked first in both.</summary>
    public bool HasTheSameAskedFirstAs(VpnLookupRoles other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return AdapterIdAskedFirst == other.AdapterIdAskedFirst
            && string.Equals(RuleForEveryNameServers, other.RuleForEveryNameServers, StringComparison.Ordinal);
    }

    /// <summary>Reads the roles from one observation.</summary>
    public static VpnLookupRoles From(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ObservedNetworkAdapter? askedFirst = observation.VpnOrVirtualNetworkAskedFirst;
        return new VpnLookupRoles(
            askedFirst?.Configuration.AdapterId,
            askedFirst?.Configuration.AdapterDisplayName,
            askedFirst is null ? null : Adapters.AdapterSourceDescriber.Describe(askedFirst.Configuration),
            observation.VpnOrVirtualNetworksAskedForSomeNames.Select(adapter => adapter.Configuration.AdapterId).ToHashSet())
        {
            RuleForEveryNameServers = DnsConfigurationChangeEvent.ComposeRuleServersKey(observation.RuleForEveryNameNotThroughAVpn),
            WhereTheRuleSends = observation.RuleForEveryNameNotThroughAVpn?.DescribeWhereItSendsLookups(),
        };
    }
}

/// <summary>
/// Decides when the person is told about a VPN or virtual network (owner's decisions of
/// 2026-12-09 and 2026-12-10; request 10, part D, which replaces part F3 of request 9).
/// </summary>
/// <remarks>
/// <para>
/// Three events, each said once when it begins and never repeated while nothing changes:
/// one starts to be asked first (title "DNS via VPN", the state's own name); one starts
/// to be asked for some names by name-resolution rules; and one with its own DNS servers
/// that is neither is seen for the first time ever, which is what the History page calls
/// "First seen". The first two are said every time they begin, whether the VPN was seen
/// before or not. And every time one stops being asked first, whatever state follows
/// (owner, 2026-12-10): a tunnel can drop without the person meaning it to, and that is
/// when they most need to know. One that stops being asked for some names raises
/// nothing: nobody new starts to receive lookups.
/// </para>
/// <para>
/// What is found at the first observation after the app starts is taken as known. The
/// names in a rule are never put in a notification. A tunnel that brings no DNS servers
/// and no rules is never mentioned.
/// </para>
/// <para>
/// A notification only informs. It never changes DNS, and nothing is put back or
/// "repaired" because a VPN connected or disconnected (AGENTS.md, "Network-change event
/// rule"). "Asked first" is the order Windows holds, not proof of where a lookup went.
/// </para>
/// </remarks>
public static class VpnConnectedNotificationPolicy
{
    /// <summary>The title for a VPN or virtual network with its own DNS seen for the first time.</summary>
    public const string Title = "VPN or virtual network connected";

    /// <summary>The title when one starts to be asked for some names.</summary>
    public const string AskedForSomeNamesTitle = "A VPN is now asked for some names";

    /// <summary>Compares this observation with the roles at the observation before.</summary>
    /// <param name="newChanges">The configuration changes found in this observation (<see cref="DnsMonitoringStep.NewChanges"/>).</param>
    /// <param name="homeSummary">Home's description of the observation made now: the cards' own words are used.</param>
    /// <param name="observation">The observation made now, from the debounced reevaluation.</param>
    /// <param name="evaluation">The evaluation of that observation.</param>
    /// <param name="rolesBefore">
    /// The roles to compare with, or null for the first observation compared since the
    /// app started. The caller decides what "before" is: <see cref="VpnNotificationTracker"/>
    /// compares "asked first" with what the person was last told.
    /// </param>
    /// <param name="isStateAlreadyAnnounced">True when this observation already led to a notification about the state of the person's own connections. The state is then not said a second time.</param>
    /// <param name="mayAnnounceWhoIsAskedFirst">False while such notifications are held back so as not to repeat (<see cref="VpnNotificationTracker"/>).</param>
    /// <returns>The notifications to show. Usually none.</returns>
    public static IReadOnlyList<ProtectionNotification> Decide(
        IReadOnlyList<DnsConfigurationChangeEvent> newChanges,
        HomeSummary homeSummary,
        DnsObservation observation,
        DnsProtectionEvaluation evaluation,
        VpnLookupRoles? rolesBefore,
        bool isStateAlreadyAnnounced = false,
        bool mayAnnounceWhoIsAskedFirst = true)
    {
        ArgumentNullException.ThrowIfNull(newChanges);
        ArgumentNullException.ThrowIfNull(homeSummary);
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(evaluation);

        VpnLookupRoles rolesNow = VpnLookupRoles.From(observation);

        // An adapter that was seen before without DNS servers, and has them now, is
        // also seen with its own DNS for the first time.
        HashSet<Guid> adapterIdsSeenWithDnsForTheFirstTime = newChanges
            .Where(change => change.PreviousConfiguration is null || !change.PreviousConfiguration.HasDnsServers)
            .Select(change => change.NewConfiguration.AdapterId)
            .ToHashSet();

        List<ProtectionNotification> notifications = [];
        foreach (ObservedNetworkAdapter adapter in observation.VpnOrVirtualNetworksWithACard)
        {
            Guid adapterId = adapter.Configuration.AdapterId;
            HomeEvidenceRow? card = homeSummary.EvidenceRows.FirstOrDefault(row =>
                row.Group == HomeConnectionGroup.VpnOrVirtualNetwork
                && row.ConnectionName == adapter.Configuration.AdapterDisplayName);
            if (card is null)
            {
                continue;
            }

            bool hasStartedToBeAskedFirst = rolesBefore is not null
                && mayAnnounceWhoIsAskedFirst
                && rolesNow.AdapterIdAskedFirst == adapterId
                && rolesBefore.AdapterIdAskedFirst != adapterId;
            if (hasStartedToBeAskedFirst && DescribeAskedFirst(card, homeSummary) is ProtectionNotification askedFirstNotification)
            {
                // This says that the VPN connected as well, so it is the only one.
                notifications.Add(askedFirstNotification);
                continue;
            }

            bool hasStartedToBeAskedForSomeNames = rolesBefore is not null
                && rolesNow.AdapterIdsAskedForSomeNames.Contains(adapterId)
                && !rolesBefore.AdapterIdsAskedForSomeNames.Contains(adapterId)
                && rolesBefore.AdapterIdAskedFirst != adapterId;
            if (hasStartedToBeAskedForSomeNames)
            {
                // The names stay in the window: none is listed here.
                notifications.Add(new ProtectionNotification(
                    ProtectionNotificationKind.VpnAskedForSomeNames,
                    AskedForSomeNamesTitle,
                    $"\"{card.ConnectionName}\" ({card.Source}). Your other lookups are unchanged. Not managed by DNS Guardian."));
                continue;
            }

            if (!card.HasItsOwnDnsServers || !adapterIdsSeenWithDnsForTheFirstTime.Contains(adapterId))
            {
                continue;
            }

            // The card's own words: who answers and its assessment. The name is in
            // quotation marks because a tunnel can be named like a provider.
            string whoAnswers = card.ProviderLabel == "Its own DNS" ? "its own DNS" : card.ProviderLabel;
            string assessment = card.SettingWithoutConnectionNameInPlainWords;
            notifications.Add(new ProtectionNotification(
                ProtectionNotificationKind.VpnOrVirtualNetworkConnected,
                Title,
                $"\"{card.ConnectionName}\" ({card.Source}) uses {whoAnswers} \u00b7 {assessment}. Not managed by DNS Guardian."));
        }

        if (mayAnnounceWhoIsAskedFirst
            && !isStateAlreadyAnnounced
            && DescribeNoLongerAskedFirst(rolesBefore, rolesNow, homeSummary, observation, evaluation) is ProtectionNotification endNotification)
        {
            notifications.Add(endNotification);
        }

        if (mayAnnounceWhoIsAskedFirst
            && DescribeRuleForEveryName(rolesBefore, rolesNow, homeSummary, evaluation) is ProtectionNotification ruleNotification)
        {
            notifications.Add(ruleNotification);
        }

        return notifications;
    }

    /// <summary>
    /// The notification for a VPN that starts to be asked first. Its title is the
    /// state's name, so that the notification, the icon and Home use one name. It says
    /// which of the person's own connections it comes before, with who answers there in
    /// the card's words, and that the person's settings are unchanged.
    /// </summary>
    private static ProtectionNotification? DescribeAskedFirst(HomeEvidenceRow vpnCard, HomeSummary homeSummary)
    {
        // The first of the person's own cards is the one Windows prefers among them.
        // Without one there is no setting of theirs to speak of.
        HomeEvidenceRow? ownCard = homeSummary.EvidenceRows.FirstOrDefault(row => row.Group == HomeConnectionGroup.WifiAndEthernet);
        if (ownCard is null)
        {
            return null;
        }

        // "Quad9 on Ethernet"; "your router on Wi-Fi", in lower case inside the
        // sentence; and for a label that names nobody ("Not recognized"), the
        // connection alone.
        string label = ownCard.ProviderLabel;
        string ownDns = label.StartsWith("Not ", StringComparison.Ordinal) ? $"the DNS servers of {ownCard.ConnectionName}"
            : label.StartsWith("Your ", StringComparison.Ordinal) || label.StartsWith("A ", StringComparison.Ordinal) ? $"{char.ToLowerInvariant(label[0])}{label[1..]} on {ownCard.ConnectionName}"
            : $"{label} on {ownCard.ConnectionName}";

        return new ProtectionNotification(
            ProtectionNotificationKind.VpnDnsServersComeFirst,
            DnsProtectionDescriber.DescribeState(DnsProtectionState.DnsViaVpn),
            $"\"{vpnCard.ConnectionName}\" ({vpnCard.Source}) connected, and Windows now puts its DNS servers first, before {ownDns}. Your settings are unchanged and come first again when it disconnects.");
    }

    /// <summary>
    /// The notification for the name-resolution rule for every name: it appeared, its
    /// DNS servers changed, or it is gone. The words are those of the History entry.
    /// DNS Guardian never sets such a rule, and says so when one appears.
    /// </summary>
    private static ProtectionNotification? DescribeRuleForEveryName(
        VpnLookupRoles? rolesBefore,
        VpnLookupRoles rolesNow,
        HomeSummary homeSummary,
        DnsProtectionEvaluation evaluation)
    {
        if (rolesBefore is null || string.Equals(rolesBefore.RuleForEveryNameServers, rolesNow.RuleForEveryNameServers, StringComparison.Ordinal))
        {
            return null;
        }

        string titleOfTheState = DnsProtectionDescriber.DescribeState(DnsProtectionState.DnsViaRule);
        if (rolesNow.RuleForEveryNameServers is not null)
        {
            return new ProtectionNotification(
                ProtectionNotificationKind.RuleForEveryNameSet,
                titleOfTheState,
                rolesBefore.RuleForEveryNameServers is null
                    ? DnsConfigurationChangeEvent.DescribeRuleAppeared(rolesNow.WhereTheRuleSends!)
                    : DnsConfigurationChangeEvent.DescribeRuleChanged(rolesNow.WhereTheRuleSends!));
        }

        // Gone. The title is the state that follows. The person's own connection comes
        // first again unless a VPN is asked first now, which its own notification says.
        string gone = DnsConfigurationChangeEvent.DescribeRuleGone(rolesBefore.WhereTheRuleSends);
        HomeEvidenceRow? ownCard = homeSummary.EvidenceRows.FirstOrDefault(row => row.Group == HomeConnectionGroup.WifiAndEthernet);
        string whoComesFirst = rolesNow.AdapterIdAskedFirst is not null || ownCard is null ? string.Empty
            : ownCard.ProviderLabel.StartsWith("Not ", StringComparison.Ordinal) ? $" The DNS servers of {ownCard.ConnectionName} come first again."
            : $" {ownCard.ProviderLabel} on {ownCard.ConnectionName} comes first again.";
        return new ProtectionNotification(
            ProtectionNotificationKind.RuleForEveryNameGone,
            DnsProtectionDescriber.DescribeState(evaluation.StateAtTheTop),
            $"{gone}{whoComesFirst}");
    }

    /// <summary>
    /// The notification for a VPN that is no longer asked first while no other VPN took
    /// its place: the person's own connection comes first again. Its title is the name
    /// of the state shown again, whatever it is. The text says which connection comes
    /// first again and who answers there, and how it is set when that is not secured.
    /// </summary>
    private static ProtectionNotification? DescribeNoLongerAskedFirst(
        VpnLookupRoles? rolesBefore,
        VpnLookupRoles rolesNow,
        HomeSummary homeSummary,
        DnsObservation observation,
        DnsProtectionEvaluation evaluation)
    {
        if (rolesBefore?.AdapterIdAskedFirst is null || rolesNow.AdapterIdAskedFirst is not null)
        {
            return null;
        }

        // "Disconnected" only when Windows no longer reports it as connected. A VPN
        // that is still connected and merely no longer preferred is said as that.
        bool isStillConnected = observation.Adapters.Any(adapter =>
            adapter.Configuration.AdapterId == rolesBefore.AdapterIdAskedFirst && adapter.Configuration.IsOperational);
        string whatHappened = isStillConnected ? "is no longer asked first" : "disconnected";
        string sentenceAboutTheVpn = $"\"{rolesBefore.NameAskedFirst}\" ({rolesBefore.SourceAskedFirst}) {whatHappened}.";

        HomeEvidenceRow? ownCard = homeSummary.EvidenceRows.FirstOrDefault(row => row.Group == HomeConnectionGroup.WifiAndEthernet);
        string title = DnsProtectionDescriber.DescribeState(evaluation.StateAtTheTop);
        if (ownCard is null)
        {
            return new ProtectionNotification(ProtectionNotificationKind.VpnNoLongerAskedFirst, title, sentenceAboutTheVpn);
        }

        // "Quad9 on Ethernet 2 comes first again."; for a label that names nobody
        // ("Not recognized"), the connection alone.
        string whoComesFirst = ownCard.ProviderLabel.StartsWith("Not ", StringComparison.Ordinal)
            ? $"The DNS servers of {ownCard.ConnectionName} come first again"
            : $"{ownCard.ProviderLabel} on {ownCard.ConnectionName} comes first again";
        bool isNotSecured = evaluation.State is DnsProtectionState.DnsNotSecured or DnsProtectionState.DnsPartlySecured;
        string howItIsSet = isNotSecured ? $", {ownCard.SettingWithoutConnectionNameInPlainWords}" : string.Empty;

        return new ProtectionNotification(
            ProtectionNotificationKind.VpnNoLongerAskedFirst,
            title,
            $"{sentenceAboutTheVpn} {whoComesFirst}{howItIsSet}.");
    }
}

/// <summary>
/// Follows the observations in turn and gives the notifications about VPNs and virtual
/// networks, holding back those about who is asked first when they would repeat.
/// </summary>
/// <remarks>
/// <para>
/// A tunnel that drops and reconnects again and again would raise the same pair of
/// notifications each time. So at most <see cref="MostAnnouncementsInTheWindow"/>
/// notifications about who is asked first, one pair, are raised within
/// <see cref="Window"/>. Further ones are held back. What the person was last told is
/// remembered, and the next observation after the window is compared with that, not
/// with the observation before: so when the tunnel ends up in the other state than
/// the one last announced, that is said then, once, and when it ends up where the
/// last notification left it, nothing more is said. <see cref="HeldBackUntilUtc"/> tells
/// the caller when to read Windows again for this.
/// </para>
/// <para>
/// "Asked for some names" is compared with the observation before, as it has no pair.
/// Nothing here can change DNS.
/// </para>
/// </remarks>
public sealed class VpnNotificationTracker
{
    /// <summary>The time within which one pair of notifications about who is asked first may be raised.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    /// <summary>The most such notifications within <see cref="Window"/>: connected and disconnected, once each.</summary>
    public const int MostAnnouncementsInTheWindow = 2;

    private readonly List<DateTimeOffset> timesOfAnnouncements = [];
    private VpnLookupRoles? rolesAtTheObservationBefore;
    private VpnLookupRoles? rolesLastAnnounced;

    /// <summary>
    /// When a notification about who is asked first is being held back: the time from
    /// which it may be raised. Null when nothing is held back.
    /// </summary>
    public DateTimeOffset? HeldBackUntilUtc { get; private set; }

    /// <summary>Takes one observation, from the debounced reevaluation, and returns the notifications to show.</summary>
    /// <param name="newChanges">The configuration changes found in this observation.</param>
    /// <param name="homeSummary">Home's description of the observation.</param>
    /// <param name="observation">The observation.</param>
    /// <param name="evaluation">Its evaluation.</param>
    /// <param name="isStateAlreadyAnnounced">True when this observation already led to a notification about the state of the person's own connections.</param>
    public IReadOnlyList<ProtectionNotification> Advance(
        IReadOnlyList<DnsConfigurationChangeEvent> newChanges,
        HomeSummary homeSummary,
        DnsObservation observation,
        DnsProtectionEvaluation evaluation,
        bool isStateAlreadyAnnounced)
    {
        ArgumentNullException.ThrowIfNull(observation);

        DateTimeOffset now = observation.ObservedAtUtc;
        VpnLookupRoles rolesNow = VpnLookupRoles.From(observation);
        timesOfAnnouncements.RemoveAll(time => now - time >= Window);
        bool mayAnnounceWhoIsAskedFirst = timesOfAnnouncements.Count < MostAnnouncementsInTheWindow;

        // "Asked first" is compared with what the person was last told; "asked for
        // some names" with the observation before.
        VpnLookupRoles? rolesToCompareWith = rolesAtTheObservationBefore is null || rolesLastAnnounced is null
            ? null
            : rolesLastAnnounced with { AdapterIdsAskedForSomeNames = rolesAtTheObservationBefore.AdapterIdsAskedForSomeNames };

        IReadOnlyList<ProtectionNotification> notifications = VpnConnectedNotificationPolicy.Decide(
            newChanges,
            homeSummary,
            observation,
            evaluation,
            rolesToCompareWith,
            isStateAlreadyAnnounced,
            mayAnnounceWhoIsAskedFirst);

        int announcementsAboutWhoIsAskedFirst = notifications.Count(notification =>
            notification.Kind is ProtectionNotificationKind.VpnDnsServersComeFirst
                or ProtectionNotificationKind.VpnNoLongerAskedFirst
                or ProtectionNotificationKind.RuleForEveryNameSet
                or ProtectionNotificationKind.RuleForEveryNameGone);
        bool isWhoIsAskedFirstAsLastAnnounced = rolesLastAnnounced is not null && rolesLastAnnounced.HasTheSameAskedFirstAs(rolesNow);

        HeldBackUntilUtc = null;
        if (rolesLastAnnounced is null || announcementsAboutWhoIsAskedFirst > 0 || isWhoIsAskedFirstAsLastAnnounced || mayAnnounceWhoIsAskedFirst)
        {
            // Said now, or nothing to say, or said by the notification about the
            // state: from here on this is what the person knows.
            for (int announcement = 0; announcement < announcementsAboutWhoIsAskedFirst; announcement++)
            {
                timesOfAnnouncements.Add(now);
            }

            rolesLastAnnounced = rolesNow;
        }
        else
        {
            // Held back. The oldest announcement in the window leaves it first.
            HeldBackUntilUtc = timesOfAnnouncements.Min() + Window;
        }

        rolesAtTheObservationBefore = rolesNow;
        return notifications;
    }
}
