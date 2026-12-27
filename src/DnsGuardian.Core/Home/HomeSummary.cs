using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Core.Quad9Test;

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

/// <summary>
/// The first stop on the network for the lookups of one of the person's own
/// connections, as far as Windows' settings say: what the middle of the connection's
/// row in Home's strip stands for (owner, 2026-12-13).
/// </summary>
public enum HomeFirstStopKind
{
    /// <summary>Not worked out: a VPN or virtual network, whose row has no middle stop.</summary>
    None = 0,

    /// <summary>A DNS server of the connection is its default gateway: the router answers lookups.</summary>
    RouterAnswers = 1,

    /// <summary>
    /// A DNS server of the connection is at an address of the local network and is not
    /// its default gateway: another device on the network answers lookups.
    /// </summary>
    DnsServerOnTheNetworkAnswers = 2,

    /// <summary>
    /// No DNS server is on the local network, and the default gateway is at a private
    /// or link-local address: lookups go to a provider through the router, which
    /// passes them on.
    /// </summary>
    RouterPassesOn = 3,

    /// <summary>
    /// No DNS server is on the local network, and there is no default gateway or it is
    /// not at a private or link-local address (a provider's own network, such as
    /// 100.64.0.0/10): lookups are passed on by the network the connection leads to.
    /// </summary>
    ThisNetworkPassesOn = 4,
}

/// <summary>
/// What stands at the far end of the line from "This PC": it chooses the icon drawn there.
/// </summary>
public enum HomeDestinationKind
{
    /// <summary>Nothing more is known: not recognized, not confirmed, or not reported.</summary>
    Unknown = 0,

    /// <summary>Every server belongs to a DNS provider DNS Guardian knows by name.</summary>
    DnsProvider = 1,

    /// <summary>A server at an address of the local network: the router, or a server of the organization.</summary>
    LocalNetwork = 2,

    /// <summary>Windows does not report normal Internet access.</summary>
    NotReached = 3,

    /// <summary>A VPN or virtual adapter DNS Guardian does not manage, with DNS of its own.</summary>
    VpnOrVirtualAdapter = 4,

    /// <summary>Another connection DNS Guardian does not manage, with DNS of its own.</summary>
    OtherConnection = 5,
}

/// <summary>
/// The one line Home draws, from "This PC" to who answers lookups, for the connection that
/// decides the state (docs/ux-brief.md, section 6, decision 26).
/// </summary>
/// <param name="LineKind">Which line style to draw.</param>
/// <param name="DestinationKind">Which icon stands at the far end.</param>
/// <param name="DestinationCaption">The words under the far end.</param>
/// <param name="DestinationTooltip">The caption with the DNS server addresses.</param>
/// <param name="SpokenSentence">The whole line as one sentence, for a screen reader.</param>
public sealed record HomeLine(
    EvidenceLineKind LineKind,
    HomeDestinationKind DestinationKind,
    string DestinationCaption,
    string DestinationTooltip,
    string SpokenSentence);

/// <summary>The two groups connection cards stand in on Home and on Details.</summary>
public enum HomeConnectionGroup
{
    /// <summary>
    /// The connections that decide the state at the top: Wi-Fi and Ethernet, and any other
    /// connection that is not a VPN or virtual network, such as a tethered phone.
    /// </summary>
    WifiAndEthernet = 0,

    /// <summary>A VPN or virtual network with its own DNS servers: shown, and left alone.</summary>
    VpnOrVirtualNetwork = 1,
}

/// <summary>One fact on a connection's card on Details, as a label and a value.</summary>
/// <param name="Label">What the fact is, for example "Encryption".</param>
/// <param name="Value">The fact.</param>
public sealed record HomeConnectionFact(string Label, string Value);

/// <summary>
/// One row of evidence: one connection that is connected and has DNS servers, because
/// that is where lookups can go. Home shows a card for each; Details lists their facts.
/// </summary>
/// <param name="ConnectionName">The connection's name in Windows, for example "Wi-Fi".</param>
/// <param name="ProviderLabel">The right-hand end of the line: a provider's name, "Your router", "Not recognized", and so on.</param>
/// <param name="SettingSentence">The connection and its encryption setting, for example "Wi-Fi, encryption required".</param>
/// <param name="AddressLine">Every DNS server address Windows holds for the connection, IPv4 first.</param>
/// <param name="LineKind">Which line style and icon to draw.</param>
/// <param name="SpokenSentence">The whole row as one sentence, for a screen reader.</param>
/// <param name="DestinationKind">What stands at the far end of the line.</param>
public sealed record HomeEvidenceRow(
    string ConnectionName,
    string ProviderLabel,
    string SettingSentence,
    string AddressLine,
    EvidenceLineKind LineKind,
    string SpokenSentence,
    HomeDestinationKind DestinationKind = HomeDestinationKind.Unknown)
{
    /// <summary>The heading over the first group of cards, when there are two groups.</summary>
    public const string WifiAndEthernetHeading = "Wi-Fi and Ethernet";

    /// <summary>The heading over the first group when a cellular connection is in it.</summary>
    public const string WifiEthernetAndCellularHeading = "Wi-Fi, Ethernet and Cellular";

    /// <summary>
    /// The heading over the first group when it holds a connection of a kind that has no
    /// word here, such as Bluetooth or one Windows does not classify.
    /// </summary>
    public const string YourConnectionsHeading = "Your connections";

    /// <summary>The heading over the second group of cards.</summary>
    public const string VpnOrVirtualNetworkHeading = "VPN or virtual network";

    /// <summary>What a VPN or virtual network's card says after its assessment, on Home.</summary>
    public const string VpnNoteOnHome = "A VPN usually uses its own DNS. Not managed by DNS Guardian.";

    /// <summary>The same on Details, where there is room to say why its mark is neutral.</summary>
    public const string VpnNoteOnDetails = "A VPN usually uses its own DNS servers for the names it protects, and may protect those lookups in its own way, which DNS Guardian cannot see. Not managed by DNS Guardian.";

    /// <summary>Which group the card stands in.</summary>
    public HomeConnectionGroup Group { get; init; }

    /// <summary>What kind of connection it is: it chooses the card's icon.</summary>
    public AdapterCategory Category { get; init; }

    /// <summary>True for a Wi-Fi connection whose servers were set by hand for the connected network only.</summary>
    public bool IsSetForThisWifiNetworkOnly { get; init; }

    /// <summary>Whether Windows reports Internet access for this connection itself.</summary>
    public AdapterInternetAccess InternetAccess { get; init; }

    /// <summary>
    /// Where a VPN or virtual network comes from, as far as Windows reports it
    /// (<see cref="AdapterSourceDescriber"/>). Empty for any other connection.
    /// </summary>
    public string Source { get; init; } = string.Empty;

    /// <summary>The connection's facts for its card on Details, in the order they are read.</summary>
    public IReadOnlyList<HomeConnectionFact> Facts { get; init; } = [];

    /// <summary>
    /// Windows' DDR setting for the connection, when it is on and a server of the
    /// connection has no encryption setting of its own (DDR does not touch the others);
    /// otherwise null. A setting, never a result.
    /// </summary>
    public DesignatedResolverDiscoverySetting? DiscoveryOnForUnencryptedServers { get; init; }

    /// <summary>Windows' computer-wide DDR setting, or null when it could not be read.</summary>
    public bool? IsComputerWideDiscoveryOn { get; init; }

    /// <summary>
    /// The facts for the card on Details, with the line "Encrypted DNS discovery" after
    /// "Encryption" where it applies. It is made here, not once with the other facts,
    /// because its words depend on how Windows reported that the last test lookup left
    /// this PC, which is known only after the test.
    /// </summary>
    /// <param name="testLookupTransport">How Windows reported that the last test lookup left this PC.</param>
    public IReadOnlyList<HomeConnectionFact> DescribeFacts(LookupTransport testLookupTransport = LookupTransport.NotReported)
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(DiscoveryOnForUnencryptedServers, IsComputerWideDiscoveryOn, testLookupTransport);
        if (statement is null)
        {
            return Facts;
        }

        List<HomeConnectionFact> facts = [.. Facts];
        int afterEncryption = facts.FindIndex(fact => fact.Label == "Encryption") + 1;
        facts.Insert(afterEncryption > 0 ? afterEncryption : facts.Count, new HomeConnectionFact(DesignatedResolverDiscoveryDescriber.DetailsLabel, statement));
        return facts;
    }

    /// <summary>
    /// The card's whole sentence for a screen reader, with the "Encrypted DNS discovery"
    /// line after it where the card shows that line: the line is hidden from a screen
    /// reader as a row, so it is heard here.
    /// </summary>
    /// <param name="testLookupTransport">The same transport the card's facts were made with.</param>
    public string DescribeSpokenSentence(LookupTransport testLookupTransport = LookupTransport.NotReported)
    {
        string? statement = DesignatedResolverDiscoveryDescriber.DescribeForDetails(DiscoveryOnForUnencryptedServers, IsComputerWideDiscoveryOn, testLookupTransport);
        return statement is null ? SpokenSentence : $"{SpokenSentence} {DesignatedResolverDiscoveryDescriber.DetailsLabel}: {statement}";
    }

    /// <summary>The adapter's description as Windows gives it, such as "Intel(R) Ethernet Controller I226-V". Empty when Windows gives none.</summary>
    public string AdapterDescription { get; init; } = string.Empty;

    /// <summary>The connection's IPv4 DNS server addresses as Windows holds them, in order. For the hover text on Home's strip; the same addresses as on Details.</summary>
    public IReadOnlyList<string> Ipv4DnsServers { get; init; } = [];

    /// <summary>The connection's IPv6 DNS server addresses as Windows holds them, in order, without Windows' placeholder addresses.</summary>
    public IReadOnlyList<string> Ipv6DnsServers { get; init; } = [];

    /// <summary>How the IPv4 DNS servers were set, as a sentence ("Set manually on this PC."), or empty when Windows does not say.</summary>
    public string HowIpv4DnsServersWereSet { get; init; } = string.Empty;

    /// <summary>How the IPv6 DNS servers were set, as a sentence, or empty when Windows does not say.</summary>
    public string HowIpv6DnsServersWereSet { get; init; } = string.Empty;

    /// <summary>The first stop on the network for this connection's lookups; <see cref="HomeFirstStopKind.None"/> for a VPN or virtual network.</summary>
    public HomeFirstStopKind FirstStop { get; init; }

    /// <summary>The addresses of the connection's IPv4 default gateway as Windows holds them. For Details and the hover text on Home's strip; never stored.</summary>
    public IReadOnlyList<string> Ipv4DefaultGateways { get; init; } = [];

    /// <summary>The addresses of the connection's IPv6 default gateway as Windows holds them.</summary>
    public IReadOnlyList<string> Ipv6DefaultGateways { get; init; } = [];

    /// <summary>A sentence under the facts on Details, or empty.</summary>
    public string Note { get; init; } = string.Empty;

    /// <summary>
    /// True for a tunnel whose driver cannot carry anything unencrypted: today, one
    /// made by WireGuard's own kernel driver. The strip then draws its stretch as
    /// encrypted. What happens beyond the tunnel stays unseen.
    /// </summary>
    public bool IsTunnelThatAlwaysEncrypts { get; init; }

    /// <summary>
    /// The tag of a VPN or virtual network whose DNS servers Windows prefers by
    /// interface metric. It names whose answer Windows uses, not an order of asking:
    /// Windows was measured to send a lookup to the DNS servers of two connections at
    /// the same moment and to use the preferred one's answer if it has one (owner,
    /// 2026-12-27).
    /// </summary>
    public const string PreferredTag = "Preferred";

    /// <summary>The tag of a VPN or virtual network that a name-resolution rule for every name sends lookups to.</summary>
    public const string AskedForEveryNameTag = "Asked for every name";

    /// <summary>The tag of a VPN or virtual network that rules send particular names to.</summary>
    public const string AskedForSomeNamesTag = "Asked for some names";

    /// <summary>
    /// The tag beside the card's title: <see cref="PreferredTag"/>,
    /// <see cref="AskedForEveryNameTag"/>, <see cref="AskedForSomeNamesTag"/>, or
    /// empty. Only a VPN or virtual network carries one (request 10, part B). It states
    /// what Windows holds, not where a lookup went.
    /// </summary>
    public string LookupsTag { get; init; } = string.Empty;

    /// <summary>
    /// True for the VPN or virtual network whose DNS answers Windows uses for every
    /// lookup: the one it prefers, or the one a rule for every name sends lookups to.
    /// The code calls it the VPN "asked first", after
    /// <see cref="DnsObservation.VpnOrVirtualNetworkAskedFirst"/>, although Windows
    /// may ask other connections at the same moment.
    /// </summary>
    public bool IsVpnAskedFirst => LookupsTag is PreferredTag or AskedForEveryNameTag;

    /// <summary>
    /// The interface metric Windows holds for this connection, for the address family
    /// whose DNS servers it has (the lower of the two where it has both). Windows
    /// prefers the lowest. Null when the connection has no DNS server or Windows did
    /// not report one.
    /// </summary>
    public uint? InterfaceMetric { get; init; }

    /// <summary>
    /// The number Home calls this connection by, 1, 2, 3, by its interface metric, or
    /// null: for a connection that shares its metric with another, one behind such a
    /// tie, one a name-resolution rule for every name overrules, and when there is no
    /// other connection to compare with. Home shows this place and never the metric.
    /// </summary>
    public int? PreferencePlace { get; init; }

    /// <summary>
    /// The names that name-resolution rules send to DNS servers reached through this
    /// connection, ordinary names first. Shown in the window only: never written to
    /// the history and never put in a notification.
    /// </summary>
    public IReadOnlyList<string> NamesAskedFor { get; init; } = [];

    /// <summary>False for a VPN or virtual network that has a card only because rules point to it.</summary>
    public bool HasItsOwnDnsServers { get; init; } = true;

    /// <summary>
    /// True when the card's small state mark is drawn without a state's color: for a VPN
    /// or virtual network unless Windows holds required encryption for it. Lookups to a
    /// tunnel's DNS server may be encrypted by the tunnel itself, which DNS Guardian
    /// cannot see, so the mark of "not secured" would say more than is known (owner,
    /// 2026-12-10).
    /// </summary>
    public bool IsStateMarkNeutral =>
        Group == HomeConnectionGroup.VpnOrVirtualNetwork && LineKind != EvidenceLineKind.EncryptionRequired;

    /// <summary>Whether this connection has Internet access, in the card's words. Never a guess.</summary>
    /// <remarks>
    /// Windows reports a tunnel as a connection without Internet access of its own even
    /// while traffic goes through it (seen with WireGuard and Tailscale, 2026-12-10).
    /// "No Internet access" on a VPN or virtual network's card would read as "the VPN
    /// is down". So its card on Home does not carry these words at all, and on Details
    /// they say what Windows reports and that it is about the tunnel itself (owner and
    /// design session, 2026-12-10).
    /// </remarks>
    public string InternetAccessText => InternetAccess switch
    {
        AdapterInternetAccess.InternetAccess => "Internet access",
        AdapterInternetAccess.LimitedInternetAccess => "Limited Internet access",
        AdapterInternetAccess.NoInternetAccess => Group == HomeConnectionGroup.VpnOrVirtualNetwork
            ? "None of its own, as Windows reports"
            : "No Internet access",
        _ => "Internet access not reported",
    };

    // The words for the two settings that encrypt, as Home says them.
    internal const string EncryptionRequiredLabel = "encryption required";
    internal const string FallbackAllowedLabel = "encryption preferred, unencrypted fallback allowed";
    private const string ProtocolName = "DNS over HTTPS";

    /// <summary>
    /// The description of the connection's card on Home, under the connection's name:
    /// who answers and the encryption setting in Home's plain words, without the
    /// protocol's name. "Your router · not encrypted" for "Wi-Fi, not encrypted".
    /// </summary>
    /// <remarks>
    /// It begins with whether the connection has Internet access. A VPN or virtual
    /// network's is where it comes from, with its DNS words and note on a second line,
    /// and says nothing about Internet access (see <see cref="InternetAccessText"/>). While Windows reports no Internet access for the PC the sentence
    /// already says so, and it is not said twice.
    /// </remarks>
    public string HomeCardDescription
    {
        get
        {
            if (Group == HomeConnectionGroup.VpnOrVirtualNetwork && !HasItsOwnDnsServers)
            {
                // Asked for some names, by rule: the first name stands for the rest.
                string names = NamesAskedFor.Count switch
                {
                    0 => "all names",
                    1 => NamesAskedFor[0],
                    _ => $"{NamesAskedFor[0]} and {NamesAskedFor.Count - 1} more",
                };
                return $"{Source} · {names}. Not managed by DNS Guardian.";
            }

            if (Group == HomeConnectionGroup.VpnOrVirtualNetwork)
            {
                return $"{Source}\n{ProviderLabel} · {PlainSettingWithoutConnectionName.TrimEnd('.')}. {VpnNoteOnHome}";
            }

            return LineKind == EvidenceLineKind.NotReached
                ? $"{ProviderLabel} · {PlainSettingWithoutConnectionName}"
                : $"{InternetAccessText} · {ProviderLabel} · {PlainSettingWithoutConnectionName}";
        }
    }

    /// <summary>
    /// The connection's assessment in Home's plain words, without the connection's name
    /// and without a full stop: "not encrypted", "no encryption set in Windows".
    /// </summary>
    public string SettingWithoutConnectionNameInPlainWords => PlainSettingWithoutConnectionName.TrimEnd('.');

    /// <summary>The setting sentence without the connection's name in front, in Home's own words.</summary>
    private string PlainSettingWithoutConnectionName
    {
        get
        {
            foreach (string separator in (string[])[", ", ": "])
            {
                if (SettingSentence.StartsWith(ConnectionName + separator, StringComparison.Ordinal))
                {
                    return SettingSentence[(ConnectionName.Length + separator.Length)..];
                }
            }

            return SettingSentence;
        }
    }

    /// <summary>
    /// The encryption setting alone, for a card that already carries the connection's
    /// name: "Not encrypted" for "Wi-Fi, not encrypted". The two settings that encrypt
    /// are followed by the protocol's name, which Home's own sentence leaves out.
    /// </summary>
    public string SettingWithoutConnectionName
    {
        get
        {
            string setting = PlainSettingWithoutConnectionName;

            // One step down from Home the setting is given its precise name as well.
            // "Not encrypted" and "encryption not confirmed" name no protocol.
            setting = setting
                .Replace(EncryptionRequiredLabel, $"{EncryptionRequiredLabel} ({ProtocolName})", StringComparison.Ordinal)
                .Replace(FallbackAllowedLabel, $"{FallbackAllowedLabel} ({ProtocolName})", StringComparison.Ordinal);

            return setting.Length == 0 ? setting : char.ToUpperInvariant(setting[0]) + setting[1..];
        }
    }
}

