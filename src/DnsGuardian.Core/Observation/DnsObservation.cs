using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Observation;

/// <summary>Why DNS Guardian looked at the system.</summary>
public enum ObservationTrigger
{
    /// <summary>The first observation after the app started.</summary>
    Startup = 0,

    /// <summary>The person chose Check again.</summary>
    UserRequested = 1,

    /// <summary>Windows reported that network status changed.</summary>
    WindowsNetworkStatusChanged = 2,

    /// <summary>Windows DNS configuration may have changed.</summary>
    DnsConfigurationChangeSignal = 3,

    /// <summary>The PC woke from sleep. Settings may have changed while it slept or as it reconnects.</summary>
    SystemResumed = 4,

    /// <summary>
    /// A notification about which connection is preferred was held back so as not to
    /// repeat, and the time it was held for is over: Windows is read again, so that
    /// what is true by then can be said.
    /// </summary>
    HeldNotificationDue = 5,

    /// <summary>
    /// A DNS change the person chose in DNS Guardian: Windows is read just before it,
    /// when it has been applied, and when it has ended, whether or not anything was
    /// changed. Until build 0.1.1154.0 these readings were named as
    /// <see cref="UserRequested"/>, so Technical details said "requested with Check
    /// again" when Check again had not been chosen.
    /// </summary>
    OwnDnsChange = 6,

    /// <summary>
    /// The window was out of sight and was opened again. It comes back with a reading
    /// of its own, so that it shows what Windows holds now.
    /// </summary>
    WindowShownAgain = 7,
}

/// <summary>
/// The computer-wide Windows policy setting for DNS over HTTPS, which an organization or an
/// administrator can set. It overrides the per-connection encryption settings.
/// </summary>
public enum DnsOverHttpsSystemPolicy
{
    /// <summary>No policy is set. The per-connection settings apply.</summary>
    NotConfigured = 0,

    /// <summary>Policy forbids DNS over HTTPS. Per-connection encryption settings have no effect.</summary>
    Prohibited = 1,

    /// <summary>Policy allows DNS over HTTPS. The per-connection settings apply.</summary>
    Allowed = 2,

    /// <summary>Policy requires DNS over HTTPS.</summary>
    Required = 3,

    /// <summary>A policy value is present that DNS Guardian does not recognize. Its effect is unknown.</summary>
    NotUnderstood = 4,
}

/// <summary>How Windows is configured to protect queries sent to one DNS server.</summary>
/// <remarks>
/// This is configuration, not proof of what happens on the network (PRD section 21).
/// </remarks>
public enum DnsServerEncryptionConfiguration
{
    /// <summary>No encryption is configured. Queries to this server are sent unencrypted.</summary>
    NotConfigured = 0,

    /// <summary>DNS over HTTPS is configured, but Windows may fall back to unencrypted DNS.</summary>
    DnsOverHttpsWithPlaintextFallback = 1,

    /// <summary>DNS over HTTPS is configured and Windows may not fall back to unencrypted DNS.</summary>
    DnsOverHttpsRequired = 2,
}

/// <summary>One DNS server an adapter uses, with its configured encryption.</summary>
/// <param name="ServerAddress">The DNS server address.</param>
/// <param name="EncryptionConfiguration">How Windows is configured to protect queries to it.</param>
public sealed record ObservedDnsServer(
    IPAddress ServerAddress,
    DnsServerEncryptionConfiguration EncryptionConfiguration)
{
    private static readonly IPAddress[] WindowsPlaceholderAddresses =
    [
        IPAddress.Parse("fec0:0:0:ffff::1"),
        IPAddress.Parse("fec0:0:0:ffff::2"),
        IPAddress.Parse("fec0:0:0:ffff::3"),
    ];

    /// <summary>
    /// True for the three fixed IPv6 addresses Windows lists as DNS servers on an adapter
    /// that was given no IPv6 DNS server. They are leftovers of a withdrawn standard and
    /// are not servers anyone configured, so they are not evidence that an adapter has its
    /// own DNS.
    /// </summary>
    public bool IsWindowsPlaceholderAddress => WindowsPlaceholderAddresses.Contains(ServerAddress);
}

