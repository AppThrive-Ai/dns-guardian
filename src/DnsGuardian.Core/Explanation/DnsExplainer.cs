using System.Globalization;
using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Explanation;

/// <summary>
/// The "Explain my DNS" text for one observation (PRD section 11).
/// </summary>
/// <param name="StateName">The name of the state being explained, for example "DNS Secured".</param>
/// <param name="WhatThisMeans">What the state means for the user, in plain language.</param>
/// <param name="WhoAnswersYourLookups">Who provides DNS, as far as DNS Guardian can tell.</param>
/// <param name="Reasons">Every reason the state is not Secured, one sentence each. Empty when it is Secured.</param>
/// <param name="WhatYouCanDo">Steps the user can take. Never empty.</param>
/// <param name="TechnicalDetails">The observed facts behind the explanation, for the expandable section.</param>
public sealed record DnsExplanation(
    string StateName,
    string WhatThisMeans,
    string WhoAnswersYourLookups,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<string> WhatYouCanDo,
    IReadOnlyList<string> TechnicalDetails);

/// <summary>
/// Writes the "Explain my DNS" text from what was observed and how it was evaluated.
/// </summary>
/// <remarks>
/// <para>
/// Deterministic and local: the same observation always produces the same text, and nothing
/// is computed anywhere but on this PC. Pure: it reads its arguments and has no access to
/// the system or the network (PRD sections 11 and 23).
/// </para>
/// <para>
/// The explanation only restates what was observed. It never claims to know what happens to
/// an individual lookup, never calls an unrecognized provider unsafe, and never suggests
/// that DNS Guardian will change anything by itself.
/// </para>
/// </remarks>
public static class DnsExplainer
{
    /// <summary>Explains one observation and its evaluation.</summary>
    /// <param name="observation">What was read from Windows.</param>
    /// <param name="evaluation">The evaluation of that same observation.</param>
    public static DnsExplanation Explain(DnsObservation observation, DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(evaluation);

        return new DnsExplanation(
            DnsProtectionDescriber.DescribeState(evaluation.State),
            ExplainWhatThisMeans(
                evaluation.State,
                // Also for one that rules send some names to: those lookups too go
                // to DNS servers of its own.
                evaluation.VpnOrVirtualAdapterFindings.Count > 0 || observation.VpnOrVirtualNetworksAskedForSomeNames.Any(),
                evaluation.StateAtTheTop == DnsProtectionState.DnsViaVpn ? evaluation.NameOfVpnAskedFirst : null),
            ExplainWhoAnswers(observation, evaluation),
            evaluation.Findings.Select(DnsProtectionDescriber.DescribeFinding).ToList(),
            SuggestWhatToDo(evaluation),
            ListTechnicalDetails(observation, evaluation));
    }

    /// <summary>
    /// Whether an address belongs to a local network rather than the public Internet. Such
    /// a DNS server is usually the home router, which forwards lookups to someone else.
    /// </summary>
    public static bool IsLocalNetworkAddress(IPAddress serverAddress)
    {
        ArgumentNullException.ThrowIfNull(serverAddress);

        if (serverAddress.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return serverAddress.IsIPv6LinkLocal || serverAddress.IsIPv6UniqueLocal || serverAddress.IsIPv6SiteLocal;
        }

        byte[] addressBytes = serverAddress.GetAddressBytes();
        byte firstByte = addressBytes[0];
        byte secondByte = addressBytes[1];

        // The private ranges (10/8, 172.16/12, 192.168/16), link-local (169.254/16), and the
        // range Internet providers use on their own side of a shared connection (100.64/10).
        return firstByte == 10
            || (firstByte == 172 && secondByte >= 16 && secondByte <= 31)
            || (firstByte == 192 && secondByte == 168)
            || (firstByte == 169 && secondByte == 254)
            || (firstByte == 100 && secondByte >= 64 && secondByte <= 127);
    }

