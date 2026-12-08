using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.Home;

/// <summary>
/// What the line from "This PC" to the provider says about one connection. It repeats the
/// encryption setting by its style, so that the state does not rely on color.
/// </summary>
public enum EvidenceLineKind
{
    /// <summary>Every server of the connection requires encryption. Solid line, lock.</summary>
    EncryptionRequired = 0,

    /// <summary>Encrypted, but Windows may fall back to unencrypted DNS. Dashed line, lock with "!".</summary>
    FallbackAllowed = 1,

    /// <summary>At least one server is not set up to be encrypted. Dotted line, eye.</summary>
    NotEncrypted = 2,

    /// <summary>The settings could not be read or confirmed. Dotted line, eye.</summary>
    NotConfirmed = 3,

    /// <summary>Windows does not report normal Internet access, so nothing is judged. Wi-Fi with a cross.</summary>
    NotReached = 4,
}

/// <summary>One row of evidence on Home: one active connection of the user.</summary>
/// <param name="ConnectionName">The connection's name in Windows, for example "Wi-Fi".</param>
/// <param name="ProviderLabel">The right-hand end of the line: a provider's name, "Your router", "Not recognized", and so on.</param>
/// <param name="SettingSentence">The connection and its encryption setting, for example "Wi-Fi, encryption required".</param>
/// <param name="AddressLine">Every DNS server address Windows holds for the connection, IPv4 first.</param>
/// <param name="LineKind">Which line style and icon to draw.</param>
/// <param name="SpokenSentence">The whole row as one sentence, for a screen reader.</param>
public sealed record HomeEvidenceRow(
    string ConnectionName,
    string ProviderLabel,
    string SettingSentence,
    string AddressLine,
    EvidenceLineKind LineKind,
    string SpokenSentence);

/// <summary>Everything Home says about one observation, in words (docs/ux-brief.md).</summary>
/// <param name="State">The state shown, or null before the first read.</param>
/// <param name="StateTitle">The state's name, or "Checking" before the first read.</param>
/// <param name="ProviderLine">Who answers lookups, in a few words.</param>
/// <param name="WhySentence">Why the state is what it is. Empty before the first read.</param>
/// <param name="EvidenceRows">One row per active connection of the user.</param>
/// <param name="OffersUseQuad9">True when Home shows <c>Use Quad9</c>: for DNS Not Secured and DNS Partly Secured.</param>
/// <param name="UseQuad9Note">The sentence under <c>Use Quad9</c>. Empty when the button is not shown.</param>
/// <param name="OffersUseAutomaticDns">True when Home shows <c>Use automatic DNS</c>: without Internet access, when DNS servers are set by hand.</param>
/// <param name="SecondaryLine">A further sentence under the buttons, or empty.</param>
public sealed record HomeSummary(
    DnsProtectionState? State,
    string StateTitle,
    string ProviderLine,
    string WhySentence,
    IReadOnlyList<HomeEvidenceRow> EvidenceRows,
    bool OffersUseQuad9,
    string UseQuad9Note,
    bool OffersUseAutomaticDns,
    string SecondaryLine)
{
    /// <summary>
    /// What Home shows before Windows has been read once. No state is claimed and no
    /// action that changes DNS is offered.
    /// </summary>
    public static HomeSummary Checking { get; } = new(
        State: null,
        StateTitle: "Checking",
        ProviderLine: "Reading the DNS settings Windows holds.",
        WhySentence: string.Empty,
        EvidenceRows: [],
        OffersUseQuad9: false,
        UseQuad9Note: string.Empty,
        OffersUseAutomaticDns: false,
        SecondaryLine: string.Empty);
}

/// <summary>
/// Writes Home's text from an observation and its evaluation.
/// </summary>
/// <remarks>
/// Pure and deterministic, like <see cref="DnsExplainer"/>: it restates what was observed
/// and detects nothing new. It describes settings, never threats, and never says who made
/// a setting (AGENTS.md, attribution rule).
/// </remarks>
public static class HomeDescriber
{
    /// <summary>The note that these are settings, shown on Home in every state.</summary>
    public const string SettingsNote = "These are the settings Windows holds, not proof of how each lookup travels.";

