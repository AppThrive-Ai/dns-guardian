using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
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
    /// Whether to offer <c>Restore previous settings</c>, on the DNS setting page and on a result
    /// card: exactly when the app's own note says that DNS Guardian made a change that
    /// was kept, has not put those settings back since, and nothing else has changed the
    /// DNS settings of the same connections since (<see cref="KeptDnsChange"/>).
    /// </summary>
    /// <param name="keptChange">The app's note, or null when there is none.</param>
    public static bool ShouldOfferRestore(KeptDnsChange? keptChange)
    {
        return keptChange is not null;
    }
}
