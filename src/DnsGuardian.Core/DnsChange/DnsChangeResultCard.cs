using DnsGuardian.Core.Monitoring;

namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// When the card on Home with the result of a DNS change no longer describes what
/// Windows holds.
/// </summary>
/// <remarks>
/// The card ("Quad9 is set on Ethernet", "DNS now comes from the network") stays on
/// Home until the person closes it or starts another change. When the settings of one
/// of the person's own connections are then changed by something else, in Windows
/// Settings or by the network, the card went on saying what was no longer so, with
/// <c>Restore previous settings</c> beside it (acceptance run on build 0.1.1166.0).
/// It is closed then. History keeps the record of both changes, and
/// <c>Your previous settings</c> on the DNS options page follows its own rule
/// (<see cref="KeptDnsChange.AfterChangesWereNoticed"/>). Pure: it decides nothing
/// about DNS.
/// </remarks>
public static class DnsChangeResultCard
{
    /// <summary>
    /// True when one of the changes just noticed is a change DNS Guardian did not make
    /// to a connection it manages. A connection seen for the first time is no change
    /// to what a card says, and neither is anything on a VPN or virtual network.
    /// </summary>
    /// <param name="newChanges">The changes the last reading added to the history.</param>
    /// <param name="ownConnectionIds">The person's own connections: the only ones DNS Guardian changes.</param>
    public static bool IsOutdatedBy(IEnumerable<DnsConfigurationChangeEvent> newChanges, IReadOnlySet<Guid> ownConnectionIds)
    {
        ArgumentNullException.ThrowIfNull(newChanges);
        ArgumentNullException.ThrowIfNull(ownConnectionIds);

        return newChanges.Any(change =>
            change.Attribution is DnsChangeAttribution.Unknown or DnsChangeAttribution.NetworkContext
            && change.PreviousConfiguration is not null
            && ownConnectionIds.Contains(change.NewConfiguration.AdapterId));
    }
}
