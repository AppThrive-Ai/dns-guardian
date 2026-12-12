using System.Net;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.DnsChange;

/// <summary>What Windows holds as the DNS setting of the person's active Wi-Fi and Ethernet connections, as one of a few kinds.</summary>
public enum DnsSettingKind
{
    /// <summary>No active Wi-Fi or Ethernet connection was found, so nothing is in use.</summary>
    NoConnection = 0,

    /// <summary>Exactly what <c>Use Quad9</c> sets.</summary>
    Quad9 = 1,

    /// <summary>Exactly what <c>Quad9 without malware blocking</c> sets.</summary>
    Quad9WithoutMalwareBlocking = 2,

    /// <summary>DNS servers come from the network, with no encrypted-DNS settings.</summary>
    Automatic = 3,

    /// <summary>The servers of one recognized provider, set in Windows.</summary>
    ProviderSetInWindows = 4,

    /// <summary>DNS servers set in Windows that are not all of one recognized provider.</summary>
    ServersSetInWindows = 5,

    /// <summary>The connections do not all have the same setting.</summary>
    DifferentOnDifferentConnections = 6,
}

/// <summary>The DNS setting in use, as a kind and in words.</summary>
/// <param name="Kind">Which kind it is.</param>
/// <param name="Name">
/// The words after "In use: " on Home's card: "Quad9", "automatic, from your network",
/// "Cloudflare, set in Windows", "DNS servers set in Windows", "different settings on
/// different connections".
/// </param>
public sealed record DnsSettingInUse(DnsSettingKind Kind, string Name)
{
    /// <summary>The description of Home's card <c>DNS setting</c>.</summary>
    public string DescriptionOnHome => Kind == DnsSettingKind.NoConnection ? Name : $"In use: {Name}";

    /// <summary>The same words as the title of a row, with a capital first letter.</summary>
    public string NameAsTitle => char.ToUpperInvariant(Name[0]) + Name[1..];
}

/// <summary>
/// Says which DNS setting is in use and what the saved previous settings were (request
/// 17, part E). Pure: it restates what was observed and what the change history already
/// holds. It reads nothing, stores nothing, and decides nothing about a change.
/// </summary>
public static class DnsSettingDescriber
{
    /// <summary>The words for DNS servers that come from the network.</summary>
    public const string AutomaticFromYourNetwork = "automatic, from your network";

    /// <summary>The second choice as its row on the DNS setting page names it.</summary>
    private const string Quad9WithoutMalwareBlocking = "Quad9 without malware blocking";

    private const string ServersSetInWindows = "DNS servers set in Windows";

    private const string DifferentSettings = "different settings on different connections";

    /// <summary>
    /// The setting in use on the connections DNS Guardian changes: the person's active
    /// Wi-Fi and Ethernet connections.
    /// </summary>
    /// <param name="observation">What was read from Windows.</param>
    /// <param name="recognizedProviders">The providers DNS Guardian knows by name.</param>
    public static DnsSettingInUse Describe(DnsObservation observation, IReadOnlyList<DnsProvider> recognizedProviders)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(recognizedProviders);

        List<ObservedNetworkAdapter> connections = observation.ManagementCandidates.ToList();
        if (connections.Count == 0)
        {
            return new DnsSettingInUse(DnsSettingKind.NoConnection, "No active Wi-Fi or Ethernet connection");
        }

        // The same checks that decide whether a choice's button is shown, so that the
        // card on Home and the page never disagree.
        if (DnsChangeOffers.IsProfileInUse(observation, DnsProfile.Quad9Secure))
        {
            return new DnsSettingInUse(DnsSettingKind.Quad9, DnsProfile.Quad9Secure.DisplayName);
        }

        if (DnsChangeOffers.IsProfileInUse(observation, DnsProfile.Quad9WithoutMalwareBlocking))
        {
            return new DnsSettingInUse(DnsSettingKind.Quad9WithoutMalwareBlocking, Quad9WithoutMalwareBlocking);
        }

        if (DnsChangeOffers.IsAutomaticDnsInUse(observation))
        {
            return new DnsSettingInUse(DnsSettingKind.Automatic, AutomaticFromYourNetwork);
        }

