using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>
/// Which VPNs or virtual networks Windows asked for lookups at one observation: what the
/// next observation is compared with.
/// </summary>
/// <param name="AdapterIdAskedFirst">The one asked first, or null.</param>
/// <param name="AdapterIdsAskedForSomeNames">Those that rules send particular names to.</param>
public sealed record VpnLookupRoles(Guid? AdapterIdAskedFirst, IReadOnlySet<Guid> AdapterIdsAskedForSomeNames)
{
    /// <summary>Reads the roles from one observation.</summary>
    public static VpnLookupRoles From(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return new VpnLookupRoles(
            observation.VpnOrVirtualNetworkAskedFirst?.Configuration.AdapterId,
            observation.VpnOrVirtualNetworksAskedForSomeNames.Select(adapter => adapter.Configuration.AdapterId).ToHashSet());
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
/// before or not. Nothing is said when a VPN disconnects, with one exception: when DNS
/// via VPN ends and the person's own connections are not secured, the state that is
/// shown again is said, because the icon changes to it and nothing else would say why.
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
    /// <param name="rolesBefore">The roles at the observation before, or null for the first observation compared since the app started.</param>
    /// <param name="isStateAlreadyAnnounced">True when this observation already led to a notification about the state of the person's own connections. The state is then not said a second time.</param>
    /// <returns>The notifications to show. Usually none.</returns>
    public static IReadOnlyList<ProtectionNotification> Decide(
        IReadOnlyList<DnsConfigurationChangeEvent> newChanges,
        HomeSummary homeSummary,
        DnsObservation observation,
        DnsProtectionEvaluation evaluation,
        VpnLookupRoles? rolesBefore,
        bool isStateAlreadyAnnounced = false)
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

        if (DescribeStateShownAgain(rolesBefore, rolesNow, evaluation, isStateAlreadyAnnounced) is ProtectionNotification stateNotification)
        {
            notifications.Add(stateNotification);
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
    /// When DNS via VPN ends, the state of the person's own connections is shown again.
    /// Back to DNS Secured nothing is wrong and nothing is said. Back to anything else
    /// that state is said, unless this observation already announced it.
    /// </summary>
    private static ProtectionNotification? DescribeStateShownAgain(
        VpnLookupRoles? rolesBefore,
        VpnLookupRoles rolesNow,
        DnsProtectionEvaluation evaluation,
        bool isStateAlreadyAnnounced)
    {
        bool hasDnsViaVpnEnded = rolesBefore?.AdapterIdAskedFirst is not null && rolesNow.AdapterIdAskedFirst is null;
        if (!hasDnsViaVpnEnded || isStateAlreadyAnnounced)
        {
            return null;
        }

        const string noLongerFirst = "Windows no longer asks a VPN or virtual network first.";
        return evaluation.State switch
        {
            DnsProtectionState.DnsNotSecured => new ProtectionNotification(
                ProtectionNotificationKind.DnsNoLongerSecured,
                DnsProtectionDescriber.DescribeState(evaluation.State),
                $"{noLongerFirst} Lookups on your own connections are not set to be encrypted."),
            DnsProtectionState.DnsPartlySecured => new ProtectionNotification(
                ProtectionNotificationKind.ProtectionReduced,
                DnsProtectionDescriber.DescribeState(evaluation.State),
                $"{noLongerFirst} On your own connections Windows may fall back to unencrypted DNS."),
            _ => null,
        };
    }
}
