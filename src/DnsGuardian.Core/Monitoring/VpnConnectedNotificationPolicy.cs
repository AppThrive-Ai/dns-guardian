using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>
/// Decides when the person is told that a VPN or virtual network with its own DNS
/// servers has connected (owner's decisions of 2026-12-09, request 9 part F3, and of
/// 2026-12-10 after the re-check of build 0.1.1110.0).
/// </summary>
/// <remarks>
/// <para>
/// Once for each such adapter: at the observation in which DNS Guardian sees it with
/// DNS servers for the first time. Not again when the same one disconnects and
/// connects, also not after DNS Guardian was closed and started, because the adapters
/// seen are remembered between runs (<see cref="DnsMonitoringState.LastObservedAdapters"/>).
/// Nothing is said when it disconnects. The state at the top does not change with a
/// VPN, so without this nothing would say that some lookups may now go elsewhere.
/// </para>
/// <para>
/// "For the first time" is what the History page calls "First seen": the same
/// comparison decides both, so that the notification and the History row agree. The
/// very first observation DNS Guardian makes on a PC records nothing and announces
/// nothing: there is nothing to compare it with.
/// </para>
/// <para>
/// One case is said every time, whether the VPN was seen before or not (owner,
/// 2026-12-10): the VPN's DNS servers now come first in Windows' order, ahead of the
/// person's own connection (<see cref="DnsObservation.AdapterWhoseDnsServersWindowsPutsFirst"/>),
/// and did not at the observation before. The DNS the person set on Wi-Fi, Ethernet
/// or cellular is then no longer the first Windows turns to, although nothing in those
/// settings changed, and the state at the top does not show it. The notification
/// names the tunnel and says what it means for those settings. What is found at the
/// first observation after the app starts is taken as known, and nothing is said
/// when the order goes back.
/// </para>
/// <para>
/// A notification only informs. It never changes DNS, and nothing is put back or
/// "repaired" because a VPN connected (AGENTS.md, "Network-change event rule").
/// </para>
/// </remarks>
public static class VpnConnectedNotificationPolicy
{
    /// <summary>The notification's title.</summary>
    public const string Title = "VPN or virtual network connected";

    /// <summary>The title when a VPN's DNS servers now come first.</summary>
    public const string DnsServersComeFirstTitle = "A VPN's DNS now comes first";

    /// <summary>
    /// Finds the VPN or virtual network whose DNS servers Windows now puts first, and
    /// those that were seen with DNS servers for the first time in this observation.
    /// </summary>
    /// <param name="newChanges">The configuration changes found in this observation (<see cref="DnsMonitoringStep.NewChanges"/>).</param>
    /// <param name="homeSummary">Home's description of the observation made now: the cards' own words are used.</param>
    /// <param name="observation">The observation made now, from the debounced reevaluation.</param>
    /// <param name="hasDnsOrderToCompareWith">False for the first observation compared since the app started: the order found then is taken as known.</param>
    /// <param name="adapterIdPutFirstBefore">The adapter whose DNS servers Windows put first at the observation before, or null when that could not be said.</param>
    /// <returns>One notification for each VPN or virtual network there is something to say about. Usually none.</returns>
    public static IReadOnlyList<ProtectionNotification> Decide(
        IReadOnlyList<DnsConfigurationChangeEvent> newChanges,
        HomeSummary homeSummary,
        DnsObservation observation,
        bool hasDnsOrderToCompareWith = false,
        Guid? adapterIdPutFirstBefore = null)
    {
        ArgumentNullException.ThrowIfNull(newChanges);
        ArgumentNullException.ThrowIfNull(homeSummary);
        ArgumentNullException.ThrowIfNull(observation);

        // An adapter that was seen before without DNS servers, and has them now, is
        // also seen with its own DNS for the first time.
        HashSet<Guid> adapterIdsSeenWithDnsForTheFirstTime = newChanges
            .Where(change => change.PreviousConfiguration is null || !change.PreviousConfiguration.HasDnsServers)
            .Select(change => change.NewConfiguration.AdapterId)
            .ToHashSet();

        Guid? adapterIdPutFirstNow = observation.AdapterWhoseDnsServersWindowsPutsFirst?.Configuration.AdapterId;
        bool hasTheOrderChanged = hasDnsOrderToCompareWith && adapterIdPutFirstNow is not null && adapterIdPutFirstNow != adapterIdPutFirstBefore;

        List<ProtectionNotification> notifications = [];
        foreach (ObservedNetworkAdapter adapter in observation.ActiveVpnOrVirtualAdaptersWithDns)
        {
            bool doItsDnsServersNowComeFirst = hasTheOrderChanged && adapter.Configuration.AdapterId == adapterIdPutFirstNow;
            if (doItsDnsServersNowComeFirst
                && DescribeDnsServersNowFirst(adapter, homeSummary, observation, adapterIdPutFirstBefore) is ProtectionNotification orderNotification)
            {
                // This says that the VPN connected as well, so it is the only one.
                notifications.Add(orderNotification);
                continue;
            }

            if (!adapterIdsSeenWithDnsForTheFirstTime.Contains(adapter.Configuration.AdapterId))
            {
                continue;
            }

            HomeEvidenceRow? card = homeSummary.EvidenceRows.FirstOrDefault(row =>
                row.Group == HomeConnectionGroup.VpnOrVirtualNetwork
                && row.ConnectionName == adapter.Configuration.AdapterDisplayName);
            if (card is null)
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
                $"\"{card.ConnectionName}\" ({card.Source}) uses {whoAnswers} · {assessment}. Not managed by DNS Guardian."));
        }

        return notifications;
    }

    /// <summary>
    /// The notification for a VPN whose DNS servers Windows now puts first. It says
    /// which of the person's own connections they come before, with who answers there
    /// in the card's words, and that the person's settings are unchanged.
    /// </summary>
    private static ProtectionNotification? DescribeDnsServersNowFirst(
        ObservedNetworkAdapter vpnAdapter,
        HomeSummary homeSummary,
        DnsObservation observation,
        Guid? adapterIdPutFirstBefore)
    {
        HomeEvidenceRow? vpnCard = homeSummary.EvidenceRows.FirstOrDefault(row =>
            row.Group == HomeConnectionGroup.VpnOrVirtualNetwork
            && row.ConnectionName == vpnAdapter.Configuration.AdapterDisplayName);

        // The person's own connection that came first before, or else the first of
        // their own cards. Without one there is no setting of theirs to speak of.
        string? nameOfConnectionPutFirstBefore = observation.Adapters
            .FirstOrDefault(adapter => adapter.Configuration.AdapterId == adapterIdPutFirstBefore)?.Configuration.AdapterDisplayName;
        List<HomeEvidenceRow> ownCards = homeSummary.EvidenceRows.Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet).ToList();
        HomeEvidenceRow? ownCard = ownCards.FirstOrDefault(row => row.ConnectionName == nameOfConnectionPutFirstBefore) ?? ownCards.FirstOrDefault();
        if (vpnCard is null || ownCard is null)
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
            DnsServersComeFirstTitle,
            $"\"{vpnCard.ConnectionName}\" ({vpnCard.Source}) connected, and Windows now puts its DNS servers first, before {ownDns}. Your settings are unchanged and come first again when it disconnects.");
    }
}