        // Neither choice is in use by the checks above, which know which address
        // families a connection carries. The naming below does not: it also names
        // saved settings, of which only the servers are kept, and so it takes one
        // family's servers alone for a choice. Seen on build 0.1.1147.0 with only
        // Quad9's IPv4 servers typed in Windows Settings on a connection that carries
        // IPv6: the row read "In use" and had no button, although Use Quad9 would
        // still have set the IPv6 servers. Such a setting is named as servers set in
        // Windows, and the choice stays offered.
        DnsSettingInUse namedByItsServers = DescribeConfigurations(connections.Select(RecordedAdapterDnsConfiguration.FromObservedAdapter).ToList(), recognizedProviders);
        return namedByItsServers.Kind is DnsSettingKind.Quad9 or DnsSettingKind.Quad9WithoutMalwareBlocking
            ? new DnsSettingInUse(DnsSettingKind.ProviderSetInWindows, $"{namedByItsServers.Name}, set in Windows")
            : namedByItsServers;
    }

    /// <summary>
    /// What the saved previous settings were and when they were saved, for the row
    /// <c>Your previous settings</c>, or null when none are saved.
    /// </summary>
    /// <remarks>
    /// The app's own note of a kept change holds the time and the connections, and no
    /// address (<see cref="KeptDnsChange"/>). What the settings were is taken from the
    /// change history's entry of that same change, when the history still holds it; a
    /// cleared history leaves only the time. The elevated helper holds the settings a
    /// restore puts back and does not read any of this.
    /// </remarks>
    /// <param name="keptChange">The app's note, or null when there is none.</param>
    /// <param name="recentChanges">The change history.</param>
    /// <param name="recognizedProviders">The providers DNS Guardian knows by name.</param>
    /// <param name="now">The current time, in the time zone the times are to be shown in.</param>
    /// <param name="formatProvider">The culture whose time and date formats are used.</param>
    public static string? DescribePreviousSettings(
        KeptDnsChange? keptChange,
        IReadOnlyList<DnsConfigurationChangeEvent> recentChanges,
        IReadOnlyList<DnsProvider> recognizedProviders,
        DateTimeOffset now,
        IFormatProvider formatProvider)
    {
        ArgumentNullException.ThrowIfNull(recentChanges);
        ArgumentNullException.ThrowIfNull(recognizedProviders);

        if (keptChange is null)
        {
            return null;
        }

        string saved = $"Saved {Home.HomeDescriber.DescribeDayAndTime(keptChange.MadeAtUtc, now, formatProvider)}";
        List<RecordedAdapterDnsConfiguration> settingsBeforeTheChange = recentChanges
            .Where(change => change.Attribution == DnsChangeAttribution.DnsGuardian
                && change.ObservedAtUtc == keptChange.MadeAtUtc
                && change.PreviousConfiguration is not null
                && keptChange.AdapterIds.Contains(change.NewConfiguration.AdapterId))
            .Select(change => change.PreviousConfiguration!)
            .ToList();
        return settingsBeforeTheChange.Count == 0
            ? saved
            : $"{DescribeConfigurations(settingsBeforeTheChange, recognizedProviders).NameAsTitle}. {saved}";
    }

    /// <summary>
    /// The one of DNS Guardian's own choices a recorded configuration holds, or null:
    /// every server set to require DNS over HTTPS through the choice's own address, and
    /// of each address family all of the choice's servers or none.
    /// </summary>
    /// <remarks>
    /// "Or none" matters when IPv6 is switched off or on for a connection in Windows.
    /// The helper stores the choice's servers of both families; Windows lists those of a
    /// family only while the connection carries it. So a connection that is switched
    /// from IPv4 only to both shows new servers, and they are the ones DNS Guardian set
    /// (issue 34).
    /// </remarks>
    public static DnsProfile? FindChoiceItHolds(RecordedAdapterDnsConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        List<RecordedDnsServer> servers = [.. configuration.Ipv4Servers, .. configuration.Ipv6Servers];
        if (servers.Count == 0 || servers.Any(server => server.EncryptionConfiguration != DnsServerEncryptionConfiguration.DnsOverHttpsRequired))
        {
            return null;
        }

        return DnsProfile.BuiltIn.FirstOrDefault(profile =>
            IsWhatTheChoiceSets(configuration, profile)
            && servers.All(server => string.Equals(server.DnsOverHttpsTemplate, profile.DnsOverHttpsTemplate, StringComparison.OrdinalIgnoreCase)));
    }

    private static DnsSettingInUse DescribeConfigurations(List<RecordedAdapterDnsConfiguration> configurations, IReadOnlyList<DnsProvider> recognizedProviders)
    {
        List<DnsSettingInUse> settings = configurations
            .Select(configuration => DescribeConfiguration(configuration, recognizedProviders))
            .ToList();
        return settings.Select(setting => setting.Name).Distinct(StringComparer.Ordinal).Count() == 1
            ? settings[0]
            : new DnsSettingInUse(DnsSettingKind.DifferentOnDifferentConnections, DifferentSettings);
    }

    /// <summary>
    /// True when a recorded configuration holds the choice's servers: of each address
    /// family all of them or none, and of at least one family all. A connection with
    /// IPv6 switched off shows the IPv4 servers only.
    /// </summary>
    private static bool IsWhatTheChoiceSets(RecordedAdapterDnsConfiguration configuration, DnsProfile profile)
    {
        static bool? HoldsAllOrNone(IReadOnlyList<RecordedDnsServer> recordedServers, IReadOnlyList<IPAddress> profileServers)
        {
            // An address that does not parse is in no profile.
            HashSet<string> recorded = recordedServers
                .Select(server => IPAddress.TryParse(server.ServerAddress, out IPAddress? serverAddress) ? serverAddress.ToString() : string.Empty)
                .ToHashSet(StringComparer.Ordinal);
            return recorded.Count == 0 ? false
                : recorded.SetEquals(profileServers.Select(resolver => resolver.ToString())) ? true
                : null;
        }

        bool? holdsIpv4 = HoldsAllOrNone(configuration.Ipv4Servers, profile.Ipv4Resolvers);
        bool? holdsIpv6 = HoldsAllOrNone(configuration.Ipv6Servers, profile.Ipv6Resolvers);
        return holdsIpv4 is not null && holdsIpv6 is not null && (holdsIpv4.Value || holdsIpv6.Value);
    }

    private static DnsSettingInUse DescribeConfiguration(RecordedAdapterDnsConfiguration configuration, IReadOnlyList<DnsProvider> recognizedProviders)
    {
        List<RecordedDnsServer> servers = [.. configuration.Ipv4Servers, .. configuration.Ipv6Servers];
        bool isSetByHand = configuration.Ipv4DnsServerSource == DnsServerSource.ManuallyConfigured
            || configuration.Ipv6DnsServerSource == DnsServerSource.ManuallyConfigured;
        bool hasEncryptionSettings = servers.Any(server => server.EncryptionConfiguration != DnsServerEncryptionConfiguration.NotConfigured);
        if (!isSetByHand && !hasEncryptionSettings)
        {
            return new DnsSettingInUse(DnsSettingKind.Automatic, AutomaticFromYourNetwork);
        }

        // What DNS Guardian's own two choices set is named as the page names those
        // choices, also as previous settings: on build 0.1.1141.0 that row read "Quad9
        // (no malware blocking), set in Windows" beside the row "Quad9 without malware
        // blocking".
        if (servers.Count > 0 && servers.All(server => server.EncryptionConfiguration == DnsServerEncryptionConfiguration.DnsOverHttpsRequired))
        {
            if (IsWhatTheChoiceSets(configuration, DnsProfile.Quad9Secure))
            {
                return new DnsSettingInUse(DnsSettingKind.Quad9, DnsProfile.Quad9Secure.DisplayName);
            }

            if (IsWhatTheChoiceSets(configuration, DnsProfile.Quad9WithoutMalwareBlocking))
            {
                return new DnsSettingInUse(DnsSettingKind.Quad9WithoutMalwareBlocking, Quad9WithoutMalwareBlocking);
            }
        }

        // One provider's name only when every server is that provider's. The history
        // file can be edited by any program running as the user, so an address that
        // does not parse is simply not recognized.
        List<string?> providerNames = servers
            .Select(server => IPAddress.TryParse(server.ServerAddress, out IPAddress? serverAddress)
                ? recognizedProviders.FirstOrDefault(provider => provider.ServerAddresses.Contains(serverAddress))?.ProviderName
                : null)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return providerNames is [string providerName]
            ? new DnsSettingInUse(DnsSettingKind.ProviderSetInWindows, $"{providerName}, set in Windows")
            : new DnsSettingInUse(DnsSettingKind.ServersSetInWindows, ServersSetInWindows);
    }
}