/// <summary>
/// A name-resolution rule as a card: the rule for every name on Home and Details, and
/// rules for particular names that lead to no VPN on Details (request 12).
/// </summary>
/// <param name="Title">
/// "Rule for every name", or "Rule for 3 names". The card carries no tag: the title
/// already says the rule is for every name, and a tag would claim an order of asking
/// (owner, 2026-12-27).
/// </param>
/// <param name="Description">What the rule does and where Windows keeps it, for the card on Home.</param>
/// <param name="Facts">The rule's facts as rows, for Details: Names, DNS servers, Set, Set by.</param>
/// <param name="SpokenSentence">The whole card as one sentence, for a screen reader.</param>
public sealed record HomeRuleCard(string Title, string Description, IReadOnlyList<HomeConnectionFact> Facts, string SpokenSentence)
{
    /// <summary>The title of the card of a rule for every name, and the caption under the state.</summary>
    public const string RuleForEveryNameTitle = "Rule for every name";

    /// <summary>The heading over the rules for particular names on Details.</summary>
    public const string OtherRulesHeading = "Name-resolution rules";

    /// <summary>The caption under the rule card on Details.</summary>
    public const string AskQuad9Caption = "Checked with Quad9, below, shows whether Quad9 answers behind this rule.";
}

/// <summary>Everything Home says about one observation, in words (docs/ux-brief.md).</summary>
/// <param name="State">The state shown, or null before the first read.</param>
/// <param name="StateTitle">The state's name, or "Checking" before the first read.</param>
/// <param name="ProviderLine">Who answers lookups, in a few words.</param>
/// <param name="WhySentence">Why the state is what it is. Empty before the first read.</param>
/// <param name="EvidenceRows">One row per active connection of the user.</param>
/// <param name="OffersUseQuad9">True when Home shows <c>Secure my DNS</c>: for DNS Not Secured and DNS Partly Secured.</param>
/// <param name="UseQuad9Note">What <c>Secure my DNS</c> does in this state. With <see cref="HomeDescriber.UseQuad9SecondLine"/> it is the reason on Home's card with the button (<see cref="HomeRecommendationDescriber"/>). Empty when the button is not shown.</param>
/// <param name="OffersUseAutomaticDns">True when Home shows <c>Use Windows Defaults</c>: without Internet access, when DNS servers are set by hand.</param>
/// <param name="SecondaryLine">A further sentence under the buttons, or empty.</param>
/// <param name="LinksToDetails">
/// True when the cause lies where <c>Secure my DNS</c> would not help, such as a policy, a
/// VPN or another connection. Home's sentence under the state is then
/// <see cref="ProviderLine"/>, which names that cause (see <see cref="StateSentence"/>).
/// Home shows no link for it: the only "See what was found" link is on the card about
/// an organization or a VPN.
/// </param>
public sealed record HomeSummary(
    DnsProtectionState? State,
    string StateTitle,
    string ProviderLine,
    string WhySentence,
    IReadOnlyList<HomeEvidenceRow> EvidenceRows,
    bool OffersUseQuad9,
    string UseQuad9Note,
    bool OffersUseAutomaticDns,
    string SecondaryLine,
    bool LinksToDetails = false)
{
    /// <summary>
    /// The one sentence under the state on Home. It is fixed for each state when the
    /// state has its ordinary cause. When the cause lies where <c>Secure my DNS</c> would not
    /// help, or the settings could not be confirmed, it is <see cref="ProviderLine"/>,
    /// which names that cause; the fixed sentence would then say something untrue.
    /// </summary>
    public string StateSentence => ComposeStateSentence(whoCanSeeLookups: string.Empty);

    /// <summary>
    /// How the last test lookup left this PC, for one connection's card. The test went only
    /// through the connection Windows asks first, which is the first of the person's own
    /// (Wi-Fi and Ethernet) connections; on any other card the transport is not reported.
    /// </summary>
    /// <param name="row">The connection's card.</param>
    /// <param name="testLookupTransport">The transport Windows reported for the test lookup.</param>
    public LookupTransport DescribeTransportFor(HomeEvidenceRow row, LookupTransport testLookupTransport)
    {
        ArgumentNullException.ThrowIfNull(row);
        HomeEvidenceRow? connectionAskedFirst = EvidenceRows.FirstOrDefault(candidate => candidate.Group == HomeConnectionGroup.WifiAndEthernet);
        return connectionAskedFirst is not null && row == connectionAskedFirst ? testLookupTransport : LookupTransport.NotReported;
    }

    /// <summary>
    /// The sentence as Home shows it: <see cref="StateSentence"/>, in DNS Not Secured
    /// followed by who can see the lookups (request 17, part A), and ended with a full
    /// stop. The addition depends on Quad9's test, so it is not part of
    /// <see cref="StateSentence"/>, which a screen reader is told once per change of
    /// state.
    /// </summary>
    /// <param name="testReport">The result of Quad9's test made for this observation, or null when there is none.</param>
    /// <param name="isTestPending">True while a test for this observation is running or still to be made.</param>
    public string DescribeSentenceOnHome(Quad9TestReport? testReport, bool isTestPending)
    {
        string sentence = ComposeStateSentence(DescribeWhoCanSeeLookups(testReport, isTestPending));
        return sentence.EndsWith('.') ? sentence : sentence + ".";
    }

    /// <summary>Who can see lookups that leave this PC unencrypted, when a router stands first and nothing is known beyond it.</summary>
    public const string WhoeverRunsThisNetworkAndPossiblyYourProvider =
        "Whoever runs this network, and possibly your Internet provider, can see which websites you look up.";

    /// <summary>The same when Quad9's test says the lookup arrived at Quad9 encrypted: the router forwards it encrypted. Also said while the test is still to answer.</summary>
    public const string WhoeverRunsThisNetwork = "Whoever runs this network can see which websites you look up.";

    /// <summary>The same when lookups go unencrypted straight to a DNS service on the Internet.</summary>
    public const string WhoeverRunsThisNetworkAndYourProvider =
        "Whoever runs this network, and your Internet provider, can see which websites you look up.";

    /// <summary>
    /// What follows from unencrypted lookups for the person (request 17, part A; owner,
    /// 2026-12-11), or empty when nothing is added. Said only in DNS Not Secured with
    /// its ordinary cause, about the connection Windows asks first, which is the way
    /// the test's lookup took.
    /// </summary>
    /// <remarks>
    /// "Can see" is what unencrypted DNS means for whoever carries it (RFC 9076,
    /// sections 5.1 and 6.1). "Possibly" where the app does not know who the router
    /// forwards to or whether it encrypts. Nothing is added where an organization
    /// likely runs the network: who sees lookups there is the organization's matter,
    /// and the app knows nothing of it.
    /// While the test is still to answer, only what is true whatever it answers is
    /// said, that whoever runs the network can see: "and possibly your Internet
    /// provider" is the finding that the test left it open, and was shown for some
    /// seconds and then taken back when Quad9 answered (acceptance run on build
    /// 0.1.1173.0; owner decision 145).
    /// </remarks>
    public string DescribeWhoCanSeeLookups(Quad9TestReport? testReport, bool isTestPending)
    {
        bool isOrdinaryNotSecured = StateAtTheTop == DnsProtectionState.DnsNotSecured
            && !LinksToDetails
            && Line?.LineKind != EvidenceLineKind.NotConfirmed;
        HomeEvidenceRow? ownConnectionAskedFirst = EvidenceRows.FirstOrDefault(row => row.Group == HomeConnectionGroup.WifiAndEthernet);
        if (!isOrdinaryNotSecured || ownConnectionAskedFirst is not { LineKind: EvidenceLineKind.NotEncrypted })
        {
            return string.Empty;
        }

        if (ownConnectionAskedFirst.DestinationKind != HomeDestinationKind.LocalNetwork)
        {
            return WhoeverRunsThisNetworkAndYourProvider;
        }

        if (IsOrganizationLikely)
        {
            return string.Empty;
        }

        bool didTheLookupArriveEncrypted = testReport?.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt;
        return didTheLookupArriveEncrypted || isTestPending ? WhoeverRunsThisNetwork : WhoeverRunsThisNetworkAndPossiblyYourProvider;
    }

    /// <summary>True when an organization likely runs this PC. A DNS server at a private address is then "a server on your network".</summary>
    public bool IsOrganizationLikely { get; init; }

    private string ComposeStateSentence(string whoCanSeeLookups)
    {
        bool isCauseNamedByProviderLine = LinksToDetails
            || (State == DnsProtectionState.DnsNotSecured && Line?.LineKind == EvidenceLineKind.NotConfirmed);
        if (State is null)
        {
            return ProviderLine;
        }

        if (StateAtTheTop == DnsProtectionState.DnsViaVpn)
        {
            return ViaVpnSentence;
        }

        if (StateAtTheTop == DnsProtectionState.DnsViaRule)
        {
            return ViaRuleShortSentence;
        }

        string sentence = isCauseNamedByProviderLine
            ? ProviderLine
            : State switch
            {
                // The provider first, then the qualifier (request 17, part G; owner,
                // 2026-12-11). Where the far end is not a provider DNS Guardian
                // knows by name, it says so in place of a name.
                DnsProtectionState.DnsSecured => $"Lookups go to {(Line is { DestinationKind: HomeDestinationKind.DnsProvider } ? Line.DestinationCaption : ProviderNotRecognized)}, encrypted",
                DnsProtectionState.DnsPartlySecured => "Encrypted, but Windows may fall back",
                DnsProtectionState.DnsNotSecured => "Lookups leave this PC without encryption",
                _ => HomeDescriber.WaitsForInternetAccess,
            };

        if (whoCanSeeLookups.Length > 0)
        {
            sentence = $"{sentence.TrimEnd('.')}. {whoCanSeeLookups}";
        }

        // The state is that of the person's own connections. A VPN or virtual
        // network with its own DNS is said beside it, never folded into it.
        // Not said for one that rules send some names to: its card says that.
        bool doesAVpnOnlyUseItsOwnDns = EvidenceRows.Any(row =>
            row.Group == HomeConnectionGroup.VpnOrVirtualNetwork && row.LookupsTag.Length == 0);
        return doesAVpnOnlyUseItsOwnDns
            ? $"{sentence.TrimEnd('.')}. {VpnAlsoUsesItsOwnDns}"
            : sentence;
    }

    /// <summary>What stands for the provider in the sentence under DNS Secured when DNS Guardian does not know it by name.</summary>
    public const string ProviderNotRecognized = "an unrecognized DNS service";

    /// <summary>
    /// The sentence under the state DNS via VPN. The sentences under the states are
    /// short since the strip on Home explains them (owner, 2026-12-10); that DNS
    /// Guardian cannot see into the VPN is said by the strip's sentence. It says which
    /// DNS Windows prefers, not an order of asking (owner, 2026-12-27).
    /// </summary>
    public const string ViaVpnSentence = "Windows prefers a VPN's DNS for your lookups";

    /// <summary>The sentence Details opens with in the state DNS via VPN.</summary>
    public const string ViaVpnDetailsSentence = "Windows prefers a VPN or virtual network's DNS servers for your lookups, so they see them. DNS Guardian cannot see how it protects them.";

    /// <summary>
    /// The VPN or virtual network Windows asks first, or null. While it is set and
    /// Windows reports Internet access, the state at the top is DNS via VPN.
    /// </summary>
    public string? NameOfVpnAskedFirst { get; init; }

    /// <summary>
    /// The state shown at the top: DNS via VPN while a VPN or virtual network is asked
    /// first, otherwise <see cref="State"/>, which stays the state of the person's own
    /// connections and decides what Home offers.
    /// </summary>
    public DnsProtectionState? StateAtTheTop =>
        State is null || State == DnsProtectionState.NoInternet ? State
        : NameOfVpnAskedFirst is not null ? DnsProtectionState.DnsViaVpn
        : WhereTheRuleForEveryNameSends is not null ? DnsProtectionState.DnsViaRule
        : State;

    /// <summary>
    /// Where the rule for every name sends lookups, in Home's words, or null when
    /// there is no such rule that leads elsewhere than to a VPN. While it is set, and
    /// no VPN is asked first, the state at the top is DNS via Rule.
    /// </summary>
    public string? WhereTheRuleForEveryNameSends { get; init; }

    /// <summary>
    /// The sentence under the state DNS via Rule on Home. Short, because the strip
    /// under it says where the rule sends lookups and that DNS Guardian cannot see into
    /// it (owner, 2026-12-10).
    /// </summary>
    public const string ViaRuleShortSentence = "A rule sends every lookup elsewhere";

    /// <summary>The sentence Details opens with in the state DNS via Rule: where the rule sends lookups.</summary>
    public string ViaRuleSentence =>
        $"A rule on this PC sends every lookup to {WhereTheRuleForEveryNameSends}. DNS Guardian cannot see how they are handled there.";

    /// <summary>
    /// What Details adds to that sentence. It says only what Microsoft documents: the
    /// rules are looked at before a connection's own DNS servers. What Windows does
    /// when a rule's servers do not answer is not documented there, and is not said.
    /// </summary>
    public const string ViaRuleDetailsAddition = "Windows looks at such rules before your connections' own DNS servers, and this one is for every name.";

    /// <summary>The card of the rule for every name, shown above the connections, or null.</summary>
    public HomeRuleCard? RuleForEveryNameCard { get; init; }

    /// <summary>The rules for particular names that lead to no VPN or virtual network, for Details.</summary>
    public IReadOnlyList<HomeRuleCard> OtherNameResolutionRules { get; init; } = [];

    /// <summary>
    /// How Home names a VPN or virtual network in the strip: the device as Windows names it, such as "WireGuard Tunnel", which says
    /// what it is where the adapter's own name can be anything, even a provider's
    /// (owner, 2026-12-10, request 16). The adapter's name when Windows does not
    /// identify the device, and added in quotation marks when two rows on Home would
    /// otherwise read the same. Details and notifications give both.
    /// </summary>
    /// <param name="vpnRow">The VPN's or virtual network's row.</param>
    public string DescribeVpnOnHome(HomeEvidenceRow vpnRow)
    {
        ArgumentNullException.ThrowIfNull(vpnRow);

        bool isIdentified = vpnRow.Source.Length > 0 && vpnRow.Source != AdapterSourceDescriber.NotIdentified;
        if (!isIdentified)
        {
            return vpnRow.ConnectionName;
        }

        // The rows Home shows: one asked only for some names has none.
        int rowsWithTheSameSource = EvidenceRows.Count(row =>
            row.Group == HomeConnectionGroup.VpnOrVirtualNetwork
            && row.LookupsTag != HomeEvidenceRow.AskedForSomeNamesTag
            && row.Source == vpnRow.Source);
        return rowsWithTheSameSource > 1 ? $"{vpnRow.Source} \"{vpnRow.ConnectionName}\"" : vpnRow.Source;
    }

    /// <summary>The second sentence under the state when a VPN or virtual network with its own DNS is active.</summary>
    public const string VpnAlsoUsesItsOwnDns = "A VPN or virtual network also uses its own DNS.";

    /// <summary>The heading over a group of connection cards, for when there are two groups.</summary>
    public string DescribeGroupHeading(HomeConnectionGroup group)
    {
        if (group == HomeConnectionGroup.VpnOrVirtualNetwork)
        {
            return HomeEvidenceRow.VpnOrVirtualNetworkHeading;
        }

        // The heading names the kinds that are in the group (owner, 2026-12-10). A
        // phone's hotspot is Wi-Fi or Ethernet as Windows reports it and has no word of
        // its own.
        List<AdapterCategory> kinds = EvidenceRows
            .Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet)
            .Select(row => row.Category)
            .Distinct()
            .ToList();
        if (kinds.All(kind => kind is AdapterCategory.PhysicalEthernet or AdapterCategory.PhysicalWifi))
        {
            return HomeEvidenceRow.WifiAndEthernetHeading;
        }

        return kinds.All(kind => kind is AdapterCategory.PhysicalEthernet or AdapterCategory.PhysicalWifi or AdapterCategory.MobileBroadband)
            ? HomeEvidenceRow.WifiEthernetAndCellularHeading
            : HomeEvidenceRow.YourConnectionsHeading;
    }

    /// <summary>True when at least one VPN or virtual network with its own DNS servers is active.</summary>
    public bool HasVpnOrVirtualNetwork => EvidenceRows.Any(row => row.Group == HomeConnectionGroup.VpnOrVirtualNetwork);

    /// <summary>
    /// The line Home draws, or null before the first read. With several connections it is
    /// the one that decides the state: the row with the weakest setting, and among equals
    /// the user's own connection before any other adapter.
    /// </summary>
    public HomeLine? Line
    {
        get
        {
            if (State is null)
            {
                return null;
            }

            // A VPN or virtual network never decides the state, so it never decides the line.
            HomeEvidenceRow? decidingRow = EvidenceRows
                .Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet)
                .OrderByDescending(row => row.LineKind)
                .FirstOrDefault();
            if (decidingRow is null)
            {
                // No connection was found to draw. Nothing is claimed about the far end.
                EvidenceLineKind lineKind = State == DnsProtectionState.NoInternet ? EvidenceLineKind.NotReached : EvidenceLineKind.NotConfirmed;
                string caption = State == DnsProtectionState.NoInternet ? "Not reached" : "Not confirmed";
                return new HomeLine(
                    lineKind,
                    State == DnsProtectionState.NoInternet ? HomeDestinationKind.NotReached : HomeDestinationKind.Unknown,
                    caption,
                    caption,
                    $"{ProviderLine}.");
            }

            // The caption names a provider, never an adapter: an adapter can carry any
            // name, and a tunnel named like a provider read as that provider (request 9).
            // For a connection DNS Guardian does not manage it says what kind it is.
            string destinationCaption = decidingRow.DestinationKind switch
            {
                HomeDestinationKind.VpnOrVirtualAdapter => HomeEvidenceRow.VpnOrVirtualNetworkHeading,
                HomeDestinationKind.OtherConnection => "Another connection",
                _ => decidingRow.ProviderLabel,
            };
            return new HomeLine(
                decidingRow.LineKind,
                decidingRow.DestinationKind,
                destinationCaption,
                $"{destinationCaption}: {decidingRow.AddressLine}",
                decidingRow.SpokenSentence);
        }
    }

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

    /// <summary>
    /// The last sentence of the reason beside <c>Secure my DNS</c> on Home, the same whatever comes before it:
    /// Windows shows its approval prompt before anything changes, and the previous
    /// settings are saved, so the change can be undone with Restore previous settings.
    /// </summary>
    public const string UseQuad9SecondLine = "Windows asks you first, and you can undo it.";

    internal const string WhatUseQuad9UsuallyDoes = "Sets encrypted DNS from Quad9, a non-profit.";

    // One name for it everywhere: "VPN or virtual network" (owner, 2026-12-10). A
    // connection of another kind that DNS Guardian leaves alone is "another connection".
    private const string VpnAlsoHasItsOwnDns =
        "A VPN or virtual network also uses its own DNS. Setting Quad9 does not change that.";

    private const string AnotherConnectionAlsoHasItsOwnDns =
        "Another connection also uses its own DNS. Setting Quad9 does not change that.";

    private const string VpnAndAnotherConnectionAlsoHaveTheirOwnDns =
        "A VPN or virtual network and another connection also use their own DNS. Setting Quad9 does not change that.";

    private const string NotManagedSentence = "Not managed by DNS Guardian.";

    private const string NoEncryptionSetInWindows = "no encryption set in Windows";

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
        bool isEncryptionTurnedOffByPolicy = HasFinding(evaluation, ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps);

        List<HomeEvidenceRow> evidenceRows = connections
            .Select(connection => DescribeConnection(connection, evaluation, isOrganizationLikely, isEncryptionTurnedOffByPolicy))
            .ToList();
        evidenceRows = evidenceRows
            .Zip(connections, (row, connection) => WithConnectionFacts(row, connection, HomeConnectionGroup.WifiAndEthernet))
            .ToList();
        evidenceRows.AddRange(DescribeUnmanagedAdapters(observation, evaluation));

        // Within each group the connection Windows prefers comes first, then those with
        // Internet access; otherwise the order Windows listed them in.
        evidenceRows = evidenceRows
            .Select((row, index) => (row, index))
            .OrderBy(entry => entry.row.Group)
            // Among VPNs and virtual networks: the one whose answers Windows uses, then
            // those that only use their own DNS, then those asked for some names.
            .ThenBy(entry => entry.row.IsVpnAskedFirst ? 0
                : entry.row.LookupsTag == HomeEvidenceRow.AskedForSomeNamesTag ? 2
                : 1)
            .ThenByDescending(entry => IsPreferredByWindows(entry.row, observation))
            .ThenByDescending(entry => entry.row.InternetAccess == AdapterInternetAccess.InternetAccess)
            .ThenBy(entry => entry.index)
            .Select(entry => entry.row)
            .ToList();
        evidenceRows = NumberByInterfaceMetric(evidenceRows, observation.RuleForEveryNameNotThroughAVpn is not null);

        HomeSummary summary = evaluation.State switch
        {
            DnsProtectionState.DnsSecured => DescribeSecured(evaluation, evidenceRows),
            DnsProtectionState.DnsPartlySecured => DescribePartlySecured(evaluation, connections, evidenceRows),
            DnsProtectionState.DnsNotSecured => DescribeNotSecured(evaluation, connections, evidenceRows, isOrganizationLikely, isEncryptionTurnedOffByPolicy),
            _ => DescribeNoInternet(evaluation, connections, evidenceRows),
        };

        summary = summary with { WhySentence = ScopeToOwnConnections(summary.WhySentence, summary), IsOrganizationLikely = isOrganizationLikely };

        // DNS via VPN is not a verdict. Everything above was worked out for the
        // person's own connections and stays: what Home offers, and each card's mark.
        // Only the name at the top and the two sentences give way.
        if (evaluation.StateAtTheTop == DnsProtectionState.DnsViaVpn)
        {
            summary = summary with
            {
                StateTitle = DnsProtectionDescriber.DescribeState(DnsProtectionState.DnsViaVpn),
                NameOfVpnAskedFirst = evaluation.NameOfVpnAskedFirst,
                WhySentence = HomeSummary.ViaVpnDetailsSentence,
            };
        }

        // Name-resolution rules that lead to no VPN. The rule for every name has its
        // card whatever the state; the others are listed on Details only.
        NameResolutionRule? ruleForEveryName = observation.RuleForEveryNameNotThroughAVpn;
        summary = summary with
        {
            RuleForEveryNameCard = ruleForEveryName is null ? null : DescribeRule(ruleForEveryName),
            OtherNameResolutionRules = observation.RulesForSomeNamesNotThroughAVpn.Select(DescribeRule).ToList(),
            WhereTheRuleForEveryNameSends = ruleForEveryName?.DescribeWhereItSendsLookups(),
        };

        // DNS via Rule is not a verdict either, and gives way in the same manner.
        if (evaluation.StateAtTheTop == DnsProtectionState.DnsViaRule)
        {
            summary = summary with
            {
                StateTitle = DnsProtectionDescriber.DescribeState(DnsProtectionState.DnsViaRule),
                WhySentence = $"{summary.ViaRuleSentence} {HomeSummary.ViaRuleDetailsAddition}",
            };
        }

        return summary;
    }

    /// <summary>
    /// Describes one name-resolution rule. Where Windows keeps it is said; who made it
    /// is not known and is never guessed (AGENTS.md, attribution rule).
    /// </summary>
    private static HomeRuleCard DescribeRule(NameResolutionRule rule)
    {
        // A rule under Windows' own label says so, and what that is worth: the name is
        // what is seen, who made the rule is not (owner, 2026-12-11).
        string whereItIsSet = NameResolutionRule.DescribeWhereItIsSet(rule.IsSetByPolicy, rule.IsWindowsOwnByItsName);
        string servers = JoinWithAnd(rule.DnsServers.Select(serverAddress => serverAddress.ToString()).ToList());
        List<string> names = rule.Names.Select(name => name.TrimStart('.')).Where(name => name.Length > 0).ToList();

        string title;
        string namesFact;
        string description;
        if (rule.AppliesToEveryName)
        {
            title = HomeRuleCard.RuleForEveryNameTitle;
            namesFact = "Every name";
            description = $"Sends every lookup to {rule.DescribeWhereItSendsLookups()}. {whereItIsSet}. {NotManagedSentence}";
        }
        else
        {
            const int MostNamesShown = 5;
            title = names.Count == 1 ? "Rule for 1 name" : $"Rule for {names.Count} names";
            namesFact = names.Count <= MostNamesShown
                ? JoinWithAnd(names)
                : $"{string.Join(", ", names.Take(MostNamesShown))} and {names.Count - MostNamesShown} more";
            description = $"Sends lookups of {namesFact} to {rule.DescribeWhereItSendsLookups()}. {whereItIsSet}. {NotManagedSentence}";
        }

        List<HomeConnectionFact> facts =
        [
            new("Names", namesFact),
            new("DNS servers", servers),
            new("Set", rule.IsSetByPolicy ? "By policy" : "On this PC"),
            new("Set by", "Not identified"),
        ];
        if (rule.IsWindowsOwnByItsName)
        {
            facts.Add(new("Name", $"Starts with {NameResolutionRule.WindowsOwnRuleLabel}, as rules Windows makes for its own use do"));
        }

        return new HomeRuleCard(
            title,
            description,
            facts,
            $"{title}. {description}");
    }

    private const string EveryServerIsEncrypted = "Every DNS server in use is set up for encrypted lookups, with no unencrypted fallback.";

    private const string LookupsMayFallBack = "Lookups are set up to be encrypted, but Windows may fall back to unencrypted DNS.";

    /// <summary>
    /// The sentence Details opens with speaks of every DNS server and of all lookups.
    /// With a VPN or virtual network below it for which Windows holds no required
    /// encryption, that would be untrue: the sentence then names the connections it is
    /// about, in the words of their heading.
    /// </summary>
    private static string ScopeToOwnConnections(string whySentence, HomeSummary summary)
    {
        bool isAVpnCardNotSetToRequireEncryption = summary.EvidenceRows.Any(row =>
            row.Group == HomeConnectionGroup.VpnOrVirtualNetwork && row.LineKind != EvidenceLineKind.EncryptionRequired);
        if (!isAVpnCardNotSetToRequireEncryption)
        {
            return whySentence;
        }

        string heading = summary.DescribeGroupHeading(HomeConnectionGroup.WifiAndEthernet);
        string connections = heading == HomeEvidenceRow.YourConnectionsHeading ? "your own connections" : $"your {heading} connections";
        return whySentence switch
        {
            EveryServerIsEncrypted => $"Every DNS server on {connections} is set up for encrypted lookups, with no unencrypted fallback.",
            LookupsMayFallBack => $"Lookups on {connections} are set up to be encrypted, but Windows may fall back to unencrypted DNS.",
            _ => whySentence,
        };
    }

    private static HomeSummary DescribeSecured(DnsProtectionEvaluation evaluation, List<HomeEvidenceRow> evidenceRows)
    {
        return new HomeSummary(
            evaluation.State,
            DnsProtectionDescriber.DescribeState(evaluation.State),
            $"by {DnsProtectionDescriber.DescribeProviders(evaluation)}",
            EveryServerIsEncrypted,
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
        string stateTitle = DnsProtectionDescriber.DescribeState(evaluation.State);

        // Fallback only on an adapter DNS Guardian does not manage: setting Quad9 on Wi-Fi
        // or Ethernet would leave the state as it is, so it is not offered here.
        if (!HasFinding(evaluation, ProtectionFindingKind.PlaintextFallbackAllowed))
        {
            ProtectionFinding? findingOnAnotherConnection = FindFirst(evaluation, ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback);
            return new HomeSummary(
                evaluation.State,
                stateTitle,
                "Another connection may fall back to unencrypted DNS",
                findingOnAnotherConnection is null
                    ? LookupsMayFallBack
                    : DnsProtectionDescriber.DescribeFinding(findingOnAnotherConnection),
                evidenceRows,
                OffersUseQuad9: false,
                UseQuad9Note: string.Empty,
                OffersUseAutomaticDns: false,
                SecondaryLine: string.Empty,
                LinksToDetails: true);
        }

        List<string> otherProviders = evaluation.ProviderNames.Where(providerName => !IsSetByDnsGuardian(providerName)).ToList();
        string? connectionWithFallback = evidenceRows
            .FirstOrDefault(row => row.LineKind == EvidenceLineKind.FallbackAllowed)?.ConnectionName
            ?? connections.FirstOrDefault()?.Configuration.AdapterDisplayName;

        string useQuad9Note;
        if (otherProviders.Count > 0)
        {
            useQuad9Note = $"Replaces {JoinWithAnd(otherProviders)} with Quad9, with encryption required.";
        }
        else if (evaluation.ProviderNames.Count == 0)
        {
            useQuad9Note = "Replaces it with Quad9, with encryption required.";
        }
        else
        {
            useQuad9Note = "Sets Quad9 again with encryption required, which turns the unencrypted fallback off.";
        }

        return new HomeSummary(
            evaluation.State,
            stateTitle,
            $"by {DnsProtectionDescriber.DescribeProviders(evaluation)}",
            LookupsMayFallBack,
            evidenceRows,
            OffersUseQuad9: true,
            UseQuad9Note: useQuad9Note,
            OffersUseAutomaticDns: false,
            SecondaryLine: otherProviders.Count > 0 && connectionWithFallback is not null
                ? $"To keep {JoinWithAnd(otherProviders)}, turn off fallback in Windows Settings: Network & internet, {connectionWithFallback}, DNS server assignment."
                : string.Empty);
    }

    /// <remarks>
    /// The cause that leads, in this order (owner decision, 2026-12-07): a Windows policy
    /// that turns encryption off; a problem on the user's own Wi-Fi or Ethernet; a VPN or
    /// virtual adapter; another connection; then what could not be confirmed.
    /// <c>Secure my DNS</c> is offered only when it would change the state: when the cause is
    /// on the user's own connection and no policy overrides the setting.
    /// </remarks>
    private static HomeSummary DescribeNotSecured(
        DnsProtectionEvaluation evaluation,
        List<ObservedNetworkAdapter> connections,
        List<HomeEvidenceRow> evidenceRows,
        bool isOrganizationLikely,
        bool isEncryptionTurnedOffByPolicy)
    {
        string stateTitle = DnsProtectionDescriber.DescribeState(evaluation.State);

        if (isEncryptionTurnedOffByPolicy)
        {
            return DescribeCauseUseQuad9WouldNotFix(
                evaluation,
                evidenceRows,
                "A Windows policy turns DNS encryption off",
                FindFirst(evaluation, ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps));
        }

        bool doesAVpnUseItsOwnDns = evidenceRows.Any(row => row.Group == HomeConnectionGroup.VpnOrVirtualNetwork);
        bool doesAnotherConnectionUseItsOwnDns = HasFinding(evaluation, ProtectionFindingKind.OtherConnectionUsesUnencryptedDns);

        HashSet<string> namesOfOwnConnections = connections
            .Select(connection => connection.Configuration.AdapterDisplayName)
            .ToHashSet(StringComparer.Ordinal);
        List<IPAddress> unencryptedServers = connections
            .SelectMany(GetDnsServersIpv4First)
            .Where(server => server.EncryptionConfiguration == DnsServerEncryptionConfiguration.NotConfigured)
            .Select(server => server.ServerAddress)
            .Distinct()
            .ToList();

        // A problem on the user's own connection that is not an unencrypted server: its
        // settings were not reported, or its encryption could not be confirmed.
        ProtectionFinding? findingOnOwnConnectionThatCouldNotBeConfirmed = evaluation.Findings.FirstOrDefault(finding =>
            finding.Kind is ProtectionFindingKind.NoDnsServersFound
                or ProtectionFindingKind.DnsSettingsUnreadable
                or ProtectionFindingKind.EncryptionCouldNotBeConfirmed
            && finding.AdapterDisplayName is not null
            && namesOfOwnConnections.Contains(finding.AdapterDisplayName));

        if (unencryptedServers.Count == 0 && findingOnOwnConnectionThatCouldNotBeConfirmed is null)
        {
            ProtectionFinding? otherConnectionFinding = FindFirst(evaluation, ProtectionFindingKind.OtherConnectionUsesUnencryptedDns);
            if (otherConnectionFinding is not null)
            {
                return DescribeCauseUseQuad9WouldNotFix(evaluation, evidenceRows, "Another connection uses its own DNS", otherConnectionFinding);
            }

            ProtectionFinding? noConnectionFinding = FindFirst(evaluation, ProtectionFindingKind.NoConnectionToEvaluate);
            return noConnectionFinding is not null
                ? DescribeCauseUseQuad9WouldNotFix(evaluation, evidenceRows, "No Wi-Fi or Ethernet connection was found to check", noConnectionFinding)
                : DescribeCauseUseQuad9WouldNotFix(
                    evaluation,
                    evidenceRows,
                    "DNS Guardian could not confirm how lookups are set up",
                    evaluation.Findings.Count > 0 ? evaluation.Findings[0] : null);
        }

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
        List<string> secondarySentences = [];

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
                whySentence = "Your router usually passes lookups to your Internet provider without encryption. This is how most home networks are set up.";
            }

            whatUseQuad9Does = WhatUseQuad9UsuallyDoes;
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
                : WhatUseQuad9UsuallyDoes;
            if (otherProviders.Count > 0 && firstConnection is not null)
            {
                secondarySentences.Add($"To keep {JoinWithAnd(otherProviders)}, turn on encryption in Windows Settings: Network & internet, {firstConnection}, DNS server assignment.");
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
            providerLine = "DNS Guardian could not confirm how lookups are set up";
            whySentence = DnsProtectionDescriber.DescribeFinding(findingOnOwnConnectionThatCouldNotBeConfirmed!);
            whatUseQuad9Does = WhatUseQuad9UsuallyDoes;
        }

        if (doesAVpnUseItsOwnDns || doesAnotherConnectionUseItsOwnDns)
        {
            secondarySentences.Add(
                doesAVpnUseItsOwnDns && doesAnotherConnectionUseItsOwnDns ? VpnAndAnotherConnectionAlsoHaveTheirOwnDns
                : doesAVpnUseItsOwnDns ? VpnAlsoHasItsOwnDns
                : AnotherConnectionAlsoHasItsOwnDns);
        }

        return new HomeSummary(
            evaluation.State,
            stateTitle,
            providerLine,
            whySentence,
            evidenceRows,
            OffersUseQuad9: true,
            UseQuad9Note: whatUseQuad9Does,
            OffersUseAutomaticDns: false,
            SecondaryLine: string.Join(" ", secondarySentences));
    }

    private static HomeSummary DescribeCauseUseQuad9WouldNotFix(
        DnsProtectionEvaluation evaluation,
        List<HomeEvidenceRow> evidenceRows,
        string providerLine,
        ProtectionFinding? finding)
    {
        return new HomeSummary(
            evaluation.State,
            DnsProtectionDescriber.DescribeState(evaluation.State),
            providerLine,
            finding is null
                ? "Some DNS lookups are not set up to be encrypted, or that could not be confirmed."
                : DnsProtectionDescriber.DescribeFinding(finding),
            evidenceRows,
            OffersUseQuad9: false,
            UseQuad9Note: string.Empty,
            OffersUseAutomaticDns: false,
            SecondaryLine: string.Empty,
            LinksToDetails: true);
    }

    /// <summary>
    /// The sentence under <c>No Internet</c>, without its full stop. A status, not a
    /// fault: it says what DNS Guardian is doing, which is waiting, and that it goes on
    /// by itself (owner, 2026-12-14). It read "DNS cannot be checked without a
    /// connection" before. True of the app: a change of the network that Windows
    /// reports makes it read Windows again, and it judges DNS again once Windows
    /// reports normal Internet access.
    /// </summary>
    public const string WaitsForInternetAccess = "DNS Guardian waits for Internet access, then checks again by itself";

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
            WaitsForInternetAccess,
            isLimited
                ? "Windows does not report normal Internet access. This network may require you to sign in."
                : DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(ProtectionFindingKind.WindowsReportsNoInternet)),
            evidenceRows,
            OffersUseQuad9: false,
            UseQuad9Note: string.Empty,
            OffersUseAutomaticDns: areDnsServersSetByHand,
            SecondaryLine: areDnsServersSetByHand
                ? "If the sign-in page will not open, Use Windows Defaults takes DNS servers from this network. Windows asks for your approval first."
                : string.Empty);
    }

    private static HomeEvidenceRow DescribeConnection(
        ObservedNetworkAdapter connection,
        DnsProtectionEvaluation evaluation,
        bool isOrganizationLikely,
        bool isEncryptionTurnedOffByPolicy)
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
                EvidenceLineKind.NotReached,
                HomeDestinationKind.NotReached);
        }

        if (servers.Count == 0)
        {
            return CreateRow(connectionName, "Not confirmed", $"{connectionName}, settings not reported", "No DNS server reported", EvidenceLineKind.NotConfirmed, HomeDestinationKind.Unknown);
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

        // A policy that turns DNS over HTTPS off overrides every encryption setting, so no
        // row may claim encryption. Servers with no setting are simply not encrypted.
        if (isEncryptionTurnedOffByPolicy)
        {
            bool isAnyEncryptionSet = serverKinds.Any(serverKind => serverKind.Kind != EvidenceLineKind.NotEncrypted);
            return CreateRow(
                connectionName,
                DescribeProviderLabel(servers, evaluation, isOrganizationLikely),
                isAnyEncryptionSet ? $"{connectionName}, encryption set, turned off by a Windows policy" : $"{connectionName}, not encrypted",
                addresses,
                EvidenceLineKind.NotEncrypted,
                DescribeDestinationKind(servers, evaluation));
        }

        // When the servers differ, the sentence names each, so the weakest is not hidden.
        string settingSentence = allServersAlike
            ? $"{connectionName}, {DescribeSetting(weakestKind)}"
            : $"{connectionName}: " + string.Join("; ", serverKinds.Select(serverKind => $"{serverKind.Server.ServerAddress} {DescribeSetting(serverKind.Kind)}"));

        return CreateRow(connectionName, DescribeProviderLabel(servers, evaluation, isOrganizationLikely), settingSentence, addresses, weakestKind, DescribeDestinationKind(servers, evaluation));
    }

    /// <summary>
    /// A named provider only when every server is one: with a mix, the server that is not
    /// a provider's decides, as the weakest setting decides the line.
    /// </summary>
    private static HomeDestinationKind DescribeDestinationKind(List<ObservedDnsServer> servers, DnsProtectionEvaluation evaluation)
    {
        List<IPAddress> serversWithoutProvider = servers
            .Select(server => server.ServerAddress)
            .Where(serverAddress => FindProviderName(serverAddress, evaluation) is null)
            .ToList();

        if (serversWithoutProvider.Count == 0)
        {
            return HomeDestinationKind.DnsProvider;
        }

        return serversWithoutProvider.Any(DnsExplainer.IsLocalNetworkAddress) ? HomeDestinationKind.LocalNetwork : HomeDestinationKind.Unknown;
    }

    /// <summary>
    /// The right-hand end of the line: providers by name, then what the other servers are.
    /// Only the first part starts with a capital, as in "Quad9 and your router".
    /// </summary>
    private static string DescribeProviderLabel(List<ObservedDnsServer> servers, DnsProtectionEvaluation evaluation, bool isOrganizationLikely)
    {
        List<string> labels = FindProviderNames(servers, evaluation);
        List<IPAddress> serversWithoutProvider = servers
            .Select(server => server.ServerAddress)
            .Where(serverAddress => FindProviderName(serverAddress, evaluation) is null)
            .ToList();

        if (serversWithoutProvider.Any(DnsExplainer.IsLocalNetworkAddress))
        {
            string localLabel = isOrganizationLikely ? "a server on your network" : "your router";
            labels.Add(labels.Count == 0 ? char.ToUpperInvariant(localLabel[0]) + localLabel[1..] : localLabel);
        }

        if (serversWithoutProvider.Any(serverAddress => !DnsExplainer.IsLocalNetworkAddress(serverAddress)))
        {
            labels.Add(labels.Count == 0 ? "Not recognized" : "a server that is not recognized");
        }

        return JoinWithAnd(labels);
    }

    /// <summary>
    /// One row for each connected adapter with DNS servers that DNS Guardian does not
    /// manage, because lookups can go there too. A VPN or virtual network stands in the
    /// second group and does not decide the state; any other, such as a tethered phone,
    /// stands in the first, since it does.
    /// </summary>
    private static List<HomeEvidenceRow> DescribeUnmanagedAdapters(DnsObservation observation, DnsProtectionEvaluation evaluation)
    {
        List<HomeEvidenceRow> rows = [];
        foreach (ObservedNetworkAdapter adapter in observation.VpnOrVirtualNetworksWithACard)
        {
            HomeEvidenceRow row = DnsObservation.HasConfiguredDnsServer(adapter)
                ? DescribeUnmanagedAdapter(adapter, evaluation.VpnOrVirtualAdapterFindings, evaluation, HomeConnectionGroup.VpnOrVirtualNetwork)
                : DescribeVpnThatOnlyRulesPointTo(adapter, observation);
            rows.Add(WithLookups(row, adapter, observation));
        }

        foreach (ObservedNetworkAdapter adapter in observation.OtherActiveAdaptersWithDns)
        {
            rows.Add(DescribeUnmanagedAdapter(adapter, evaluation.Findings, evaluation, HomeConnectionGroup.WifiAndEthernet));
        }

        return rows;
    }

    private static HomeEvidenceRow DescribeUnmanagedAdapter(
        ObservedNetworkAdapter adapter,
        IReadOnlyList<ProtectionFinding> findingsAboutSuchAdapters,
        DnsProtectionEvaluation evaluation,
        HomeConnectionGroup group)
    {
        string adapterName = adapter.Configuration.AdapterDisplayName;
        bool isVpnOrVirtualNetwork = group == HomeConnectionGroup.VpnOrVirtualNetwork;

        // The evaluator raises at most one finding for such an adapter, and none when
        // every server requires encryption.
        ProtectionFinding? finding = findingsAboutSuchAdapters.FirstOrDefault(candidate => candidate.AdapterDisplayName == adapterName);
        EvidenceLineKind lineKind = finding?.Kind switch
        {
            null => EvidenceLineKind.EncryptionRequired,
            ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback => EvidenceLineKind.FallbackAllowed,
            ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns or ProtectionFindingKind.OtherConnectionUsesUnencryptedDns => EvidenceLineKind.NotEncrypted,
            _ => EvidenceLineKind.NotConfirmed,
        };

        // For a VPN or virtual network "not encrypted" would say more than is known:
        // the tunnel may encrypt those lookups itself. What is known is that Windows
        // holds no encryption setting for them (owner, 2026-12-10).
        string setting = isVpnOrVirtualNetwork && lineKind == EvidenceLineKind.NotEncrypted
            ? NoEncryptionSetInWindows
            : DescribeSetting(lineKind);

        List<ObservedDnsServer> servers = GetDnsServersIpv4First(adapter).ToList();

        // A provider DNS Guardian recognizes is named, as on any other row. Anything
        // else on such an adapter is chosen by whoever provides the connection, and a
        // private address there is not the person's router.
        List<string> providerNames = FindProviderNames(servers, evaluation);
        string providerLabel = providerNames.Count > 0 ? JoinWithAnd(providerNames) : "Its own DNS";
        string addressLine = servers.Count == 0
            ? "No DNS server reported"
            : JoinWithAnd(servers.Select(server => server.ServerAddress.ToString()).ToList());

        string source = isVpnOrVirtualNetwork ? AdapterSourceDescriber.Describe(adapter.Configuration) : string.Empty;
        string whoAnswers = providerNames.Count > 0 ? JoinWithAnd(providerNames) : "its own DNS";

        // Spoken with the adapter first, introduced by its kind: "This PC to its own
        // DNS" would sound like the PC's own DNS, and a tunnel can be named like a provider.
        string spokenSentence = isVpnOrVirtualNetwork
            ? $"The VPN or virtual network \"{adapterName}\", from {source}, uses {whoAnswers}, {setting}. {HomeEvidenceRow.VpnNoteOnHome} {addressLine}."
            : $"The connection \"{adapterName}\" uses {whoAnswers}, {setting}. {NotManagedSentence} {addressLine}.";

        HomeEvidenceRow row = new(
            adapterName,
            providerLabel,
            isVpnOrVirtualNetwork ? $"{adapterName}, {setting}" : $"{adapterName}, {setting}. {NotManagedSentence}",
            addressLine,
            lineKind,
            spokenSentence,
            isVpnOrVirtualNetwork ? HomeDestinationKind.VpnOrVirtualAdapter : HomeDestinationKind.OtherConnection)
        {
            Source = source,
            IsTunnelThatAlwaysEncrypts = isVpnOrVirtualNetwork && adapter.Configuration.IsMadeByWireGuardDriver,
        };

        return WithConnectionFacts(row, adapter, group);
    }

    /// <summary>
    /// The row of a VPN or virtual network that has no DNS servers of its own and is
    /// there because name-resolution rules send names to servers reached through it.
    /// </summary>
    private static HomeEvidenceRow DescribeVpnThatOnlyRulesPointTo(ObservedNetworkAdapter adapter, DnsObservation observation)
    {
        string adapterName = adapter.Configuration.AdapterDisplayName;
        string source = AdapterSourceDescriber.Describe(adapter.Configuration);
        List<IPAddress> ruleServerAddresses = observation.NameResolutionRules
            .Where(rule => rule.AdapterIdThatReachesItsServers == adapter.Configuration.AdapterId)
            .SelectMany(rule => rule.DnsServers)
            .Distinct()
            .ToList();
        List<string> ruleServers = ruleServerAddresses.Select(serverAddress => serverAddress.ToString()).ToList();
        string addressLine = JoinWithAnd(ruleServers);

        // Windows holds no encryption setting DNS Guardian reads for a rule's servers,
        // so nothing is said about encryption, and the mark judges nothing.
        HomeEvidenceRow row = new(
            adapterName,
            "Its own DNS",
            $"{adapterName}, asked by name-resolution rules",
            addressLine,
            EvidenceLineKind.NotConfirmed,
            $"The VPN or virtual network \"{adapterName}\", from {source}, is asked for some names by name-resolution rules. {NotManagedSentence}",
            HomeDestinationKind.VpnOrVirtualAdapter)
        {
            Source = source,
            HasItsOwnDnsServers = false,
        };

        HomeEvidenceRow rowWithFacts = WithConnectionFacts(row, adapter, HomeConnectionGroup.VpnOrVirtualNetwork);
        return rowWithFacts with
        {
            // Its DNS servers are the rules', and there is no encryption setting to report.
            Facts = rowWithFacts.Facts
                .Where(fact => fact.Label != "Encryption")
                .SelectMany(fact => fact.Label == DnsServersLabel ? DescribeDnsServersByKind(
                    ruleServerAddresses.Where(server => server.AddressFamily == AddressFamily.InterNetwork),
                    ruleServerAddresses.Where(server => server.AddressFamily == AddressFamily.InterNetworkV6),
                    NamedByTheRules,
                    NamedByTheRules) : [fact])
                .ToList(),
        };
    }

    /// <summary>
    /// Adds to a VPN or virtual network's row whether Windows prefers it, a rule sends
    /// it every name, or rules send it some names: the tag, the names, and the row
    /// "Lookups" for Details with the evidence.
    /// </summary>
    private static HomeEvidenceRow WithLookups(HomeEvidenceRow row, ObservedNetworkAdapter adapter, DnsObservation observation)
    {
        Guid adapterId = adapter.Configuration.AdapterId;
        IReadOnlyList<string> names = observation.GetNamesAskedThrough(adapter);
        bool isAskedFirst = observation.VpnOrVirtualNetworkAskedFirst?.Configuration.AdapterId == adapterId;

        string? lookupsFact = null;
        string tag = string.Empty;
        if (isAskedFirst)
        {
            bool isByRule = observation.NameResolutionRules.Any(rule =>
                rule.AppliesToEveryName && rule.DnsServers.Count > 0 && rule.AdapterIdThatReachesItsServers == adapterId);
            tag = isByRule ? HomeEvidenceRow.AskedForEveryNameTag : HomeEvidenceRow.PreferredTag;
            lookupsFact = isByRule
                ? "Asked for every name: a name-resolution rule sends every name to DNS servers reached through this connection."
                : DescribePreferenceByMetric(adapter, observation);
        }
        else if (names.Count > 0)
        {
            tag = HomeEvidenceRow.AskedForSomeNamesTag;
            lookupsFact = names.Count == 1
                ? "Asked for 1 name, by a name-resolution rule on this PC."
                : $"Asked for {names.Count} names, by name-resolution rules on this PC.";
        }

        if (lookupsFact is null)
        {
            return row;
        }

        return row with
        {
            LookupsTag = tag,
            NamesAskedFor = names,
            Facts = [.. row.Facts, new HomeConnectionFact("Lookups", lookupsFact)],
            SpokenSentence = $"{row.SpokenSentence.TrimEnd('.')}. {tag}.",
        };
    }

    /// <summary>
    /// The evidence for "preferred" by interface metric: this connection's metric and
    /// the next lowest among the other connections that have DNS servers. Windows was
    /// measured to use the answer of the connection with the lower metric even when it
    /// came later, and another connection's only when the preferred one said the name
    /// does not exist or did not answer.
    /// </summary>
    private static string DescribePreferenceByMetric(ObservedNetworkAdapter adapter, DnsObservation observation)
    {
        uint? ownMetric = FindMetric(adapter);
        var nextPreferred = observation.Adapters
            .Where(other => other.Configuration.AdapterId != adapter.Configuration.AdapterId
                && other.Configuration.IsOperational
                && other.Assessment.Category != AdapterCategory.Loopback
                && DnsObservation.HasConfiguredDnsServer(other))
            .Select(other => (Name: other.Configuration.AdapterDisplayName, Metric: FindMetric(other)))
            .Where(other => other.Metric is not null)
            .OrderBy(other => other.Metric)
            .FirstOrDefault();

        return ownMetric is not null && nextPreferred.Name is not null
            ? $"Preferred: Windows uses this connection's answer if it has one. Its interface metric is {ownMetric}, against {nextPreferred.Metric} for {nextPreferred.Name}; Windows prefers the lowest."
            : "Preferred: Windows uses this connection's answer if it has one, by its interface metric.";
    }

    /// <summary>
    /// Numbers the connections that have DNS servers 1, 2, 3 by interface metric, the
    /// lowest first, and gives each one's Details card a Preference row. Windows was
    /// measured to use the answer of the connection with the lower metric (owner,
    /// 2026-12-27), so the number says whose answer counts and Home shows no metric.
    /// </summary>
    /// <remarks>
    /// Numbering stops at the first metric that two connections share: Windows still
    /// chose one of them, but the measurement did not find its rule, so neither is
    /// numbered and nothing behind them is. No connection is numbered when any metric
    /// is unknown, or when only one connection has DNS servers. A name-resolution rule
    /// for every name overrules the metrics: a rule that points elsewhere numbers
    /// nothing, and a VPN such a rule points to is 1 with the rows beside it unnumbered,
    /// as Windows was measured to send such names to the rule's servers alone.
    /// </remarks>
    private static List<HomeEvidenceRow> NumberByInterfaceMetric(List<HomeEvidenceRow> rows, bool isThereARuleForEveryNameNotThroughAVpn)
    {
        // A VPN asked only for some names carries no ordinary lookups: no place.
        List<HomeEvidenceRow> candidates = rows
            .Where(row => row.HasItsOwnDnsServers
                && row.LookupsTag != HomeEvidenceRow.AskedForSomeNamesTag
                && (row.Ipv4DnsServers.Count > 0 || row.Ipv6DnsServers.Count > 0))
            .ToList();
        bool isEveryMetricKnown = candidates.All(row => row.InterfaceMetric is not null);

        Dictionary<HomeEvidenceRow, int> places = new(ReferenceEqualityComparer.Instance);
        HomeEvidenceRow? vpnByRule = rows.FirstOrDefault(row => row.LookupsTag == HomeEvidenceRow.AskedForEveryNameTag);
        if (vpnByRule is not null)
        {
            places[vpnByRule] = 1;
        }
        else if (!isThereARuleForEveryNameNotThroughAVpn && isEveryMetricKnown && candidates.Count > 1)
        {
            int place = 1;
            foreach (IGrouping<uint, HomeEvidenceRow> sameMetric in candidates.GroupBy(row => row.InterfaceMetric!.Value).OrderBy(group => group.Key))
            {
                if (sameMetric.Count() > 1)
                {
                    break;
                }

                places[sameMetric.Single()] = place++;
            }
        }

        return rows.Select(row =>
        {
            if (!candidates.Any(candidate => ReferenceEquals(candidate, row)) && !ReferenceEquals(row, vpnByRule))
            {
                return row;
            }

            HomeEvidenceRow numbered = row with { PreferencePlace = places.TryGetValue(row, out int rowPlace) ? rowPlace : null };
            string? preference = DescribePreference(numbered, row, candidates, places, isThereARuleForEveryNameNotThroughAVpn || vpnByRule is not null);
            if (preference is null)
            {
                return numbered;
            }

            List<HomeConnectionFact> facts = [.. numbered.Facts];
            int afterInternet = facts.FindIndex(fact => fact.Label == "Internet") + 1;
            facts.Insert(afterInternet, new HomeConnectionFact(PreferenceLabel, preference));
            return numbered with
            {
                Facts = facts,
                SpokenSentence = $"{numbered.SpokenSentence.TrimEnd()} {PreferenceLabel}: {preference}",
            };
        }).ToList();
    }

    /// <summary>The label of the row on Details that says where Windows ranks a connection.</summary>
    public const string PreferenceLabel = "Preference";

    private static string? DescribePreference(
        HomeEvidenceRow row,
        HomeEvidenceRow keyInPlaces,
        List<HomeEvidenceRow> candidates,
        Dictionary<HomeEvidenceRow, int> places,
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

        if (candidates.Count < 2)
        {
            return $"Interface metric {metric}. No other connection has DNS servers.";
        }

        if (row.PreferencePlace is int place)
        {
            HomeEvidenceRow? before = candidates.FirstOrDefault(other => places.TryGetValue(other, out int otherPlace) && otherPlace == place - 1);
            return before is null
                ? $"{DescribePlace(place)}. Interface metric {metric}, the lowest. Windows prefers the lowest."
                : $"{DescribePlace(place)}. Interface metric {metric}, after {before.ConnectionName}'s {before.InterfaceMetric}. Windows prefers the lowest.";
        }

        List<string> sharing = candidates
            .Where(other => !ReferenceEquals(other, keyInPlaces) && other.InterfaceMetric == metric)
            .Select(other => other.ConnectionName + "'s")
            .ToList();
        return sharing.Count > 0
            ? $"Not numbered. Interface metric {metric}, the same as {JoinWithAnd(sharing)}. DNS Guardian cannot say which Windows prefers."
            : $"Not numbered. Interface metric {metric}. A connection above it shares a metric, so the order from there is not known.";
    }

    private static string DescribePlace(int place)
    {
        int lastTwoDigits = place % 100;
        string suffix = lastTwoDigits is >= 11 and <= 13 ? "th" : (place % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{place}{suffix}";
    }

    private static uint? FindMetric(ObservedNetworkAdapter adapter)
    {
        bool hasIpv4Servers = adapter.GetDnsServers(AddressFamily.InterNetwork).Any(server => !server.IsWindowsPlaceholderAddress);
        bool hasIpv6Servers = adapter.GetDnsServers(AddressFamily.InterNetworkV6).Any(server => !server.IsWindowsPlaceholderAddress);
        uint? ipv4Metric = hasIpv4Servers ? adapter.Configuration.Ipv4InterfaceMetric : null;
        uint? ipv6Metric = hasIpv6Servers ? adapter.Configuration.Ipv6InterfaceMetric : null;
        return ipv4Metric is not null && ipv6Metric is not null ? Math.Min(ipv4Metric.Value, ipv6Metric.Value) : ipv4Metric ?? ipv6Metric;
    }

    /// <summary>
    /// Adds to a row what every connection's card carries: its group, its kind, whether
    /// Windows reports Internet access for it, and its facts for Details.
    /// </summary>
    private static HomeEvidenceRow WithConnectionFacts(HomeEvidenceRow row, ObservedNetworkAdapter adapter, HomeConnectionGroup group)
    {
        HomeEvidenceRow rowWithAccess = row with
        {
            Group = group,
            Category = adapter.Assessment.Category,
            InternetAccess = adapter.InternetAccess,
            IsSetForThisWifiNetworkOnly = IsSetForTheConnectedWifiNetworkOnly(adapter),
        };

        List<HomeConnectionFact> facts = [];
        bool isVpnOrVirtualNetwork = group == HomeConnectionGroup.VpnOrVirtualNetwork;
        if (isVpnOrVirtualNetwork)
        {
            facts.Add(new HomeConnectionFact("From", row.Source));

            // Often the source is the device's description and nothing more is known:
            // the same words are then not shown twice.
            string deviceDescription = adapter.Configuration.AdapterDescription;
            if (deviceDescription.Length > 0 && !string.Equals(deviceDescription, row.Source, StringComparison.Ordinal))
            {
                facts.Add(new HomeConnectionFact("Device", deviceDescription));
            }

            facts.Add(new HomeConnectionFact("Kind", DnsObservationDescriber.DescribeCategory(adapter)));
        }

        facts.Add(new HomeConnectionFact("Internet", rowWithAccess.InternetAccessText));
        List<HomeConnectionFact> serverFacts = DescribeDnsServersByKind(
            adapter.GetDnsServers(AddressFamily.InterNetwork).Where(server => !server.IsWindowsPlaceholderAddress).Select(server => server.ServerAddress),
            adapter.GetDnsServers(AddressFamily.InterNetworkV6).Where(server => !server.IsWindowsPlaceholderAddress).Select(server => server.ServerAddress),
            DescribeSourceWhenKnown(adapter.Configuration.Ipv4DnsServerSource),
            DescribeSourceWhenKnown(adapter.Configuration.Ipv6DnsServerSource));
        if (serverFacts.Count == 0)
        {
            // No server of either kind: said once, in the row's own words.
            serverFacts.Add(new HomeConnectionFact(DnsServersLabel, row.AddressLine));
        }

        facts.AddRange(serverFacts);

        // The default gateway, by kind as the DNS servers are, so that the address
        // Home's strip judges by is not only in a hover text (owner, 2026-12-13).
        List<HomeConnectionFact> gatewayFacts = DescribeDefaultGatewaysByKind(adapter.Configuration);
        facts.AddRange(gatewayFacts);
        facts.Add(new HomeConnectionFact("Encryption", row.SettingWithoutConnectionName.TrimEnd('.')));

        // Windows' own DDR setting is said only where it applies: the connection has a server
        // with no encryption setting of its own. It states a setting, never a result.
        bool hasUnencryptedServer = adapter.GetDnsServers(AddressFamily.InterNetwork).Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6))
            .Any(server => !server.IsWindowsPlaceholderAddress
                && server.EncryptionConfiguration == DnsServerEncryptionConfiguration.NotConfigured);

        // A screen reader hears the servers split the same way: the sentence's last
        // part, every address in one list, gives way to the rows' own words.
        string spokenSentence = row.SpokenSentence;
        string addressesAtTheEnd = $" {row.AddressLine}.";
        if (serverFacts.Count > 0 && serverFacts[0].Label != DnsServersLabel && spokenSentence.EndsWith(addressesAtTheEnd, StringComparison.Ordinal))
        {
            spokenSentence = spokenSentence[..^addressesAtTheEnd.Length] + " " + string.Join(" ", serverFacts.Select(fact => $"{fact.Label}: {fact.Value}"));
        }

        if (gatewayFacts.Count > 0)
        {
            spokenSentence = $"{spokenSentence.TrimEnd()} {string.Join(" ", gatewayFacts.Select(fact => $"{fact.Label}: {fact.Value}"))}";
        }

        return rowWithAccess with
        {
            Facts = facts,
            InterfaceMetric = FindMetric(adapter),
            DiscoveryOnForUnencryptedServers = hasUnencryptedServer && adapter.Configuration.DesignatedResolverDiscovery is { IsOn: true } discovery ? discovery : null,
            IsComputerWideDiscoveryOn = adapter.Configuration.IsComputerWideDesignatedResolverDiscoveryOn,
            FirstStop = isVpnOrVirtualNetwork ? HomeFirstStopKind.None : DescribeFirstStop(adapter),
            Ipv4DefaultGateways = adapter.Configuration.Ipv4DefaultGateways.Select(gateway => gateway.ToString()).ToList(),
            Ipv6DefaultGateways = adapter.Configuration.Ipv6DefaultGateways.Select(gateway => gateway.ToString()).ToList(),
            AdapterDescription = adapter.Configuration.AdapterDescription,
            Ipv4DnsServers = adapter.GetDnsServers(AddressFamily.InterNetwork).Where(server => !server.IsWindowsPlaceholderAddress).Select(server => server.ServerAddress.ToString()).ToList(),
            Ipv6DnsServers = adapter.GetDnsServers(AddressFamily.InterNetworkV6).Where(server => !server.IsWindowsPlaceholderAddress).Select(server => server.ServerAddress.ToString()).ToList(),
            HowIpv4DnsServersWereSet = DescribeSourceWhenKnown(adapter.Configuration.Ipv4DnsServerSource),
            HowIpv6DnsServersWereSet = DescribeSourceWhenKnown(adapter.Configuration.Ipv6DnsServerSource),
            Note = isVpnOrVirtualNetwork ? HomeEvidenceRow.VpnNoteOnDetails : string.Empty,
            // Not said for a VPN or virtual network, as on its card on Home.
            SpokenSentence = isVpnOrVirtualNetwork ? spokenSentence : $"{spokenSentence} {rowWithAccess.InternetAccessText}.",
        };
    }

    /// <summary>
    /// True for a Wi-Fi connection whose servers were set by hand for the connected network
    /// only, as <c>Use Quad9</c> does since decision 177. Other Wi-Fi networks then keep their
    /// own DNS, unless encrypted DNS was set on them too.
    /// </summary>
    private static bool IsSetForTheConnectedWifiNetworkOnly(ObservedNetworkAdapter adapter)
    {
        NetworkAdapterDnsConfiguration configuration = adapter.Configuration;
        bool isSetForEveryNetwork = configuration.Ipv4ManualSettingScope == ManualSettingScope.AllNetworks
            || configuration.Ipv6ManualSettingScope == ManualSettingScope.AllNetworks;
        bool isSetForThisNetwork = configuration.Ipv4ManualSettingScope == ManualSettingScope.ConnectedNetworkOnly
            || configuration.Ipv6ManualSettingScope == ManualSettingScope.ConnectedNetworkOnly;
        return adapter.Assessment.Category == AdapterCategory.PhysicalWifi && isSetForThisNetwork && !isSetForEveryNetwork;
    }

    /// <summary>The label of the row with a connection's IPv4 default gateway, as Windows Settings names it.</summary>
    public const string Ipv4DefaultGatewayLabel = "IPv4 default gateway";

    /// <summary>The label of the row with a connection's IPv6 default gateway.</summary>
    public const string Ipv6DefaultGatewayLabel = "IPv6 default gateway";

    /// <summary>
    /// A connection's default gateway as data, a row for each kind that has one. No
    /// row when Windows holds none of that kind.
    /// </summary>
    private static List<HomeConnectionFact> DescribeDefaultGatewaysByKind(NetworkAdapterDnsConfiguration configuration)
    {
        List<HomeConnectionFact> facts = [];
        foreach ((string label, IReadOnlyList<IPAddress> gateways) in new[]
        {
            (Ipv4DefaultGatewayLabel, configuration.Ipv4DefaultGateways),
            (Ipv6DefaultGatewayLabel, configuration.Ipv6DefaultGateways),
        })
        {
            if (gateways.Count > 0)
            {
                facts.Add(new HomeConnectionFact(label, $"{JoinWithAnd(gateways.Select(gateway => gateway.ToString()).ToList())}."));
            }
        }

        return facts;
    }

    /// <summary>
    /// The first stop on the network for a connection's lookups, from its DNS servers
    /// and its default gateway alone (owner, 2026-12-13). Nothing is sent to find out.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A DNS server at an address of the local network answers lookups there. It is
    /// the router only when it is the connection's default gateway; before this it was
    /// called "your router" whatever it was, which is wrong for a DNS server the person
    /// or the network runs on another device.
    /// </para>
    /// <para>
    /// With no DNS server on the local network, lookups go straight to the servers
    /// Windows holds, through whatever the connection leads to first. That is called
    /// the router only when the default gateway is at a private or link-local address.
    /// The IPv4 gateway decides when there is one: an IPv6 gateway is at a link-local
    /// address on every network, a provider's own included, and so tells nothing.
    /// </para>
    /// </remarks>
    internal static HomeFirstStopKind DescribeFirstStop(ObservedNetworkAdapter adapter)
    {
        NetworkAdapterDnsConfiguration configuration = adapter.Configuration;
        List<IPAddress> dnsServersOnTheNetwork = adapter.GetDnsServers(AddressFamily.InterNetwork)
            .Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6))
            .Where(server => !server.IsWindowsPlaceholderAddress && DnsExplainer.IsLocalNetworkAddress(server.ServerAddress))
            .Select(server => server.ServerAddress)
            .ToList();
        List<IPAddress> gateways = [.. configuration.Ipv4DefaultGateways, .. configuration.Ipv6DefaultGateways];
        if (dnsServersOnTheNetwork.Count > 0)
        {
            return dnsServersOnTheNetwork.Any(gateways.Contains)
                ? HomeFirstStopKind.RouterAnswers
                : HomeFirstStopKind.DnsServerOnTheNetworkAnswers;
        }

        IReadOnlyList<IPAddress> gatewaysThatDecide = configuration.Ipv4DefaultGateways.Count > 0
            ? configuration.Ipv4DefaultGateways
            : configuration.Ipv6DefaultGateways;
        return gatewaysThatDecide.Any(DnsExplainer.IsPrivateOrLinkLocalAddress)
            ? HomeFirstStopKind.RouterPassesOn
            : HomeFirstStopKind.ThisNetworkPassesOn;
    }

    /// <summary>Said of DNS servers a connection is given by name-resolution rules, not by its own settings.</summary>
    public const string NamedByTheRules = "Named by the rules; the connection has none of its own.";

    /// <summary>The label of the one row that stands when a connection has no DNS server of either kind.</summary>
    public const string DnsServersLabel = "DNS servers";

    /// <summary>The label of the row with a connection's IPv4 DNS servers, as Windows Settings names it.</summary>
    public const string Ipv4DnsServersLabel = "IPv4 DNS servers";

    /// <summary>The label of the row with a connection's IPv6 DNS servers, as Windows Settings names it.</summary>
    public const string Ipv6DnsServersLabel = "IPv6 DNS servers";

    /// <summary>
    /// A connection's DNS servers as data, by kind, as Windows Settings lists them
    /// (owner, 2026-12-10): a row for IPv4 and a row for IPv6, each with its own
    /// addresses, the provider's name in parentheses when the addresses are a
    /// provider's DNS Guardian knows, and how they were set. A row is there only when
    /// that kind has servers. The name says whose addresses these are, by the address
    /// alone; it does not say that the provider answers.
    /// </summary>
    /// <param name="ipv4Servers">The IPv4 addresses, in the order Windows holds them.</param>
    /// <param name="ipv6Servers">The IPv6 addresses, in order, without Windows' placeholder addresses.</param>
    /// <param name="howIpv4WasSet">A sentence on how the IPv4 servers were set, or empty when it is not known or does not apply.</param>
    /// <param name="howIpv6WasSet">The same for the IPv6 servers.</param>
    public static List<HomeConnectionFact> DescribeDnsServersByKind(
        IEnumerable<IPAddress> ipv4Servers,
        IEnumerable<IPAddress> ipv6Servers,
        string howIpv4WasSet,
        string howIpv6WasSet)
    {
        ArgumentNullException.ThrowIfNull(ipv4Servers);
        ArgumentNullException.ThrowIfNull(ipv6Servers);

        List<HomeConnectionFact> facts = [];
        foreach ((string label, List<IPAddress> servers, string howSet) in new[]
        {
            (Ipv4DnsServersLabel, ipv4Servers.ToList(), howIpv4WasSet),
            (Ipv6DnsServersLabel, ipv6Servers.ToList(), howIpv6WasSet),
        })
        {
            if (servers.Count == 0)
            {
                continue;
            }

            string addresses = JoinWithAnd(servers.Select(server => server.ToString()).ToList());
            List<string> providerNames = servers
                .Select(server => DnsProvider.BuiltIn.FirstOrDefault(provider => provider.ServerAddresses.Contains(server))?.ProviderName)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();
            string provider = providerNames.Count > 0 ? $" ({JoinWithAnd(providerNames)})" : string.Empty;
            string value = $"{addresses}{provider}.";
            facts.Add(new HomeConnectionFact(label, string.IsNullOrEmpty(howSet) ? value : $"{value} {howSet}"));
        }

        return facts;
    }

    private static string DescribeSourceWhenKnown(DnsServerSource source)
    {
        return source == DnsServerSource.Unknown ? string.Empty : DnsObservationDescriber.DescribeSource(source);
    }

    private static bool IsPreferredByWindows(HomeEvidenceRow row, DnsObservation observation)
    {
        return observation.Adapters.Any(adapter =>
            adapter.IsPreferredByWindows
            && adapter.Configuration.IsOperational
            && adapter.Configuration.AdapterDisplayName == row.ConnectionName);
    }

    private static HomeEvidenceRow CreateRow(string connectionName, string providerLabel, string settingSentence, string addressLine, EvidenceLineKind lineKind, HomeDestinationKind destinationKind)
    {
        return new HomeEvidenceRow(
            connectionName,
            providerLabel,
            settingSentence,
            addressLine,
            lineKind,
            $"This PC to {providerLabel}, {settingSentence.TrimEnd('.')}. {addressLine}.",
            destinationKind);
    }

    private static string DescribeSetting(EvidenceLineKind lineKind)
    {
        return lineKind switch
        {
            EvidenceLineKind.EncryptionRequired => HomeEvidenceRow.EncryptionRequiredLabel,
            EvidenceLineKind.FallbackAllowed => HomeEvidenceRow.FallbackAllowedLabel,
            EvidenceLineKind.NotConfirmed => "encryption not confirmed",
            _ => "not encrypted",
        };
    }

    private static bool HasFinding(DnsProtectionEvaluation evaluation, ProtectionFindingKind kind)
    {
        return evaluation.Findings.Any(finding => finding.Kind == kind);
    }

    private static ProtectionFinding? FindFirst(DnsProtectionEvaluation evaluation, ProtectionFindingKind kind)
    {
        return evaluation.Findings.FirstOrDefault(finding => finding.Kind == kind);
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

        return providerName is not null
            && (evaluation is null
                || evaluation.ProviderNames.Contains(providerName)
                || evaluation.VpnOrVirtualAdapterProviderNames.Contains(providerName))
            ? providerName
            : null;
    }

    /// <summary>
    /// The words beside Check again on Home: when DNS was last checked. A label, so it
    /// ends without a full stop.
    /// </summary>
    /// <param name="checkedAt">When the observation shown was made.</param>
    /// <param name="now">The current time, in the time zone the times are to be shown in.</param>
    /// <param name="formatProvider">The culture whose time and date formats are used.</param>
    public static string DescribeChecked(DateTimeOffset checkedAt, DateTimeOffset now, IFormatProvider formatProvider)
    {
        DateTimeOffset checkedAtLocal = checkedAt.ToOffset(now.Offset);
        return $"Checked {DescribeDay(checkedAtLocal, now, formatProvider)} at {checkedAtLocal.ToString("t", formatProvider)}";
    }

    /// <summary>
    /// The line on the Details page about the latest change DNS Guardian saw.
    /// </summary>
    /// <param name="latestChange">The newest entry of the change history, or null when it is empty.</param>
    /// <param name="now">The current time, in the time zone the times are to be shown in.</param>
    /// <param name="formatProvider">The culture whose time and date formats are used.</param>
    public static string DescribeLastChange(DnsConfigurationChangeEvent? latestChange, DateTimeOffset now, IFormatProvider formatProvider)
    {
        if (latestChange is null)
        {
            return "No changes seen yet.";
        }

        DateTimeOffset changedAtLocal = latestChange.ObservedAtUtc.ToOffset(now.Offset);
        string origin = latestChange.Attribution switch
        {
            DnsChangeAttribution.DnsGuardian => "made by DNS Guardian",
            DnsChangeAttribution.DnsGuardianPutBack => "made by DNS Guardian and put back",
            DnsChangeAttribution.DnsGuardianNotKept => "made by DNS Guardian and not kept",

            // For a change DNS Guardian did not make: how it came about, as far as the
            // settings show, in History's words (request 14).
            _ => DnsConfigurationChangeDescriber.DescribeHowItCameAbout(latestChange),
        };

        // "Changed on this PC" says nothing the words "Last change" and the connection
        // do not (owner, 2026-12-10). The other kinds keep their words: they say what
        // was done (switched to automatic, set, encryption setting changed). History's
        // rows and the notification are not shortened.
        const string changedOnThisPc = "changed on this PC, ";
        if (origin.StartsWith(changedOnThisPc, StringComparison.Ordinal))
        {
            origin = origin[changedOnThisPc.Length..];
        }

        return $"Last change: {DescribeDay(changedAtLocal, now, formatProvider)} {changedAtLocal.ToString("t", formatProvider)}, {latestChange.NewConfiguration.AdapterDisplayName}, {origin}.";
    }

    /// <summary>
    /// The latest change in the small line of Home's header, short and without a full
    /// stop, since the link to History follows it (request 17, part A): "Last change
    /// today 3:03 AM, by DNS Guardian", "Last change today 2:27 AM, WireGuard Tunnel
    /// first seen", or "No changes seen yet". Details' History card keeps
    /// <see cref="DescribeLastChange"/>.
    /// </summary>
    /// <param name="latestChange">The newest entry of the change history, or null when it is empty.</param>
    /// <param name="now">The current time, in the time zone the times are to be shown in.</param>
    /// <param name="formatProvider">The culture whose time and date formats are used.</param>
    public static string DescribeLastChangeOnHome(DnsConfigurationChangeEvent? latestChange, DateTimeOffset now, IFormatProvider formatProvider)
    {
        if (latestChange is null)
        {
            return "No changes seen yet";
        }

        DateTimeOffset changedAtLocal = latestChange.ObservedAtUtc.ToOffset(now.Offset);
        string when = $"Last change {DescribeDay(changedAtLocal, now, formatProvider)} {changedAtLocal.ToString("t", formatProvider)}";
        string connection = latestChange.NewConfiguration.AdapterDisplayName;
        if (latestChange.Attribution == DnsChangeAttribution.DnsGuardian)
        {
            return $"{when}, by DNS Guardian";
        }

        if (latestChange.Attribution == DnsChangeAttribution.DnsGuardianPutBack)
        {
            return $"{when}, put back by DNS Guardian";
        }

        if (latestChange.Attribution == DnsChangeAttribution.DnsGuardianNotKept)
        {
            return $"{when}, not kept by DNS Guardian";
        }

        // How it came about, in History's words, as the longer line has it.
        string origin = DnsConfigurationChangeDescriber.DescribeHowItCameAbout(latestChange);
        const string changedOnThisPc = "changed on this PC, ";
        if (origin.StartsWith(changedOnThisPc, StringComparison.Ordinal))
        {
            origin = origin[changedOnThisPc.Length..];
        }

        return origin.StartsWith("first seen", StringComparison.Ordinal)
            ? $"{when}, {connection} {origin}"
            : $"{when}, {connection}, {origin}";
    }

    /// <summary>
    /// A day and a time in Home's words, such as "yesterday at 7:18 PM", for a
    /// sentence that says when something was saved.
    /// </summary>
    /// <param name="moment">The moment to describe.</param>
    /// <param name="now">The current time, in the time zone the times are to be shown in.</param>
    /// <param name="formatProvider">The culture whose time and date formats are used.</param>
    public static string DescribeDayAndTime(DateTimeOffset moment, DateTimeOffset now, IFormatProvider formatProvider)
    {
        DateTimeOffset momentLocal = moment.ToOffset(now.Offset);
        return $"{DescribeDay(momentLocal, now, formatProvider)} at {momentLocal.ToString("t", formatProvider)}";
    }

    /// <summary>
    /// The first line of the Explain my DNS page: which state the explanation is for, and
    /// when it was checked, so that it is never read as describing a later moment.
    /// </summary>
    /// <param name="stateName">The state in words, such as "DNS Not Secured".</param>
    /// <param name="checkedAt">When the observation behind the explanation was made.</param>
    /// <param name="now">The current local time.</param>
    /// <param name="formatProvider">How the person's PC writes dates and times.</param>
    public static string DescribeExplanationLead(string stateName, DateTimeOffset checkedAt, DateTimeOffset now, IFormatProvider formatProvider)
    {
        DateTimeOffset checkedAtLocal = checkedAt.ToOffset(now.Offset);
        return $"For {stateName}, as checked {DescribeDay(checkedAtLocal, now, formatProvider)} at {checkedAtLocal.ToString("t", formatProvider)}.";
    }

    /// <summary>
    /// The heading over the changes of one day on the History page: "Today",
    /// "Yesterday", then the date. A date in another year is written in full, because
    /// the list can hold entries older than a year.
    /// </summary>
    /// <param name="seenAt">When a change of that day was seen.</param>
    /// <param name="now">The current local time.</param>
    /// <param name="formatProvider">How the person's PC writes dates and times.</param>
    public static string DescribeDayHeading(DateTimeOffset seenAt, DateTimeOffset now, IFormatProvider formatProvider)
    {
        DateTimeOffset seenAtLocal = seenAt.ToOffset(now.Offset);
        bool isTodayOrYesterday = (now.Date - seenAtLocal.Date).Days is 0 or 1;
        string day = isTodayOrYesterday || seenAtLocal.Year == now.Year
            ? DescribeDay(seenAtLocal, now, formatProvider)
            : seenAtLocal.ToString("d", formatProvider);

        return char.ToUpperInvariant(day[0]) + day[1..];
    }

    private static string DescribeDay(DateTimeOffset localTime, DateTimeOffset now, IFormatProvider formatProvider)
    {
        int daysAgo = (now.Date - localTime.Date).Days;
        return daysAgo switch
        {
            0 => "today",
            1 => "yesterday",
            _ => localTime.ToString("M", formatProvider),
        };
    }

    private static string JoinWithAnd(List<string> items)
    {
        return items.Count <= 2
            ? string.Join(" and ", items)
            : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
    }
}
