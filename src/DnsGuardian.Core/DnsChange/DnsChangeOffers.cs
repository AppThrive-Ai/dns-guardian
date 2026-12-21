using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.DnsChange;

/// <summary>For whom the servers set by hand on the active Wi-Fi connections were set.</summary>
public enum WifiSettingScope
{
    /// <summary>No active Wi-Fi connection has servers set by hand.</summary>
    NotSet = 0,

    /// <summary>Only for the Wi-Fi network the PC is connected to.</summary>
    ConnectedNetworkOnly = 1,

    /// <summary>For every Wi-Fi network, as the adapter's own list.</summary>
    EveryNetwork = 2,
}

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
        return observation.ManagementCandidates.All(adapter =>
            HasTheProfilesServersOrDoesNotCarryTheFamily(adapter, profile.Ipv4Resolvers, AddressFamily.InterNetwork)
            && HasTheProfilesServersOrDoesNotCarryTheFamily(adapter, profile.Ipv6Resolvers, AddressFamily.InterNetworkV6));
    }

    /// <summary>
    /// True when the connection has exactly the profile's servers of one address family,
    /// or has none because it does not carry that family at all.
    /// </summary>
    /// <remarks>
    /// On a connection with IPv6 switched off, Windows reports no IPv6 DNS server
    /// whatever is set. Seen on build 0.1.1145.0: after <c>Use Quad9</c> the page still
    /// offered <c>Use Quad9</c>, with <c>Recommended</c>, and Home said "Quad9, set in
    /// Windows". That a family is not carried is taken only from Windows reporting an
    /// interface for the other family and none for this one; when Windows reports
    /// neither, nothing is known and the choice stays offered.
    /// </remarks>
    private static bool HasTheProfilesServersOrDoesNotCarryTheFamily(ObservedNetworkAdapter adapter, IReadOnlyList<IPAddress> profileServersOfTheFamily, AddressFamily addressFamily)
    {
        HashSet<IPAddress> serversOfTheFamily = adapter.GetDnsServers(addressFamily)
            .Where(server => !server.IsWindowsPlaceholderAddress)
            .Select(server => server.ServerAddress)
            .ToHashSet();
        if (serversOfTheFamily.SetEquals(profileServersOfTheFamily))
        {
            return true;
        }

        bool isIpv6 = addressFamily == AddressFamily.InterNetworkV6;
        uint? metricOfTheFamily = isIpv6 ? adapter.Configuration.Ipv6InterfaceMetric : adapter.Configuration.Ipv4InterfaceMetric;
        uint? metricOfTheOtherFamily = isIpv6 ? adapter.Configuration.Ipv4InterfaceMetric : adapter.Configuration.Ipv6InterfaceMetric;
        return serversOfTheFamily.Count == 0 && metricOfTheFamily is null && metricOfTheOtherFamily is not null;
    }

    /// <summary>
    /// For whom the DNS servers set by hand on the active Wi-Fi connections were set: every
    /// Wi-Fi network (the adapter's own list), or the connected network only.
    /// </summary>
    /// <remarks>
    /// A PC that already has Quad9 for every Wi-Fi network keeps it until the person changes
    /// it, so this is how the DNS options page tells the two apart. A connection that holds
    /// servers for every network counts as that even when another holds them for its
    /// network only, because Use Quad9 would still change the first.
    /// </remarks>
    public static WifiSettingScope FindWifiSettingScope(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<NetworkAdapterDnsConfiguration> wifiConnections = observation.ManagementCandidates
            .Where(adapter => adapter.Assessment.Category == AdapterCategory.PhysicalWifi)
            .Select(adapter => adapter.Configuration)
            .ToList();

        if (wifiConnections.Any(adapter => adapter.Ipv4ManualSettingScope == ManualSettingScope.AllNetworks
            || adapter.Ipv6ManualSettingScope == ManualSettingScope.AllNetworks))
        {
            return WifiSettingScope.EveryNetwork;
        }

        return wifiConnections.Any(adapter => adapter.Ipv4ManualSettingScope == ManualSettingScope.ConnectedNetworkOnly
            || adapter.Ipv6ManualSettingScope == ManualSettingScope.ConnectedNetworkOnly)
            ? WifiSettingScope.ConnectedNetworkOnly
            : WifiSettingScope.NotSet;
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
    /// Whether to offer <c>Restore previous settings</c>, on the DNS options page and on a result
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
