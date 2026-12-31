using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Home;

/// <summary>
/// Every sentence that states whose DNS answer Windows uses. What they say comes from
/// <see cref="DnsObservation.ConnectionsInAnswerOrder"/> and nothing else.
/// </summary>
/// <remarks>
/// The rule they rest on, measured on Windows 11 with two ordinary connections (owner,
/// 2026-12-27): a name-resolution rule sends the names it covers to its own servers
/// alone; otherwise Windows asks both connections' DNS servers at the same moment and
/// uses the answer of the one with the lower interface metric, unless it says the name
/// does not exist or does not answer.
/// </remarks>
public static class WhoseAnswerSentences
{
    /// <summary>
    /// The sentence under the state DNS via VPN. The sentences under the states are
    /// short since the strip on Home explains them (owner, 2026-12-10); that DNS
    /// Guardian cannot see into the VPN is said by the strip's sentence. It says which
    /// DNS Windows prefers, not an order of asking (owner, 2026-12-27).
    /// </summary>
    public const string ViaVpn = "Windows prefers a VPN's DNS for your lookups";

    /// <summary>The sentence Details opens with in the state DNS via VPN.</summary>
    public const string ViaVpnDetails = "Windows prefers a VPN or virtual network's DNS servers for your lookups, so they see them. DNS Guardian cannot see how it protects them.";

    internal const string AskedForEveryName = "Asked for every name: a name-resolution rule sends every name to DNS servers reached through this connection.";

    internal const string WindowsStillPrefersTheVpn = "Windows still prefers the VPN.";

    internal const string RuleSendsEveryNameToTheFirst = "A rule sends every name to 1.";

    internal const string FirstIsAskedInstead = "1 is asked instead of your connections' own DNS servers.";

    internal const string ItIsAskedInstead = "Windows asks it instead of your connections' own DNS servers.";

    internal static string IsAskedInstead(string ruleRowLabel) =>
        $"The {char.ToLowerInvariant(ruleRowLabel[0])}{ruleRowLabel[1..]} is asked instead of your connections' own DNS servers.";

    internal static string RuleSendsEveryNameTo(string connectionName) => $"A rule sends every name to {connectionName}.";

    // "May": a VPN can keep lookups from leaving any other way, and DNS Guardian cannot see whether it does.
    internal static string UsesTheFirstAnswer(string first, string others) =>
        $"Windows uses {first}'s answer if it has one, and may ask {others} at the same time.";

    internal static string MaySendToBoth(string names) =>
        $"Windows may send the name to the DNS servers of {names} at the same moment, and uses the preferred connection's answer if it has one.";

    internal static string MaySendToSeveral(string names) =>
        $"Windows may send the name to the DNS servers of several connections at the same moment: {names}.";

    internal static string ExplainPreferredVpn(string vpnName) =>
        $"Windows uses the answer of the connection it prefers, if it has one. While \"{vpnName}\" is connected, that is its DNS server. Your other connections may be asked at the same time.";

    internal static string PrefersOverTheseServers(string vpn) => $"Windows prefers {vpn} over these servers.";

    internal static string PrefersAVpn(string vpn) => $"Windows prefers a VPN: {vpn}.";

    internal static string RuleSendsLookupsInsteadOfTheseServers(string where) => $"A rule for every name sends lookups to {where} instead of these servers.";

    internal static string RuleSendsLookups(string where) => $"A rule for every name sends lookups to {where}.";

    // "Puts its DNS servers first" is kept on purpose (ux-brief item 108).
    internal static string VpnNowComesFirst(string vpnName, string vpnSource, string ownDns) =>
        $"\"{vpnName}\" ({vpnSource}) connected, and Windows now puts its DNS servers first, before {ownDns}. Your settings are unchanged and come first again when it disconnects.";

    // A label that names nobody ("Not recognized") leaves the connection alone to be named.
    internal static string ComesFirstAgain(HomeEvidenceRow ownConnection) =>
        ownConnection.ProviderLabel.StartsWith("Not ", StringComparison.Ordinal)
            ? $"The DNS servers of {ownConnection.ConnectionName} come first again"
            : $"{ownConnection.ProviderLabel} on {ownConnection.ConnectionName} comes first again";

    /// <summary>
    /// The evidence for "preferred" by interface metric: this connection's metric and
    /// the next lowest among the other connections that have DNS servers. Windows was
    /// measured to use the answer of the connection with the lower metric even when it
    /// came later, and another connection's only when the preferred one said the name
    /// does not exist or did not answer.
    /// </summary>
    internal static string PreferredByMetric(ObservedNetworkAdapter adapter, DnsObservation observation)
    {
        uint? ownMetric = DnsObservation.FindInterfaceMetric(adapter);
        var nextPreferred = observation.Adapters
            .Where(other => other.Configuration.AdapterId != adapter.Configuration.AdapterId
                && other.Configuration.IsOperational
                && other.Assessment.Category != AdapterCategory.Loopback
                && DnsObservation.HasConfiguredDnsServer(other))
            .Select(other => (Name: other.Configuration.AdapterDisplayName, Metric: DnsObservation.FindInterfaceMetric(other)))
            .Where(other => other.Metric is not null)
            .OrderBy(other => other.Metric)
            .FirstOrDefault();

        return ownMetric is not null && nextPreferred.Name is not null
            ? $"Preferred: Windows uses this connection's answer if it has one. Its interface metric is {ownMetric}, against {nextPreferred.Metric} for {nextPreferred.Name}; Windows prefers the lowest."
            : "Preferred: Windows uses this connection's answer if it has one, by its interface metric.";
    }

    /// <summary>The Preference row on a connection's Details card, or null where its metric is unknown.</summary>
    internal static string? Preference(
        HomeEvidenceRow row,
        List<HomeEvidenceRow> compared,
        Dictionary<Guid, ConnectionInAnswerOrder> standings,
        bool isARuleForEveryNameInEffect)
    {
        if (row.InterfaceMetric is not uint metric)
        {
            return null;
        }

        if (row.LookupsTag == HomeEvidenceRow.AskedForEveryNameTag)
        {
            return $"{DescribePlace(1)}. A rule for every name sends lookups here. Interface metric {metric}.";
        }

        if (isARuleForEveryNameInEffect)
        {
            return $"Not numbered. Interface metric {metric}. A rule for every name decides, not the metric.";
        }

        if (compared.Count < 2)
        {
            return $"Interface metric {metric}. No other connection has DNS servers.";
        }

        if (row.PreferencePlace is int place)
        {
            HomeEvidenceRow? before = compared.FirstOrDefault(other => standings[other.AdapterId].Place == place - 1);
            return before is null
                ? $"{DescribePlace(place)}. Interface metric {metric}, the lowest. Windows prefers the lowest."
                : $"{DescribePlace(place)}. Interface metric {metric}, after {before.ConnectionName}'s {before.InterfaceMetric}. Windows prefers the lowest.";
        }

        List<string> sharing = compared
            .Where(other => other.AdapterId != row.AdapterId && other.InterfaceMetric == metric)
            .Select(other => other.ConnectionName + "'s")
            .ToList();
        return sharing.Count > 0
            ? $"Not numbered. Interface metric {metric}, the same as {HomeDescriber.JoinWithAnd(sharing)}. DNS Guardian cannot say which Windows prefers."
            : $"Not numbered. Interface metric {metric}. A connection above it shares a metric, so the order from there is not known.";
    }

    private static string DescribePlace(int place)
    {
        int lastTwoDigits = place % 100;
        string suffix = lastTwoDigits is >= 11 and <= 13 ? "th" : (place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{place}{suffix}";
    }
}