    private const string ApprovalSentence = " Windows asks for your approval first.";

    private const string ApprovalAndSafetySentence =
        " Windows asks for your approval first. Your current settings are saved, and put back if the connection stops working.";

    /// <summary>Describes one observation for Home.</summary>
    /// <param name="observation">What was read from Windows.</param>
    /// <param name="evaluation">The evaluation of that same observation.</param>
    /// <param name="isOrganizationLikely">
    /// True when an organization likely runs this PC. A DNS server at a private address is
    /// then called "a server on your network", not "your router".
    /// </param>
    public static HomeSummary Describe(DnsObservation observation, DnsProtectionEvaluation evaluation, bool isOrganizationLikely)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(evaluation);

        List<ObservedNetworkAdapter> connections = observation.ManagementCandidates.ToList();
        List<HomeEvidenceRow> evidenceRows = connections
            .Select(connection => DescribeConnection(connection, evaluation, isOrganizationLikely))
            .ToList();

        return evaluation.State switch
        {
            DnsProtectionState.DnsSecured => DescribeSecured(evaluation, evidenceRows),
            DnsProtectionState.DnsPartlySecured => DescribePartlySecured(evaluation, connections, evidenceRows),
            DnsProtectionState.DnsNotSecured => DescribeNotSecured(evaluation, connections, evidenceRows, isOrganizationLikely),
            _ => DescribeNoInternet(evaluation, connections, evidenceRows),
        };
    }

    private static HomeSummary DescribeSecured(DnsProtectionEvaluation evaluation, List<HomeEvidenceRow> evidenceRows)
    {
        return new HomeSummary(
            evaluation.State,
            DnsProtectionDescriber.DescribeState(evaluation.State),
            $"by {DnsProtectionDescriber.DescribeProviders(evaluation)}",
            "Every DNS server in use is set up for encrypted lookups, with no unencrypted fallback.",
            evidenceRows,
            OffersUseQuad9: false,
            UseQuad9Note: string.Empty,
            OffersUseAutomaticDns: false,
            // Without this, "DNS Secured by Cloudflare" reads as if DNS Guardian looked after it.
            SecondaryLine: DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(
                evaluation,
                DnsProfile.BuiltIn.Select(profile => profile.DisplayName)));
    }

    private static HomeSummary DescribePartlySecured(
        DnsProtectionEvaluation evaluation,
        List<ObservedNetworkAdapter> connections,
        List<HomeEvidenceRow> evidenceRows)
    {
        List<string> otherProviders = FindProvidersOtherThanQuad9(evaluation);
        string? connectionWithFallback = evidenceRows
            .FirstOrDefault(row => row.LineKind == EvidenceLineKind.FallbackAllowed)?.ConnectionName
            ?? connections.FirstOrDefault()?.Configuration.AdapterDisplayName;

        string secondaryLine = otherProviders.Count > 0 && connectionWithFallback is not null
            ? $"To keep {JoinWithAnd(otherProviders)}, turn off fallback in Windows Settings: Network & internet, {connectionWithFallback}, DNS server assignment."
            : string.Empty;

        return new HomeSummary(
            evaluation.State,
            DnsProtectionDescriber.DescribeState(evaluation.State),
            $"by {DnsProtectionDescriber.DescribeProviders(evaluation)}",
            "Not fully private. Lookups are set up to be encrypted, but Windows may fall back to unencrypted DNS.",
            evidenceRows,
            OffersUseQuad9: true,
            UseQuad9Note: DescribeWhatUseQuad9Replaces(evaluation, otherProviders) + ApprovalSentence,
            OffersUseAutomaticDns: false,
            secondaryLine);
    }

    private static HomeSummary DescribeNotSecured(
        DnsProtectionEvaluation evaluation,
        List<ObservedNetworkAdapter> connections,
        List<HomeEvidenceRow> evidenceRows,
        bool isOrganizationLikely)
    {
        // The cause is read from the servers of the user's own connections that are not set
        // up to be encrypted. A private address there comes first: it is the common case,
        // and the one the user can do least about without changing provider.
        List<IPAddress> unencryptedServers = connections
            .SelectMany(GetDnsServersIpv4First)
            .Where(server => server.EncryptionConfiguration == DnsServerEncryptionConfiguration.NotConfigured)
            .Select(server => server.ServerAddress)
            .Distinct()
            .ToList();

        List<IPAddress> localNetworkServers = unencryptedServers.Where(DnsExplainer.IsLocalNetworkAddress).ToList();
        List<string> unencryptedProviders = unencryptedServers
            .Select(serverAddress => FindProviderName(serverAddress, evaluation))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        List<IPAddress> unrecognizedServers = unencryptedServers
            .Where(serverAddress => !DnsExplainer.IsLocalNetworkAddress(serverAddress) && FindProviderName(serverAddress, evaluation) is null)
            .ToList();

        string providerLine;
        string whySentence;
        string whatUseQuad9Does;
        string secondaryLine = string.Empty;

        if (localNetworkServers.Count > 0)
        {
            if (isOrganizationLikely)
            {
                providerLine = "Lookups go to a server on your network";
                whySentence = "Some DNS lookups are not set up to be encrypted.";
            }
            else
            {
                providerLine = "Lookups go to your router";
                whySentence = "Your router usually passes lookups to your internet provider without encryption. This is how most home networks are set up.";
            }

            whatUseQuad9Does = "Sets Quad9 with encryption required.";
        }
        else if (unencryptedProviders.Count > 0)
        {
            string providers = JoinWithAnd(unencryptedProviders);
            List<string> otherProviders = unencryptedProviders.Where(providerName => !IsSetByDnsGuardian(providerName)).ToList();
            string? firstConnection = connections.FirstOrDefault()?.Configuration.AdapterDisplayName;

            providerLine = $"Lookups go to {providers}";
            whySentence = $"{providers} {(unencryptedProviders.Count == 1 ? "is" : "are")} set on this PC without encryption.";
            whatUseQuad9Does = otherProviders.Count > 0
                ? $"Replaces {JoinWithAnd(otherProviders)} with Quad9, with encryption required."
                : "Sets Quad9 with encryption required.";
            if (otherProviders.Count > 0 && firstConnection is not null)
            {
                secondaryLine = $"To keep {JoinWithAnd(otherProviders)}, turn on encryption in Windows Settings: Network & internet, {firstConnection}, DNS server assignment.";
            }
        }
        else if (unrecognizedServers.Count > 0)
        {
            providerLine = "Lookups go to a server DNS Guardian does not recognize";
            whySentence = unrecognizedServers.Count == 1
                ? $"The DNS server {unrecognizedServers[0]} is set without encryption. That does not mean it is unsafe: DNS Guardian only knows a few providers by name."
                : $"The DNS servers {JoinWithAnd(unrecognizedServers.Select(serverAddress => serverAddress.ToString()).ToList())} are set without encryption. That does not mean they are unsafe: DNS Guardian only knows a few providers by name.";
            whatUseQuad9Does = "Replaces it with Quad9, with encryption required.";
        }
        else
        {
            // No server of the user's own connections is plainly unencrypted: a setting could
            // not be read or confirmed, or the cause lies with another adapter or a policy.
            // The first finding says which, in the words Explain my DNS uses.
            providerLine = "DNS Guardian could not confirm how lookups are set up";
            whySentence = evaluation.Findings.Count > 0
                ? DnsProtectionDescriber.DescribeFinding(evaluation.Findings[0])
                : "Some DNS lookups are not set up to be encrypted, or that could not be confirmed.";
            whatUseQuad9Does = "Sets Quad9 with encryption required.";
        }

        return new HomeSummary(
            evaluation.State,
            DnsProtectionDescriber.DescribeState(evaluation.State),
            providerLine,
            whySentence,
            evidenceRows,
            OffersUseQuad9: true,
            UseQuad9Note: whatUseQuad9Does + ApprovalAndSafetySentence,
            OffersUseAutomaticDns: false,
            secondaryLine);
    }

    private static HomeSummary DescribeNoInternet(
        DnsProtectionEvaluation evaluation,
        List<ObservedNetworkAdapter> connections,
        List<HomeEvidenceRow> evidenceRows)
    {
        bool isLimited = evaluation.Findings.Any(finding => finding.Kind == ProtectionFindingKind.WindowsReportsLimitedInternet);

        // Going back to automatic DNS only helps when servers are set by hand: a network's
        // sign-in page often needs the network's own DNS.
        bool areDnsServersSetByHand = connections.Any(connection =>
            connection.Configuration.Ipv4DnsServerSource == DnsServerSource.ManuallyConfigured
            || connection.Configuration.Ipv6DnsServerSource == DnsServerSource.ManuallyConfigured);

        return new HomeSummary(
            evaluation.State,
            DnsProtectionDescriber.DescribeState(evaluation.State),
            "DNS is not judged without a connection",
            isLimited
                ? "Windows does not report normal Internet access. This network may require you to sign in."
                : "Windows does not report Internet access.",
            evidenceRows,
            OffersUseQuad9: false,
            UseQuad9Note: string.Empty,
            OffersUseAutomaticDns: areDnsServersSetByHand,
            SecondaryLine: areDnsServersSetByHand
                ? "If the sign-in page will not open, Use automatic DNS takes DNS servers from this network. Windows asks for your approval first."
                : string.Empty);
    }

    private static HomeEvidenceRow DescribeConnection(
        ObservedNetworkAdapter connection,
        DnsProtectionEvaluation evaluation,
        bool isOrganizationLikely)
    {
        string connectionName = connection.Configuration.AdapterDisplayName;
        List<ObservedDnsServer> servers = GetDnsServersIpv4First(connection).ToList();
        string addresses = JoinWithAnd(servers.Select(server => server.ServerAddress.ToString()).ToList());

        if (evaluation.State == DnsProtectionState.NoInternet)
        {
            bool isLimited = evaluation.Findings.Any(finding => finding.Kind == ProtectionFindingKind.WindowsReportsLimitedInternet);
            List<string> providersSet = FindProviderNames(servers, evaluation: null);
            string addressLine = servers.Count == 0
                ? "No DNS server reported"
                : providersSet.Count > 0 ? $"{JoinWithAnd(providersSet)} is set: {addresses}" : addresses;

            return CreateRow(
                connectionName,
                "Not reached",
                isLimited ? $"{connectionName}, limited access, as Windows reports it" : $"{connectionName}, no Internet access, as Windows reports it",
                addressLine,
                EvidenceLineKind.NotReached);
        }

        if (servers.Count == 0)
        {
            return CreateRow(connectionName, "Not confirmed", $"{connectionName}, settings not reported", "No DNS server reported", EvidenceLineKind.NotConfirmed);
        }

        // Encryption that is set but that DNS Guardian could not confirm is not shown as
        // encryption: the evaluator has already refused to count it.
        HashSet<IPAddress> serversNotConfirmed = evaluation.Findings
            .Where(finding => finding.Kind == ProtectionFindingKind.EncryptionCouldNotBeConfirmed && finding.ServerAddress is not null)
            .Select(finding => finding.ServerAddress!)
            .ToHashSet();

        List<(ObservedDnsServer Server, EvidenceLineKind Kind)> serverKinds = servers
            .Select(server => (server, serversNotConfirmed.Contains(server.ServerAddress)
                ? EvidenceLineKind.NotConfirmed
                : server.EncryptionConfiguration switch
                {
                    DnsServerEncryptionConfiguration.DnsOverHttpsRequired => EvidenceLineKind.EncryptionRequired,
                    DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback => EvidenceLineKind.FallbackAllowed,
                    _ => EvidenceLineKind.NotEncrypted,
                }))
            .ToList();

        // The weakest setting decides the line: one unencrypted server is enough for
        // lookups to travel unencrypted.
        EvidenceLineKind weakestKind = serverKinds.Max(serverKind => serverKind.Kind);
        bool allServersAlike = serverKinds.All(serverKind => serverKind.Kind == weakestKind);
        // When the servers differ, the sentence names each, so the weakest is not hidden.
        string settingSentence = allServersAlike
            ? $"{connectionName}, {DescribeSetting(weakestKind)}"
            : $"{connectionName}: " + string.Join("; ", serverKinds.Select(serverKind => $"{serverKind.Server.ServerAddress} {DescribeSetting(serverKind.Kind)}"));

        List<string> labels = FindProviderNames(servers, evaluation);
        List<IPAddress> serversWithoutProvider = servers
            .Select(server => server.ServerAddress)
            .Where(serverAddress => FindProviderName(serverAddress, evaluation) is null)
            .ToList();
        if (serversWithoutProvider.Any(DnsExplainer.IsLocalNetworkAddress))
        {
            labels.Add(isOrganizationLikely ? "A server on your network" : "Your router");
        }

        if (serversWithoutProvider.Any(serverAddress => !DnsExplainer.IsLocalNetworkAddress(serverAddress)))
        {
            labels.Add("Not recognized");
        }

        return CreateRow(connectionName, JoinWithAnd(labels), settingSentence, addresses, weakestKind);
    }

    private static HomeEvidenceRow CreateRow(string connectionName, string providerLabel, string settingSentence, string addressLine, EvidenceLineKind lineKind)
    {
        return new HomeEvidenceRow(
            connectionName,
            providerLabel,
            settingSentence,
            addressLine,
            lineKind,
            $"This PC to {providerLabel}, {settingSentence}. {addressLine}.");
    }

    private static string DescribeSetting(EvidenceLineKind lineKind)
    {
        return lineKind switch
        {
            EvidenceLineKind.EncryptionRequired => "encryption required",
            EvidenceLineKind.FallbackAllowed => "encryption preferred, fallback allowed",
            EvidenceLineKind.NotConfirmed => "encryption not confirmed",
            _ => "not encrypted",
        };
    }

    private static string DescribeWhatUseQuad9Replaces(DnsProtectionEvaluation evaluation, List<string> otherProviders)
    {
        if (otherProviders.Count > 0)
        {
            return $"Replaces {JoinWithAnd(otherProviders)} with Quad9, with encryption required.";
        }

        return evaluation.ProviderNames.Count == 0
            ? "Replaces it with Quad9, with encryption required."
            : "Sets Quad9 with encryption required.";
    }

    private static List<string> FindProvidersOtherThanQuad9(DnsProtectionEvaluation evaluation)
    {
        return evaluation.ProviderNames.Where(providerName => !IsSetByDnsGuardian(providerName)).ToList();
    }

    private static bool IsSetByDnsGuardian(string providerName)
    {
        return DnsProfile.BuiltIn.Any(profile => profile.DisplayName == providerName);
    }

    private static IEnumerable<ObservedDnsServer> GetDnsServersIpv4First(ObservedNetworkAdapter connection)
    {
        return connection.GetDnsServers(AddressFamily.InterNetwork)
            .Concat(connection.GetDnsServers(AddressFamily.InterNetworkV6))
            .Where(server => !server.IsWindowsPlaceholderAddress);
    }

    private static List<string> FindProviderNames(List<ObservedDnsServer> servers, DnsProtectionEvaluation? evaluation)
    {
        return servers
            .Select(server => FindProviderName(server.ServerAddress, evaluation))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// The provider a server address belongs to. With an evaluation, only a provider the
    /// evaluation itself named: it may have declined to name one whose servers are reached
    /// through some other DNS-over-HTTPS address.
    /// </summary>
    private static string? FindProviderName(IPAddress serverAddress, DnsProtectionEvaluation? evaluation)
    {
        string? providerName = DnsProvider.BuiltIn
            .FirstOrDefault(provider => provider.ServerAddresses.Contains(serverAddress))?.ProviderName;

        return providerName is not null && (evaluation is null || evaluation.ProviderNames.Contains(providerName))
            ? providerName
            : null;
    }

    private static string JoinWithAnd(List<string> items)
    {
        return items.Count <= 2
            ? string.Join(" and ", items)
            : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
    }
}
