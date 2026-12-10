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
/// A notification only informs. It never changes DNS, and nothing is put back or
/// "repaired" because a VPN connected (AGENTS.md, "Network-change event rule").
/// </para>
/// </remarks>
public static class VpnConnectedNotificationPolicy
{
    /// <summary>The notification's title.</summary>
    public const string Title = "VPN or virtual network connected";

    /// <summary>Finds the VPN or virtual networks that were seen with DNS servers for the first time in this observation.</summary>
    /// <param name="newChanges">The configuration changes found in this observation (<see cref="DnsMonitoringStep.NewChanges"/>).</param>
    /// <param name="homeSummary">Home's description of the observation made now: the cards' own words are used.</param>
    /// <param name="observation">The observation made now, from the debounced reevaluation.</param>
    /// <returns>One notification for each. Usually none.</returns>
    public static IReadOnlyList<ProtectionNotification> Decide(
        IReadOnlyList<DnsConfigurationChangeEvent> newChanges,
        HomeSummary homeSummary,
        DnsObservation observation)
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

        List<ProtectionNotification> notifications = [];
        foreach (ObservedNetworkAdapter adapter in observation.ActiveVpnOrVirtualAdaptersWithDns)
        {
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
}