/// <summary>One adapter as observed: its DNS configuration and DNS Guardian's assessment of it.</summary>
/// <param name="Configuration">What Windows reported.</param>
/// <param name="Assessment">Whether DNS Guardian considers it a management candidate, and why.</param>
/// <param name="InternetAccess">Whether Windows reports Internet access for this connection itself.</param>
/// <param name="IsPreferredByWindows">True for the connection Windows currently prefers for Internet traffic.</param>
public sealed record ObservedNetworkAdapter(
    NetworkAdapterDnsConfiguration Configuration,
    AdapterManagementAssessment Assessment,
    AdapterInternetAccess InternetAccess = AdapterInternetAccess.NotReported,
    bool IsPreferredByWindows = false)
{
    /// <summary>
    /// A digest of the saved name of the network this connection is on
    /// (<see cref="Connectivity.NetworkNameDigest"/>), or null when Windows gave none.
    /// Only tells networks apart, so that a new Wi-Fi network is said once.
    /// </summary>
    public string? NetworkNameDigest { get; init; }

    /// <summary>
    /// The DNS servers this adapter uses for one address family, each paired with the
    /// encryption Windows is configured to use for it.
    /// </summary>
    /// <param name="addressFamily">IPv4 or IPv6.</param>
    public IReadOnlyList<ObservedDnsServer> GetDnsServers(AddressFamily addressFamily)
    {
        IReadOnlyList<IPAddress> serverAddresses = addressFamily == AddressFamily.InterNetworkV6
            ? Configuration.EffectiveIpv6DnsServers
            : Configuration.EffectiveIpv4DnsServers;

        List<ObservedDnsServer> observedServers = [];
        foreach (IPAddress serverAddress in serverAddresses)
        {
            observedServers.Add(new ObservedDnsServer(serverAddress, DetermineEncryptionConfiguration(serverAddress)));
        }

        return observedServers;
    }

    private DnsServerEncryptionConfiguration DetermineEncryptionConfiguration(IPAddress serverAddress)
    {
        List<DnsOverHttpsServerSetting> matchingSettings = Configuration.DnsOverHttpsServerSettings
            .Where(setting => setting.ServerAddress.Equals(serverAddress))
            .ToList();

        // Kept in step with DnsProtectionEvaluator: one setting is expected, and if Windows
        // reports more the least protective one is shown. A setting that names no
        // DNS-over-HTTPS address and does not use Windows' known-server list encrypts nothing.
        bool hasUnusableSetting = matchingSettings.Any(setting =>
            string.IsNullOrWhiteSpace(setting.DnsOverHttpsTemplate) && !setting.UsesWindowsKnownServerTemplate);
        if (matchingSettings.Count == 0 || hasUnusableSetting)
        {
            return DnsServerEncryptionConfiguration.NotConfigured;
        }

        return matchingSettings.Any(setting => setting.AllowsFallbackToPlaintext)
            ? DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback
            : DnsServerEncryptionConfiguration.DnsOverHttpsRequired;
    }
}

