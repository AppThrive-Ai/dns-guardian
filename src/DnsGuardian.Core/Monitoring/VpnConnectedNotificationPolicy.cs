using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>What one observation led to for the notification about a VPN or virtual network.</summary>
/// <param name="ConnectedAdapterIds">The VPN or virtual networks with their own DNS that are connected now: what to compare the next observation with.</param>
/// <param name="Notifications">One notification for each that was not connected at the observation before. Usually none.</param>
public sealed record VpnConnectedNotificationStep(
    IReadOnlySet<Guid> ConnectedAdapterIds,
    IReadOnlyList<ProtectionNotification> Notifications);

/// <summary>
/// Decides when the person is told that a VPN or virtual network with its own DNS
/// servers has connected (owner's decision of 2026-12-09, request 9 part F3).
/// </summary>
/// <remarks>
/// <para>
/// Once when such an adapter appears while the app is running; never for the first
/// observation after the app starts, never again while it stays connected, and not when
/// it disconnects. The state at the top does not change with a VPN, so without this
/// nothing would say that some lookups may now go elsewhere.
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

    /// <summary>Compares the VPN or virtual networks connected now with those connected before.</summary>
    /// <param name="adapterIdsConnectedBefore">
    /// Those connected at the observation before, or null when this is the first
    /// observation since the app started: what is connected then is taken as known.
    /// </param>
    /// <param name="homeSummary">Home's description of the observation made now: the cards' own words are used.</param>
    /// <param name="observation">The observation made now, from the debounced reevaluation.</param>
    public static VpnConnectedNotificationStep Advance(
        IReadOnlySet<Guid>? adapterIdsConnectedBefore,
        HomeSummary homeSummary,
        DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);
        ArgumentNullException.ThrowIfNull(observation);

        List<ObservedNetworkAdapter> connectedNow = observation.ActiveVpnOrVirtualAdaptersWithDns.ToList();
        HashSet<Guid> connectedAdapterIds = connectedNow.Select(adapter => adapter.Configuration.AdapterId).ToHashSet();
        if (adapterIdsConnectedBefore is null)
        {
            return new VpnConnectedNotificationStep(connectedAdapterIds, []);
        }

        List<ProtectionNotification> notifications = [];
        foreach (ObservedNetworkAdapter adapter in connectedNow)
        {
            if (adapterIdsConnectedBefore.Contains(adapter.Configuration.AdapterId))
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

        return new VpnConnectedNotificationStep(connectedAdapterIds, notifications);
    }
}