    /// <summary>
    /// True for an address a home or office network gives its own devices: the private
    /// ranges and link-local addresses. Unlike <see cref="IsLocalNetworkAddress"/> it
    /// leaves out 100.64.0.0/10, which is a provider's network and not the person's.
    /// A default gateway at such an address is taken for the router.
    /// </summary>
    public static bool IsPrivateOrLinkLocalAddress(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal;
        }

        byte[] addressBytes = address.GetAddressBytes();
        byte firstByte = addressBytes[0];
        byte secondByte = addressBytes[1];
        return firstByte == 10
            || (firstByte == 172 && secondByte >= 16 && secondByte <= 31)
            || (firstByte == 192 && secondByte == 168)
            || (firstByte == 169 && secondByte == 254);
    }

    /// <summary>Between the short paragraphs of "What this means": an empty line.</summary>
    private const string ParagraphBreak = "\n\n";

    /// <param name="state">The state the explanation is for.</param>
    /// <param name="isAVpnNotSetToRequireEncryption">
    /// True when a VPN or virtual network with its own DNS is active and Windows does not
    /// hold required encryption for it. The state is that of the person's own
    /// connections, so "Windows on this PC is set up to send them encrypted" would then
    /// say more than is true: the sentence names those connections, and the VPN is said.
    /// </param>
    /// <param name="nameOfVpnAskedFirst">
    /// The VPN or virtual network Windows prefers, while the state at the top is DNS
    /// via VPN, or null. A paragraph then says what that means for the other
    /// connections: with two ordinary connections Windows was measured to ask both at
    /// the same moment and to use the preferred one's answer if it has one (owner,
    /// 2026-12-27).
    /// </param>
    private static string ExplainWhatThisMeans(DnsProtectionState state, bool isAVpnNotSetToRequireEncryption, string? nameOfVpnAskedFirst)
    {
        string explanation = ExplainWhatThisMeans(state, isAVpnNotSetToRequireEncryption);
        return nameOfVpnAskedFirst is null
            ? explanation
            : $"{explanation}{ParagraphBreak}Windows uses the answer of the connection it prefers, if it has one. While \"{nameOfVpnAskedFirst}\" is connected, that is its DNS server. Your other connections may be asked at the same time.";
    }

    private static string ExplainWhatThisMeans(DnsProtectionState state, bool isAVpnNotSetToRequireEncryption)
    {
        string where = isAVpnNotSetToRequireEncryption ? "On your own connections, Windows" : "Windows on this PC";
        string aboutTheVpn = isAVpnNotSetToRequireEncryption
            ? ParagraphBreak + "A VPN or virtual network on this PC uses its own DNS servers, for which Windows holds no setting that requires encryption. Lookups it handles may be protected by the VPN itself, which DNS Guardian cannot see."
            : string.Empty;

        const string whatDnsIs =
            "Every time you open a website or an app connects, your PC first asks a DNS service where to find it. Those questions are called DNS lookups, and they show which sites and services you use.";

        // Said wherever the state says lookups are encrypted: who still sees them, and
        // that this is a report of Windows' settings, which a program can go around.
        const string whatEncryptionLeavesOpen =
            "The provider that answers your lookups still sees them. Encryption hides them on the way there."
            + ParagraphBreak
            + "Some apps, such as web browsers, can use their own DNS. DNS Guardian reports Windows' settings only.";

        return state switch
        {
            DnsProtectionState.DnsSecured =>
                $"{whatDnsIs}{ParagraphBreak}{where} is set up to send them encrypted, and to never send them unencrypted. That setup is what keeps other people on your network from reading or changing them.{aboutTheVpn}{ParagraphBreak}{whatEncryptionLeavesOpen}",
            DnsProtectionState.DnsPartlySecured =>
                $"{whatDnsIs}{ParagraphBreak}{where} is set up to send them encrypted, but it is also allowed to send them unencrypted when the encrypted connection fails. When that happens, other people on your network can read or change them, and nothing tells you it happened.{aboutTheVpn}{ParagraphBreak}{whatEncryptionLeavesOpen}",
            DnsProtectionState.DnsNotSecured =>
                $"{whatDnsIs}{ParagraphBreak}On this PC, some or all of them are not set up to be encrypted, or DNS Guardian could not confirm that they are. Unencrypted lookups can be read or changed by other people on your network and by whoever runs it.",
            _ =>
                "Windows does not report normal Internet access, so DNS Guardian is not checking DNS right now. This is a connection matter, not a security alarm. DNS will be checked again by itself when Windows reports Internet access.",
        };
    }

    /// <summary>
    /// Says who answers this PC's lookups, as far as that can be known from the settings
    /// alone: providers DNS Guardian recognizes by name, the local network (usually the
    /// router), other addresses as not recognized, and the DNS of a VPN, a virtual network or
    /// another connection DNS Guardian leaves alone.
    /// </summary>
    /// <remarks>
    /// Nothing is looked up to find out who owns an address. Behind a router the real
    /// provider cannot be seen from the PC, and the text says so instead of guessing.
    /// </remarks>
    public static string ExplainWhoAnswers(DnsObservation observation, DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(evaluation);

        if (evaluation.State == DnsProtectionState.NoInternet)
        {
            return "Not checked while there is no Internet access.";
        }

        if (evaluation.ProviderNames.Count == 0 && evaluation.UnrecognizedServerAddresses.Count == 0)
        {
            return "DNS Guardian found no DNS servers to name.";
        }

        List<string> sentences = [];

        if (evaluation.ProviderNames.Count > 0)
        {
            sentences.Add($"Your DNS settings point to {JoinWithAnd(evaluation.ProviderNames)}.");
        }

        // Only a private address on the user's own Wi-Fi or Ethernet connection is likely to
        // be the router. The same kind of address on a VPN adapter is the far end of the VPN.
        HashSet<IPAddress> serversOfUsersConnections = observation.ManagementCandidates
            .SelectMany(connection => connection.GetDnsServers(AddressFamily.InterNetwork)
                .Concat(connection.GetDnsServers(AddressFamily.InterNetworkV6)))
            .Select(server => server.ServerAddress)
            .ToHashSet();

        List<IPAddress> localNetworkServers = evaluation.UnrecognizedServerAddresses
            .Where(address => IsLocalNetworkAddress(address) && serversOfUsersConnections.Contains(address))
            .ToList();
        // A VPN or virtual network's servers are not part of the evaluation's own list:
        // they do not count towards the state. They are still said here.
        List<IPAddress> serversOfVpnsOrVirtualNetworks = observation.ActiveVpnOrVirtualAdaptersWithDns
            .SelectMany(adapter => adapter.GetDnsServers(AddressFamily.InterNetwork)
                .Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6)))
            .Where(server => !server.IsWindowsPlaceholderAddress)
            .Select(server => server.ServerAddress)
            .Where(address => !serversOfUsersConnections.Contains(address))
            .Distinct()
            .ToList();
        List<IPAddress> serversOfConnectionsOfAnotherKind = evaluation.UnrecognizedServerAddresses
            .Where(address => !serversOfUsersConnections.Contains(address) && !serversOfVpnsOrVirtualNetworks.Contains(address))
            .Distinct()
            .ToList();
        List<IPAddress> serversOfOtherConnections = [.. serversOfConnectionsOfAnotherKind, .. serversOfVpnsOrVirtualNetworks];
        List<IPAddress> otherUnrecognizedServers = evaluation.UnrecognizedServerAddresses
            .Except(localNetworkServers)
            .Except(serversOfOtherConnections)
            .ToList();

        if (localNetworkServers.Count > 0)
        {
            sentences.Add(
                $"{(sentences.Count == 0 ? "Your DNS settings point" : "They also point")} to {JoinAddressesWithAnd(localNetworkServers)} on your local network. That is usually your router, which passes your lookups on to a DNS service chosen by your Internet provider or by whoever set up the network.");
        }

        if (otherUnrecognizedServers.Count > 0)
        {
            sentences.Add(
                $"{(sentences.Count == 0 ? "Your DNS settings point" : "They also point")} to {JoinAddressesWithAnd(otherUnrecognizedServers)}, which DNS Guardian does not recognize. That does not mean it is unsafe: DNS Guardian only knows a few providers by name.");
        }

        if (serversOfOtherConnections.Count > 0)
        {
            // One name for it everywhere: "VPN or virtual network" (owner, 2026-12-10).
            string whoHasItsOwnDns =
                serversOfConnectionsOfAnotherKind.Count == 0 ? "A VPN or virtual network on this PC has its own DNS"
                : serversOfVpnsOrVirtualNetworks.Count == 0 ? "Another connection on this PC has its own DNS"
                : "A VPN or virtual network and another connection on this PC have their own DNS";
            sentences.Add(
                $"{whoHasItsOwnDns} ({JoinAddressesWithAnd(serversOfOtherConnections)}), chosen by whoever provides that connection. Some lookups may go there.");
        }

        return string.Join(" ", sentences);
    }

    private const string VpnUsesItsOwnDnsSuggestion =
        "A VPN or virtual network on this PC uses its own DNS. That is normal, especially for a work VPN, and its DNS is decided by whoever provides it. A VPN may protect those lookups in its own way, which DNS Guardian cannot see. Nothing here needs changing because of it.";

    private static List<string> SuggestWhatToDo(DnsProtectionEvaluation evaluation)
    {
        HashSet<ProtectionFindingKind> findingKinds = evaluation.Findings.Select(finding => finding.Kind).ToHashSet();
        List<string> suggestions = [];

        // A VPN or virtual network does not lower the state, so this is said in every
        // state, also when nothing needs doing.
        bool isVpnWithoutEncryptionSettingActive = evaluation.VpnOrVirtualAdapterFindings
            .Any(finding => finding.Kind == ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns);

        if (evaluation.State == DnsProtectionState.DnsSecured)
        {
            suggestions.Add("Nothing needs doing. DNS Guardian keeps watching and will show here if this changes.");
            if (isVpnWithoutEncryptionSettingActive)
            {
                suggestions.Add(VpnUsesItsOwnDnsSuggestion);
            }

            return suggestions;
        }

        if (findingKinds.Contains(ProtectionFindingKind.WindowsReportsLimitedInternet))
        {
            suggestions.Add("If this is guest, hotel, or airport Wi-Fi, open your browser and sign in or accept the network's terms.");
        }

        if (findingKinds.Contains(ProtectionFindingKind.WindowsReportsNoInternet))
        {
            suggestions.Add("Check that Wi-Fi is on or the network cable is plugged in, and that your router or modem is online.");
        }

        // Under an organization's policy the user's own changes either have no effect or
        // are not theirs to make, so no do-it-yourself steps are offered.
        bool isUnderSystemPolicy =
            findingKinds.Contains(ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps)
            || findingKinds.Contains(ProtectionFindingKind.SystemPolicyNotUnderstood);
        bool canUserImproveOwnConnection = !isUnderSystemPolicy
            && (findingKinds.Contains(ProtectionFindingKind.EncryptionNotConfigured)
                || findingKinds.Contains(ProtectionFindingKind.EncryptionCouldNotBeConfirmed)
                || findingKinds.Contains(ProtectionFindingKind.PlaintextFallbackAllowed));

        if (isUnderSystemPolicy)
        {
            suggestions.Add("If this PC belongs to your work or school, its DNS settings are theirs to decide. Ask your IT administrator before changing anything.");
        }

        if (!isUnderSystemPolicy
            && (findingKinds.Contains(ProtectionFindingKind.EncryptionNotConfigured)
                || findingKinds.Contains(ProtectionFindingKind.EncryptionCouldNotBeConfirmed)))
        {
            suggestions.Add("DNS Guardian can set this up for you with Quad9: choose Secure my DNS on Home. Windows asks for your approval, your current settings are saved first, and they are put back if the Internet stops working right after the change.");
            suggestions.Add("To do it yourself, or to use a different provider: open Windows Settings > Network & internet, choose your connection, edit DNS server assignment, enter a DNS provider that supports encryption (for example Quad9: 9.9.9.9 and 149.112.112.112), and set DNS over HTTPS to On with fallback to plaintext off.");
        }

        if (!isUnderSystemPolicy && findingKinds.Contains(ProtectionFindingKind.PlaintextFallbackAllowed))
        {
            suggestions.Add("To close the gap: open Windows Settings > Network & internet, choose your connection, edit DNS server assignment, and turn Fallback to plaintext off for each DNS server.");
        }

        if (canUserImproveOwnConnection)
        {
            suggestions.Add("Be aware: guest, hotel, and airport Wi-Fi that asks you to sign in may not work with these settings. If you cannot get online there, open DNS options and choose Use Windows Defaults, sign in, and check again.");
        }

        if (isVpnWithoutEncryptionSettingActive)
        {
            suggestions.Add(VpnUsesItsOwnDnsSuggestion);
        }

        if (findingKinds.Contains(ProtectionFindingKind.OtherConnectionUsesUnencryptedDns)
            || findingKinds.Contains(ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback))
        {
            suggestions.Add("Another connection on this PC, such as a tethered phone or a VPN, uses its own DNS, which DNS Guardian does not manage. If you do not need that connection, turning it off removes the gap.");
        }

        if (findingKinds.Contains(ProtectionFindingKind.DnsSettingsUnreadable)
            || findingKinds.Contains(ProtectionFindingKind.NoDnsServersFound)
            || findingKinds.Contains(ProtectionFindingKind.NoConnectionToEvaluate))
        {
            suggestions.Add("Choose Check again. If the result stays the same, the technical details below show what Windows reported.");
        }

        return suggestions;
    }

    private static List<string> ListTechnicalDetails(DnsObservation observation, DnsProtectionEvaluation evaluation)
    {
        List<string> details =
        [
            $"State: {DnsProtectionDescriber.DescribeState(evaluation.State)}",
            $"Internet connection: {DnsObservationDescriber.DescribeConnectivity(observation.WindowsConnectivityState)}",
            $"Active connection: {DnsObservationDescriber.DescribeActiveConnections(observation)}",
            $"IPv4 DNS: {DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetwork)}",
            $"IPv6 DNS: {DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetworkV6)}",
            $"VPN or virtual network: {DnsObservationDescriber.DescribeVpnIndication(observation)}",
            $"Windows policy for DNS over HTTPS on this PC: {DescribeSystemPolicy(observation.DnsOverHttpsSystemPolicy)}",
            string.Create(CultureInfo.InvariantCulture, $"Checked at {observation.ObservedAtUtc.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC, {DnsObservationDescriber.DescribeTrigger(observation.Trigger)}."),
            "DNS Guardian reads how Windows is set up. Windows offers no way to watch individual lookups, so this is not a record of what was sent.",
        ];

        return details;
    }

    private static string DescribeSystemPolicy(DnsOverHttpsSystemPolicy systemPolicy)
    {
        return systemPolicy switch
        {
            DnsOverHttpsSystemPolicy.NotConfigured => "not set",
            DnsOverHttpsSystemPolicy.Prohibited => "DNS over HTTPS is turned off",
            DnsOverHttpsSystemPolicy.Allowed => "DNS over HTTPS is allowed",
            DnsOverHttpsSystemPolicy.Required => "DNS over HTTPS is required",
            _ => "set to a value DNS Guardian does not recognize",
        };
    }

    private static string JoinAddressesWithAnd(IReadOnlyList<IPAddress> addresses)
    {
        return JoinWithAnd(addresses.Select(address => address.ToString()).ToList());
    }

    private static string JoinWithAnd(IReadOnlyList<string> items)
    {
        return items.Count switch
        {
            0 => string.Empty,
            1 => items[0],
            _ => $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}",
        };
    }
}