/// <summary>
/// Everything DNS Guardian read from Windows at one moment. Read-only facts: no verdict.
/// </summary>
/// <param name="ObservedAtUtc">When the observation was made.</param>
/// <param name="Trigger">Why the observation was made.</param>
/// <param name="WindowsConnectivityState">The connectivity state Windows reported.</param>
/// <param name="Adapters">Every adapter Windows reported, with DNS Guardian's assessment.</param>
/// <param name="DnsOverHttpsSystemPolicy">The computer-wide policy setting for DNS over HTTPS.</param>
public sealed record DnsObservation(
    DateTimeOffset ObservedAtUtc,
    ObservationTrigger Trigger,
    WindowsConnectivityState WindowsConnectivityState,
    IReadOnlyList<ObservedNetworkAdapter> Adapters,
    DnsOverHttpsSystemPolicy DnsOverHttpsSystemPolicy)
{
    /// <summary>The active hardware Wi-Fi and Ethernet adapters.</summary>
    public IEnumerable<ObservedNetworkAdapter> ManagementCandidates =>
        Adapters.Where(adapter => adapter.Assessment.IsManagementCandidate);

    /// <summary>
    /// Active VPN, tunnel, or virtual adapters that have their own DNS servers. While one is
    /// present DNS Guardian must not assume it owns DNS (PRD section 17). This is an
    /// indication only: it does not prove a VPN is in use, and a VPN that directs DNS some
    /// other way (for example through Windows name-resolution policy) is not found by it.
    /// </summary>
    public IEnumerable<ObservedNetworkAdapter> ActiveVpnOrVirtualAdaptersWithDns =>
        Adapters.Where(adapter =>
            adapter.Configuration.IsOperational
            && adapter.Assessment.Category is AdapterCategory.VpnOrTunnel or AdapterCategory.Virtual
            && HasConfiguredDnsServer(adapter));

    /// <summary>
    /// Every other active adapter that has its own DNS servers and is neither one of the
    /// user's Wi-Fi or Ethernet connections, nor a VPN or virtual adapter, nor loopback:
    /// for example a tethered phone, a Bluetooth network, or an adapter Windows could not
    /// classify. Lookups may travel through these too, so they cannot be ignored.
    /// </summary>
    public IEnumerable<ObservedNetworkAdapter> OtherActiveAdaptersWithDns =>
        Adapters.Where(adapter =>
            adapter.Configuration.IsOperational
            && !adapter.Assessment.IsManagementCandidate
            && adapter.Assessment.Category is not (AdapterCategory.VpnOrTunnel or AdapterCategory.Virtual or AdapterCategory.Loopback)
            && HasConfiguredDnsServer(adapter));

    /// <summary>
    /// The name-resolution rules in effect that send names to DNS servers, each with the
    /// adapter Windows would reach those servers through. Empty when none is set or
    /// none was read.
    /// </summary>
    public IReadOnlyList<NameResolutionRule> NameResolutionRules { get; init; } = [];

    /// <summary>
    /// The VPN or virtual network whose DNS answer Windows uses, or null when
    /// there is none or the evidence does not show one (request 10, part B).
    /// </summary>
    /// <remarks>
    /// Measured on Windows 11 with two ordinary connections (owner, 2026-12-27): a
    /// name-resolution rule sends the names it covers to its own servers alone, and
    /// otherwise Windows asks both connections' DNS servers at the same moment and uses
    /// the answer of the one with the lower interface metric, unless it says the name
    /// does not exist or does not answer. So a rule for every name whose servers are
    /// reached through a VPN or virtual network decides it; and otherwise the VPN or
    /// virtual network whose DNS servers come first by interface metric
    /// (<see cref="AdapterWhoseDnsServersWindowsPutsFirst"/>). A tie in the metrics, or
    /// a metric Windows did not report, is not "first". "Preferred" names whose answer
    /// Windows uses, not an order of asking, and is no proof of where a given lookup
    /// went.
    /// </remarks>
    public ObservedNetworkAdapter? PreferredVpnOrVirtualNetwork
    {
        get
        {
            // A rule for every name comes before any interface's own DNS servers, so
            // one that points elsewhere leaves no VPN preferred by metric.
            if (RuleForEveryName is { } ruleForEveryName)
            {
                return FindConnectedVpnOrVirtualNetwork(ruleForEveryName.AdapterIdThatReachesItsServers);
            }

            ObservedNetworkAdapter? adapterPutFirst = AdapterWhoseDnsServersWindowsPutsFirst;
            return adapterPutFirst is not null && IsVpnOrVirtualNetwork(adapterPutFirst) ? adapterPutFirst : null;
        }
    }

    /// <summary>The first name-resolution rule that sends every name to DNS servers, or null.</summary>
    public NameResolutionRule? RuleForEveryName =>
        NameResolutionRules.FirstOrDefault(rule => rule.AppliesToEveryName && rule.DnsServers.Count > 0);

    /// <summary>
    /// Every adapter, the one whose DNS answer Windows uses first. This order, with
    /// <see cref="RuleForEveryName"/>, is the one answer to whose DNS answer Windows
    /// uses: nothing else sorts connections or looks a metric up to decide it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The preferred VPN or virtual network comes first and one asked only for some
    /// names last. Between them, numbered connections come first; the rest follow
    /// with Windows' Internet connection, then those with Internet access, then as
    /// Windows listed them.
    /// </para>
    /// <para>
    /// Numbering stops at the first metric that two connections share: Windows still
    /// chose one of them, but the measurement did not find its rule, so neither is
    /// numbered and nothing behind them is. No connection is numbered when any metric
    /// is unknown, or when only one connection has DNS servers. A rule for every name
    /// overrules the metrics: a VPN it points to is 1 with the rows beside it
    /// unnumbered, as Windows was measured to send such names to the rule's servers
    /// alone, and one that points elsewhere numbers nothing.
    /// </para>
    /// </remarks>
    public IReadOnlyList<ConnectionInAnswerOrder> ConnectionsInAnswerOrder
    {
        get
        {
            ObservedNetworkAdapter? preferredVpn = PreferredVpnOrVirtualNetwork;
            HashSet<ObservedNetworkAdapter> askedForSomeNamesOnly = new(VpnOrVirtualNetworksAskedForSomeNames, ReferenceEqualityComparer.Instance);
            List<ConnectionInAnswerOrder> connections = Adapters
                .Select(adapter => new ConnectionInAnswerOrder(
                    adapter,
                    FindInterfaceMetric(adapter),
                    Place: null,
                    adapter.Configuration.IsOperational
                        && adapter.Assessment.Category != AdapterCategory.Loopback
                        && HasConfiguredDnsServer(adapter)
                        && !askedForSomeNamesOnly.Contains(adapter)))
                .ToList();

            Dictionary<ObservedNetworkAdapter, int> places = new(ReferenceEqualityComparer.Instance);
            List<ConnectionInAnswerOrder> compared = connections.Where(connection => connection.IsComparedByMetric).ToList();
            if (RuleForEveryName is not null)
            {
                if (preferredVpn is not null)
                {
                    places[preferredVpn] = 1;
                }
            }
            else if (compared.Count > 1 && compared.All(connection => connection.InterfaceMetric is not null))
            {
                foreach (IGrouping<uint, ConnectionInAnswerOrder> sameMetric in compared
                    .GroupBy(connection => connection.InterfaceMetric!.Value)
                    .OrderBy(group => group.Key))
                {
                    if (sameMetric.Count() > 1)
                    {
                        break;
                    }

                    places[sameMetric.Single().Adapter] = places.Count + 1;
                }
            }

            return connections
                .Select(connection => places.TryGetValue(connection.Adapter, out int place) ? connection with { Place = place } : connection)
                .OrderBy(connection => ReferenceEquals(connection.Adapter, preferredVpn) ? 0
                    : askedForSomeNamesOnly.Contains(connection.Adapter) ? 2
                    : 1)
                .ThenBy(connection => connection.Place ?? int.MaxValue)
                .ThenByDescending(connection => connection.Adapter.IsPreferredByWindows && connection.Adapter.Configuration.IsOperational)
                .ThenByDescending(connection => connection.Adapter.InternetAccess == AdapterInternetAccess.InternetAccess)
                .ToList();
        }
    }

    /// <summary>
    /// The name-resolution rule for every name whose DNS servers are not reached through
    /// a VPN or virtual network, or null when there is none (request 12).
    /// </summary>
    /// <remarks>
    /// Windows looks at its name-resolution rules before any connection's own DNS
    /// servers, and a rule for every name matches every name. So while such a rule is in
    /// effect the settings of the person's own connections are not the ones used first,
    /// and no verdict on them is shown at the top. Such a rule is made by a program on
    /// this PC (a DNS filter, an encrypting DNS program), by an organization's policy,
    /// or by something unwanted. DNS Guardian cannot tell which, and says only what
    /// Windows holds.
    /// </remarks>
    public NameResolutionRule? RuleForEveryNameNotThroughAVpn
    {
        get
        {
            NameResolutionRule? ruleForEveryName = RuleForEveryName;
            return ruleForEveryName is not null && FindConnectedVpnOrVirtualNetwork(ruleForEveryName.AdapterIdThatReachesItsServers) is null
                ? ruleForEveryName
                : null;
        }
    }

    /// <summary>
    /// The rules for particular names whose DNS servers are not reached through a VPN or
    /// virtual network. They are listed on Details, and History gets a row when one
    /// appears or goes (owner, 2026-12-11). They change nothing else.
    /// </summary>
    public IEnumerable<NameResolutionRule> RulesForSomeNamesNotThroughAVpn =>
        NameResolutionRules.Where(rule =>
            !rule.AppliesToEveryName
            && rule.DnsServers.Count > 0
            && FindConnectedVpnOrVirtualNetwork(rule.AdapterIdThatReachesItsServers) is null);

    /// <summary>
    /// The names that rules send to DNS servers reached through this adapter, without
    /// the rules for every name. Ordinary names come first, the shortest first, and
    /// reverse-lookup zones last, so that the first one is a name a person knows.
    /// </summary>
    public IReadOnlyList<string> GetNamesAskedThrough(ObservedNetworkAdapter adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        return NameResolutionRules
            .Where(rule => !rule.AppliesToEveryName
                && rule.DnsServers.Count > 0
                && rule.AdapterIdThatReachesItsServers == adapter.Configuration.AdapterId)
            .SelectMany(rule => rule.Names)
            .Select(name => name.TrimStart('.'))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name.EndsWith(".arpa", StringComparison.OrdinalIgnoreCase))
            .ThenBy(name => name.Length)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// The connected VPNs or virtual networks that are asked for some names by rule and
    /// are not the preferred one.
    /// </summary>
    public IEnumerable<ObservedNetworkAdapter> VpnOrVirtualNetworksAskedForSomeNames
    {
        get
        {
            Guid? preferredAdapterId = PreferredVpnOrVirtualNetwork?.Configuration.AdapterId;
            return Adapters.Where(adapter =>
                adapter.Configuration.IsOperational
                && IsVpnOrVirtualNetwork(adapter)
                && adapter.Configuration.AdapterId != preferredAdapterId
                && GetNamesAskedThrough(adapter).Count > 0);
        }
    }

    /// <summary>
    /// The connected VPNs or virtual networks that get a card: those with DNS servers of
    /// their own and those that rules point to. One that brings neither changes
    /// nothing about lookups and gets none.
    /// </summary>
    public IEnumerable<ObservedNetworkAdapter> VpnOrVirtualNetworksWithACard =>
        Adapters.Where(adapter =>
            adapter.Configuration.IsOperational
            && IsVpnOrVirtualNetwork(adapter)
            && (HasConfiguredDnsServer(adapter)
                || NameResolutionRules.Any(rule => rule.DnsServers.Count > 0 && rule.AdapterIdThatReachesItsServers == adapter.Configuration.AdapterId)));

    private ObservedNetworkAdapter? FindConnectedVpnOrVirtualNetwork(Guid? adapterId)
    {
        return adapterId is null
            ? null
            : Adapters.FirstOrDefault(adapter =>
                adapter.Configuration.AdapterId == adapterId
                && adapter.Configuration.IsOperational
                && IsVpnOrVirtualNetwork(adapter));
    }

    private static bool IsVpnOrVirtualNetwork(ObservedNetworkAdapter adapter)
    {
        return adapter.Assessment.Category is AdapterCategory.VpnOrTunnel or AdapterCategory.Virtual;
    }

    /// <summary>
    /// The connected adapter whose DNS servers Windows puts first: among the adapters
    /// that are connected and have DNS servers, the one with the lowest interface
    /// metric. Null when that cannot be said: no such adapter, a metric Windows did not
    /// report, or two adapters with the same lowest metric.
    /// </summary>
    /// <remarks>
    /// This is the order Windows holds, read from its settings. It is not proof of
    /// where a given lookup goes: Windows may ask the servers of several adapters at
    /// once, and name-resolution policy rules can send some names elsewhere.
    /// </remarks>
    public ObservedNetworkAdapter? AdapterWhoseDnsServersWindowsPutsFirst
    {
        get
        {
            List<(ObservedNetworkAdapter Adapter, uint? Metric)> adaptersWithDns = Adapters
                .Where(adapter => adapter.Configuration.IsOperational
                    && adapter.Assessment.Category != AdapterCategory.Loopback
                    && HasConfiguredDnsServer(adapter))
                .Select(adapter => (adapter, FindInterfaceMetric(adapter)))
                .ToList();
            if (adaptersWithDns.Count == 0 || adaptersWithDns.Any(entry => entry.Metric is null))
            {
                return null;
            }

            uint lowestMetric = adaptersWithDns.Min(entry => entry.Metric!.Value);
            List<ObservedNetworkAdapter> adaptersWithLowestMetric = adaptersWithDns
                .Where(entry => entry.Metric == lowestMetric)
                .Select(entry => entry.Adapter)
                .ToList();
            return adaptersWithLowestMetric.Count == 1 ? adaptersWithLowestMetric[0] : null;
        }
    }

    /// <summary>
    /// The lowest interface metric among the address families whose DNS servers the
    /// adapter has. Null when it has none, or Windows did not report the metric of one
    /// of them: that one could be the lower.
    /// </summary>
    public static uint? FindInterfaceMetric(ObservedNetworkAdapter adapter)
    {
        bool hasIpv4Servers = adapter.GetDnsServers(AddressFamily.InterNetwork).Any(server => !server.IsWindowsPlaceholderAddress);
        bool hasIpv6Servers = adapter.GetDnsServers(AddressFamily.InterNetworkV6).Any(server => !server.IsWindowsPlaceholderAddress);
        uint? ipv4Metric = hasIpv4Servers ? adapter.Configuration.Ipv4InterfaceMetric : null;
        uint? ipv6Metric = hasIpv6Servers ? adapter.Configuration.Ipv6InterfaceMetric : null;
        if ((hasIpv4Servers && ipv4Metric is null) || (hasIpv6Servers && ipv6Metric is null))
        {
            return null;
        }

        return ipv4Metric is not null && ipv6Metric is not null ? Math.Min(ipv4Metric.Value, ipv6Metric.Value) : ipv4Metric ?? ipv6Metric;
    }

    /// <summary>True when the adapter has at least one DNS server that someone or some network configured.</summary>
    public static bool HasConfiguredDnsServer(ObservedNetworkAdapter adapter)
    {
        return adapter.GetDnsServers(AddressFamily.InterNetwork)
            .Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6))
            .Any(server => !server.IsWindowsPlaceholderAddress);
    }
}

/// <summary>One adapter's standing in whose DNS answer Windows uses.</summary>
/// <param name="Adapter">The adapter.</param>
/// <param name="InterfaceMetric">See <see cref="DnsObservation.FindInterfaceMetric"/>.</param>
/// <param name="Place">1, 2, 3 by interface metric or by rule; null when the evidence gives it none.</param>
/// <param name="IsComparedByMetric">
/// True for a connected adapter with DNS servers that carries ordinary lookups: not
/// loopback, and not a VPN asked only for some names.
/// </param>
public sealed record ConnectionInAnswerOrder(ObservedNetworkAdapter Adapter, uint? InterfaceMetric, int? Place, bool IsComparedByMetric);
