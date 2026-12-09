using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// Decides which DNS changes the window offers, so that it does not offer one that would
/// change nothing: Windows would ask for approval, and the answer would be "Nothing was
/// changed". Reads nothing and changes nothing.
/// </summary>
/// <remarks>
/// This only decides what is offered. It is not a check the change relies on: the
/// elevated helper reads the settings itself and decides for itself whether there is
/// anything to change. Every answer here leans toward offering: a choice is called "in
/// use" only when the observation shows exactly what the helper would set.
/// </remarks>
public static class DnsChangeOffers
{
    /// <summary>
    /// True when every connection DNS Guardian changes already has exactly the profile's
    /// servers, each with encryption required. False when there is no such connection.
    /// </summary>
    public static bool IsProfileInUse(DnsObservation observation, DnsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(profile);

        if (DnsChangeCoordinator.FindProfileVerificationProblem(observation, profile) is not null)
        {
            return false;
        }

        // The check above accepts a connection that has some of the profile's servers.
        // The helper would still add the missing ones, so that is not "in use".
        HashSet<IPAddress> profileServers = [.. profile.AllResolvers];
        return observation.ManagementCandidates.All(adapter => profileServers.SetEquals(
            adapter.GetDnsServers(AddressFamily.InterNetwork)
                .Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6))
                .Where(server => !server.IsWindowsPlaceholderAddress)
                .Select(server => server.ServerAddress)));
    }

    /// <summary>
    /// True when every connection DNS Guardian changes takes its DNS servers from the
    /// network and has no encrypted-DNS settings of its own. False when there is no such
    /// connection.
    /// </summary>
    public static bool IsAutomaticDnsInUse(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<ObservedNetworkAdapter> managementCandidates = observation.ManagementCandidates.ToList();
        return managementCandidates.Count > 0 && managementCandidates.All(adapter =>
            adapter.Configuration.Ipv4DnsServerSource != DnsServerSource.ManuallyConfigured
            && adapter.Configuration.Ipv6DnsServerSource != DnsServerSource.ManuallyConfigured
            && adapter.Configuration.DnsOverHttpsServerSettings.Count == 0);
    }

    /// <summary>
    /// Whether to offer <c>Restore previous settings</c>. It is offered when DNS
    /// Guardian's own history says DNS Guardian made the last change and has not
    /// restored since, and whenever that cannot be told.
    /// </summary>
    /// <param name="recentChanges">The change history, oldest first.</param>
    /// <param name="wasLastOwnChangeARestore">
    /// True when the last change DNS Guardian made since it was started was a restore;
    /// false when it was another change; null when it has made none since it was
    /// started, so that the history alone cannot say which kind its last one was.
    /// </param>
    public static bool ShouldOfferRestore(IReadOnlyList<DnsConfigurationChangeEvent> recentChanges, bool? wasLastOwnChangeARestore)
    {
        ArgumentNullException.ThrowIfNull(recentChanges);

        // An empty history says nothing: it may have been cleared.
        if (recentChanges.Count == 0)
        {
            return wasLastOwnChangeARestore != true;
        }

        // Someone or something else changed the settings last. The saved settings are
        // from before DNS Guardian's change, not from before theirs.
        if (recentChanges[^1].Attribution != DnsChangeAttribution.DnsGuardian)
        {
            return false;
        }

        return wasLastOwnChangeARestore != true;
    }
}
