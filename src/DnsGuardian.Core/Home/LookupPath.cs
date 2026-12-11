using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Core.Home;

/// <summary>What is known about one stretch of the path a lookup takes. Each has its own shape and line style, so nothing depends on color.</summary>
public enum PathStretchMark
{
    /// <summary>Nothing tells the app. A question mark on a dashed line.</summary>
    NotKnown = 0,

    /// <summary>Readable by others on this stretch. An eye on a dotted line.</summary>
    Readable = 1,

    /// <summary>Encrypted, but Windows may fall back to unencrypted DNS. The small Partly Secured lock.</summary>
    EncryptedWithFallback = 2,

    /// <summary>Encrypted on this stretch. A lock on a solid line.</summary>
    Encrypted = 3,

    /// <summary>Inside a VPN or virtual network, which the app cannot see into. The letters VPN in a pill.</summary>
    InsideVpn = 4,

    /// <summary>Sent by a name-resolution rule for every name. The word Rule in a pill, in the same neutral style.</summary>
    ByRule = 5,

    /// <summary>
    /// Inside a tunnel whose driver cannot carry anything unencrypted (WireGuard's own).
    /// The letters VPN in a pill, in the color of an encrypted stretch: encrypted on
    /// this stretch means by encrypted DNS or by such a VPN (owner, 2026-12-10).
    /// </summary>
    InsideEncryptingVpn = 6,
}

/// <summary>
/// The mark at the end of a row: the app's own DNS lock, earned by how the lookup
/// arrives at the DNS service, whoever the provider is (request 16).
/// </summary>
public enum PathEndMark
{
    /// <summary>Not known how the lookup arrives. A plate with the letters DNS, as a dashed outline.</summary>
    NotKnown = 0,

    /// <summary>It arrives as plain DNS. The DNS Not Secured lock, open.</summary>
    PlainDns = 1,

    /// <summary>It arrives encrypted, but Windows may fall back. The DNS Partly Secured lock.</summary>
    EncryptedWithFallback = 2,

    /// <summary>It arrives encrypted. The DNS Secured lock, closed.</summary>
    Encrypted = 3,

    /// <summary>
    /// Inside a VPN, or sent by a rule, where the app cannot see: a filled plate with the
    /// letters DNS. No lock shape where the app has judged nothing.
    /// </summary>
    NotSeenInto = 4,
}

/// <summary>What stands at a stop of the path.</summary>
public enum PathStopKind
{
    /// <summary>The router, or another DNS server on the local network: lookups are handed over there.</summary>
    LocalNetwork = 0,

    /// <summary>A DNS service, named.</summary>
    DnsService = 1,

    /// <summary>The DNS service is not known.</summary>
    NotKnown = 2,
}

/// <summary>A stop of the path, after the connection the row starts with.</summary>
/// <param name="Label">The words under it, such as "Your router" or "Quad9".</param>
/// <param name="Kind">What it is.</param>
public sealed record PathStop(string Label, PathStopKind Kind)
{
    /// <summary>
    /// The text shown when the pointer rests on the stop's picture, or null for none
    /// (owner, 2026-12-10). It repeats facts that Details shows and adds none. Lines
    /// are divided by a line feed.
    /// </summary>
    public string? HoverText { get; init; }
}

/// <summary>One row of the strip: one way a lookup can go, from a connection, a stretch to each stop in turn.</summary>
/// <param name="StartLabel">
/// What the row starts with: a connection's name ("Ethernet 2"), a VPN's device as
/// Windows names it ("WireGuard Tunnel"), or "Rule for every name".
/// </param>
/// <param name="StartCategory">The kind of connection the row starts with, for its icon; null for a rule for every name.</param>
/// <param name="OrderNumber">
/// 1 for the row Windows asks first, 2 for the one asked next, when Microsoft's stated
/// order supports it; null for a single row and for a row whose place is not stated.
/// </param>
/// <param name="Stretches">The mark on the stretch that leads to each stop. As many as <paramref name="Stops"/>.</param>
/// <param name="Stops">The stops, the DNS service last.</param>
public sealed record LookupPathLine(
    string StartLabel,
    AdapterCategory? StartCategory,
    int? OrderNumber,
    IReadOnlyList<PathStretchMark> Stretches,
    IReadOnlyList<PathStop> Stops)
{
    /// <summary>
    /// The text shown when the pointer rests on the icon the row starts with, or null
    /// for none. It repeats facts that Details shows and adds none.
    /// </summary>
    public string? StartHoverText { get; init; }

    /// <summary>The mark at the end of the row. It follows from the last stretch: how the lookup arrives.</summary>
    public PathEndMark EndMark => Stretches[^1] switch
    {
        PathStretchMark.Encrypted => PathEndMark.Encrypted,
        PathStretchMark.EncryptedWithFallback => PathEndMark.EncryptedWithFallback,
        PathStretchMark.Readable => PathEndMark.PlainDns,
        // Also behind a tunnel that encrypts: that says nothing about what happens
        // beyond the tunnel.
        PathStretchMark.InsideVpn or PathStretchMark.InsideEncryptingVpn or PathStretchMark.ByRule => PathEndMark.NotSeenInto,
        _ => PathEndMark.NotKnown,
    };

    /// <summary>
    /// The row in words, for a screen reader: nothing is conveyed by the drawing alone.
    /// The order mark is spoken as a word ("First", "Next").
    /// </summary>
    public string SpokenSentence
    {
        get
        {
            List<string> parts = [];
            for (int index = 0; index < Stops.Count; index++)
            {
                string how = Stretches[index] switch
                {
                    PathStretchMark.Encrypted => "encrypted",
                    PathStretchMark.EncryptedWithFallback => "encrypted, with fallback allowed",
                    PathStretchMark.Readable => "readable by others",
                    PathStretchMark.InsideVpn => "inside the VPN",
                    PathStretchMark.InsideEncryptingVpn => "encrypted inside the VPN",
                    PathStretchMark.ByRule => "by the rule",
                    _ => "not known how",
                };
                parts.Add($"{how} to {Stops[index].Label}");
            }

            string orderWord = OrderNumber switch
            {
                null => string.Empty,
                1 => "First, ",
                2 => "Next, ",
                _ => "Then, ",
            };
            return $"{orderWord}{StartLabel}: {string.Join(", then ", parts)}.";
        }
    }
}

/// <summary>The strip on Home: the path a lookup takes, as rows and as a short explainer.</summary>
/// <param name="Lines">The rows shown, in the order Windows asks them. At most <see cref="MostLinesShown"/>.</param>
/// <param name="LinesNotShown">How many more ways there are; they are on Details.</param>
/// <param name="Explainer">The short sentences at the bottom of the card, each on a line of its own.</param>
/// <param name="SpokenExplainer">
/// The explainer for a screen reader, with the rows' names in place of the numbers,
/// since the order marks are spoken as words there.
/// </param>
public sealed record LookupPathStrip(IReadOnlyList<LookupPathLine> Lines, int LinesNotShown, IReadOnlyList<string> Explainer, string SpokenExplainer)
{
    /// <summary>
    /// The sentence shown only where the drawing is not: in a window too narrow for
    /// it. Set when <see cref="Explainer"/> is left empty because it would only repeat
    /// Home's header (request 17, part D); the card must still say something when its
    /// drawing gives way.
    /// </summary>
    public IReadOnlyList<string> ExplainerInPlaceOfTheDrawing { get; init; } = [];

    /// <summary>The most rows the strip draws.</summary>
    public const int MostLinesShown = 4;

    /// <summary>What the strip says while Quad9's test is running.</summary>
    public const string AskingQuad9 = "Asking Quad9…";

    /// <summary>The explainer as one piece of text.</summary>
    public string Sentence => string.Join(" ", Explainer);

    /// <summary>True when the rows carry numbers, which the explainer then refers to.</summary>
    public bool HasOrderNumbers => Lines.Any(line => line.OrderNumber is not null);

    /// <summary>
    /// Everything the strip says, for a screen reader, which reads it as one element:
    /// the rows in order, then the explainer.
    /// </summary>
    public string SpokenSentence => string.Join(
        " ",
        ((string[])[.. Lines.Select(line => line.SpokenSentence), LinesNotShown > 0 ? DescribeLinesNotShown(LinesNotShown) : string.Empty, SpokenExplainer])
            .Where(part => part.Length > 0));

    /// <summary>The words for the ways that are not drawn.</summary>
    public static string DescribeLinesNotShown(int count) => count == 1 ? "1 more on Details." : $"{count} more on Details.";
}

/// <summary>
/// Works out the strip from what Home already says about the connections and from the
/// current result of Quad9's test (request 13, part B; as rows since request 16).
/// </summary>
/// <remarks>
/// <para>
/// From the connection, a stretch's mark comes from Windows' settings. Beyond a first
/// stop on the local network nothing in Windows says how lookups go on: there the mark
/// comes from Quad9's test, and only for the way Windows asks first, which is the way
/// the test's lookup took. What comes from the test is said with "as Quad9 reported at
/// {time}". Without a current result that stretch is "not known".
/// </para>
/// <para>
/// Only the order Microsoft states is claimed: name-resolution rules first, then the
/// preferred interface, then all interfaces after a timeout. So a VPN that is asked
/// first by its interface metric is 1 and the person's own connection 2; a rule for
/// every name is 1, and the rows beside it carry no number.
/// </para>
/// <para>
/// Home shows only where ordinary lookups go: a VPN or virtual network that is asked
/// only for some names has no row here and stays on Details (owner, 2026-12-10).
/// </para>
/// <para>Pure and deterministic. It restates what was observed and detects nothing.</para>
/// </remarks>
public static class LookupPathDescriber
{
    /// <summary>The explainer's line about a numbered VPN row that the app knows nothing more about.</summary>
    public const string CannotSeeInsideThisVpn = "DNS Guardian cannot see inside this VPN.";

    /// <summary>
    /// The explainer's line about a numbered VPN row whose tunnel is made by
    /// WireGuard's own driver. The driver is named, not the adapter.
    /// </summary>
    public const string WireGuardEncrypts = "WireGuard encrypts what goes through it. Beyond it, DNS Guardian cannot see.";

    /// <summary>The first half of <see cref="WireGuardEncrypts"/>, for when something is known of what lies beyond the tunnel.</summary>
    public const string WireGuardEncryptsWhatGoesThroughIt = "WireGuard encrypts what goes through it.";

    /// <summary>
    /// What follows the sentence about the tunnel when Quad9's test, whose lookup went
    /// through the VPN asked first, answered that the lookup arrived as plain DNS
    /// (owner, 2026-12-10). It comes from the test and is said with its time.
    /// </summary>
    public static string DescribeBeyondTheTunnel(string testedAt) =>
        $"Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at {testedAt}.";

    /// <summary>
    /// The explainer's lines about a VPN that is asked first: what is known of the
    /// tunnel, and, when the test says so, how the lookup went on beyond it.
    /// </summary>
    private static List<string> DescribeVpnAskedFirst(HomeEvidenceRow vpnAskedFirst, Quad9TestReport? testReport, string testedAt, string whenNothingMoreIsKnown)
    {
        if (testReport?.Outcome == Quad9TestOutcome.AnsweredOverPlainDns)
        {
            return
            [
                vpnAskedFirst.IsTunnelThatAlwaysEncrypts ? WireGuardEncryptsWhatGoesThroughIt : CannotSeeInsideThisVpn,
                DescribeBeyondTheTunnel(testedAt),
            ];
        }

        return [vpnAskedFirst.IsTunnelThatAlwaysEncrypts ? WireGuardEncrypts : whenNothingMoreIsKnown];
    }

    /// <summary>Describes the strip.</summary>
    /// <param name="homeSummary">What Home says about the observation.</param>
    /// <param name="testReport">The result of Quad9's test made for this observation, or null when there is none.</param>
    /// <param name="testedAt">When that test was made, in the words of the clock ("11:17 AM"). Ignored without a result.</param>
    /// <param name="isTestRunning">True while a test for this observation waits for its reply.</param>
    public static LookupPathStrip Describe(HomeSummary homeSummary, Quad9TestReport? testReport, string testedAt, bool isTestRunning)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);

        if (homeSummary.State is null)
        {
            return new LookupPathStrip([], 0, [], string.Empty);
        }

        bool hasInternetAccess = homeSummary.State != DnsProtectionState.NoInternet;
        HomeEvidenceRow? vpnAskedFirst = homeSummary.EvidenceRows.FirstOrDefault(row => row.LookupsTag == HomeEvidenceRow.AskedFirstTag);
        bool isRuleAskedFirst = vpnAskedFirst is null && homeSummary.WhereTheRuleForEveryNameSends is not null;
        List<HomeEvidenceRow> ownRows = homeSummary.EvidenceRows.Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet).ToList();

        // A VPN that is asked only for some names carries no ordinary lookups: no row.
        List<HomeEvidenceRow> otherVpnRows = homeSummary.EvidenceRows
            .Where(row => row.Group == HomeConnectionGroup.VpnOrVirtualNetwork && row.LookupsTag.Length == 0)
            .ToList();

        // The test's lookup went the way Windows asks first. Its result says something
        // about that way only.
        bool didQuad9Answer = testReport?.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt
            or Quad9TestOutcome.AnsweredOverPlainDns
            or Quad9TestOutcome.AnsweredNotRecognized;

        // A number only where there is more than one row, and only for the places
        // Microsoft's stated order supports.
        bool hasOwnRows = ownRows.Count > 0;
        bool hasSeveralRows = (vpnAskedFirst is not null || isRuleAskedFirst ? 1 : 0) + ownRows.Count + otherVpnRows.Count > 1;

        List<LookupPathLine> lines = [];
        if (vpnAskedFirst is not null)
        {
            lines.Add(new LookupPathLine(
                homeSummary.DescribeVpnOnHome(vpnAskedFirst),
                vpnAskedFirst.Category,
                hasOwnRows ? 1 : null,
                [DescribeVpnStretch(vpnAskedFirst)],
                [didQuad9Answer
                    ? new PathStop("Quad9", PathStopKind.DnsService) { HoverText = DescribeQuad9AnsweredATest(testedAt) }
                    : new PathStop("Its own DNS", PathStopKind.DnsService) { HoverText = DescribeProviderAndItsAddresses("Its own DNS", vpnAskedFirst) }])
            {
                StartHoverText = DescribeVpnAtTheStart(vpnAskedFirst),
            });
        }
        else if (isRuleAskedFirst)
        {
            lines.Add(new LookupPathLine(
                HomeRuleCard.RuleForEveryNameTitle,
                StartCategory: null,
                hasSeveralRows ? 1 : null,
                [PathStretchMark.ByRule],
                [new PathStop(Capitalize(homeSummary.WhereTheRuleForEveryNameSends!), PathStopKind.DnsService)]));
        }

        bool isOwnConnectionAskedFirst = vpnAskedFirst is null && !isRuleAskedFirst;
        for (int index = 0; index < ownRows.Count; index++)
        {
            HomeEvidenceRow row = ownRows[index];

            // "2" only behind a VPN that is asked first by its interface metric. Beside
            // a rule your own connection carries no number: Microsoft's page does not
            // say what Windows does when a rule's servers do not answer.
            int? orderNumber = vpnAskedFirst is not null && index == 0 ? 2 : null;
            bool isTheWayTheTestTook = isOwnConnectionAskedFirst && index == 0;
            lines.Add(DescribeOwnConnection(row, orderNumber, hasInternetAccess, isTheWayTheTestTook ? testReport : null, isTheWayTheTestTook && isTestRunning, testedAt));
        }

        foreach (HomeEvidenceRow row in otherVpnRows)
        {
            lines.Add(new LookupPathLine(
                homeSummary.DescribeVpnOnHome(row),
                row.Category,
                OrderNumber: null,
                [DescribeVpnStretch(row)],
                [new PathStop("Its own DNS", PathStopKind.DnsService) { HoverText = DescribeProviderAndItsAddresses("Its own DNS", row) }])
            {
                StartHoverText = DescribeVpnAtTheStart(row),
            });
        }

        List<LookupPathLine> linesShown = lines.Take(LookupPathStrip.MostLinesShown).ToList();
        List<string> explainer;
        string spokenExplainer;
        if (linesShown.Any(line => line.OrderNumber is not null))
        {
            (explainer, spokenExplainer) = DescribeNumberedRows(linesShown, vpnAskedFirst, hasInternetAccess, isTestRunning ? null : testReport, testedAt);
        }
        else
        {
            explainer = isTestRunning && hasInternetAccess
                ? [LookupPathStrip.AskingQuad9]
                : DescribeSentences(homeSummary, vpnAskedFirst, isRuleAskedFirst, ownRows, lines, testReport, testedAt, hasInternetAccess);
            spokenExplainer = string.Join(" ", explainer);
        }

        // One row, the person's own connection, encrypted all the way with no stop:
        // the sentence would only repeat the header ("Lookups go to Quad9,
        // encrypted."), so it is not shown, and not read: the row's own words say it.
        IReadOnlyList<string> explainerInPlaceOfTheDrawing = [];
        bool doesTheSentenceOnlyRepeatTheHeader = hasInternetAccess
            && isOwnConnectionAskedFirst
            && lines.Count == 1
            && ownRows.Count == 1
            && lines[0] is { Stops.Count: 1 } onlyLine
            && onlyLine.Stretches[0] == PathStretchMark.Encrypted;
        if (doesTheSentenceOnlyRepeatTheHeader)
        {
            explainerInPlaceOfTheDrawing = DescribeSentences(homeSummary, vpnAskedFirst, isRuleAskedFirst, ownRows, lines, testReport, testedAt, hasInternetAccess);
            explainer = [];
            spokenExplainer = string.Empty;
        }

        return new LookupPathStrip(linesShown, Math.Max(0, lines.Count - LookupPathStrip.MostLinesShown), explainer, spokenExplainer)
        {
            ExplainerInPlaceOfTheDrawing = explainerInPlaceOfTheDrawing,
        };
    }

    /// <summary>
    /// The reason on Home's card with <c>Use Quad9</c> when Quad9 already answers through the router:
    /// the current test says Quad9 answered, the first stop is on the local network,
    /// and Windows holds no encryption for it. The button stays the recommended action
    /// there, because the first stretch is still readable; its reason changes (owner,
    /// 2026-12-10). Null in every other case: the ordinary words then stand
    /// (<see cref="HomeRecommendationDescriber"/>).
    /// </summary>
    public static string? DescribeUseQuad9WhenQuad9AlreadyAnswers(HomeSummary homeSummary, Quad9TestReport? testReport)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);

        HomeEvidenceRow? ownConnectionAskedFirst = homeSummary.EvidenceRows.FirstOrDefault(row => row.Group == HomeConnectionGroup.WifiAndEthernet);
        bool didQuad9Answer = testReport?.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt
            or Quad9TestOutcome.AnsweredOverPlainDns
            or Quad9TestOutcome.AnsweredNotRecognized;
        bool isApplicable = homeSummary.OffersUseQuad9
            && homeSummary.StateAtTheTop == DnsProtectionState.DnsNotSecured
            && didQuad9Answer
            && ownConnectionAskedFirst is { DestinationKind: HomeDestinationKind.LocalNetwork, LineKind: EvidenceLineKind.NotEncrypted };
        return isApplicable ? UseQuad9WhenQuad9AlreadyAnswers : null;
    }

    /// <summary>The reason on the card with <c>Use Quad9</c> when Quad9 already answers through the router.</summary>
    public const string UseQuad9WhenQuad9AlreadyAnswers =
        "Quad9 already answers through your router. Set here too, it stays if the router changes, and lookups leave this PC encrypted.";

    private static LookupPathLine DescribeOwnConnection(HomeEvidenceRow row, int? orderNumber, bool hasInternetAccess, Quad9TestReport? testReport, bool isTestRunning, string testedAt)
    {
        string startHoverText = JoinLines(row.ConnectionName, row.AdapterDescription, DescribeHowTheDnsServersWereSet(row, "DNS servers: "));

        PathStretchMark fromThisPc = !hasInternetAccess ? PathStretchMark.NotKnown : row.LineKind switch
        {
            EvidenceLineKind.EncryptionRequired => PathStretchMark.Encrypted,
            EvidenceLineKind.FallbackAllowed => PathStretchMark.EncryptedWithFallback,
            EvidenceLineKind.NotEncrypted => PathStretchMark.Readable,
            _ => PathStretchMark.NotKnown,
        };

        // A stop is drawn only where lookups are handed over: a DNS server on the local
        // network passes them on to a DNS service that Windows knows nothing about.
        if (row.DestinationKind != HomeDestinationKind.LocalNetwork)
        {
            PathStopKind kind = row.DestinationKind == HomeDestinationKind.DnsProvider ? PathStopKind.DnsService : PathStopKind.NotKnown;
            return new LookupPathLine(
                row.ConnectionName,
                row.Category,
                orderNumber,
                [fromThisPc],
                [new PathStop(row.ProviderLabel, kind) { HoverText = DescribeProviderAndItsAddresses(row.ProviderLabel, row) }])
            {
                StartHoverText = startHoverText,
            };
        }

        PathStretchMark beyond = isTestRunning ? PathStretchMark.NotKnown : testReport?.Outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps or Quad9TestOutcome.AnsweredOverDnsOverTls or Quad9TestOutcome.AnsweredOverDnsCrypt => PathStretchMark.Encrypted,
            Quad9TestOutcome.AnsweredOverPlainDns => PathStretchMark.Readable,
            _ => PathStretchMark.NotKnown,
        };
        // Behind a stop on the local network Windows holds no address of the DNS
        // service: the end is known from Quad9's test or from what the service names
        // itself, and the hover text says so and gives no address.
        PathStop notKnown = new("Not known", PathStopKind.NotKnown) { HoverText = NotKnownFromThisPc };
        PathStop dnsService = isTestRunning || testReport is null ? notKnown
            : testReport.Outcome is Quad9TestOutcome.AnotherServiceAnswered or Quad9TestOutcome.NoResult
                ? testReport.NameTheDnsServiceGivesItself is string name
                    ? new PathStop(testReport.ProviderOfThatName ?? name, PathStopKind.DnsService) { HoverText = DescribeNamedItself(name, testReport.ProviderOfThatName, testedAt) }
                    : notKnown
                : new PathStop("Quad9", PathStopKind.DnsService) { HoverText = DescribeQuad9AnsweredATest(testedAt) };
        return new LookupPathLine(
            row.ConnectionName,
            row.Category,
            orderNumber,
            [fromThisPc, beyond],
            [
                new PathStop(row.ProviderLabel, PathStopKind.LocalNetwork)
                {
                    HoverText = JoinLines(DescribeAddressesByKind(row), DescribeHowTheDnsServersWereSet(row, string.Empty)),
                },
                dnsService,
            ])
        {
            StartHoverText = startHoverText,
        };
    }

    /// <summary>The hover text of an end that is not known: Windows holds only the address of the stop before it.</summary>
    public const string NotKnownFromThisPc = "Which DNS service answers behind this stop is not known from this PC.";

    /// <summary>The hover text of an end known from Quad9's test: who answered and when, and no address.</summary>
    /// <param name="testedAt">The time of the test as shown on Home, or empty.</param>
    public static string DescribeQuad9AnsweredATest(string testedAt)
    {
        string when = string.IsNullOrEmpty(testedAt) ? string.Empty : $" at {testedAt}";
        return $"Quad9 answered a test lookup{when}. Its addresses are not known from this PC.";
    }

    /// <summary>The hover text of an end known from what the DNS service names itself, and no address.</summary>
    private static string DescribeNamedItself(string name, string? providerOfThatName, string testedAt)
    {
        string when = string.IsNullOrEmpty(testedAt) ? string.Empty : $" at {testedAt}";
        string who = providerOfThatName is null ? name : $"{name} ({providerOfThatName})";
        return $"The DNS service named itself {who} when asked{when}. Its addresses are not known from this PC.";
    }

    /// <summary>A provider's name, or what stands for it, and the connection's DNS server addresses as Windows holds them, by kind.</summary>
    private static string DescribeProviderAndItsAddresses(string providerLabel, HomeEvidenceRow row)
    {
        return JoinLines(providerLabel, DescribeAddressesByKind(row));
    }

    /// <summary>A VPN at the start of its row: the device as Windows names it, the adapter's name, and the tunnel's DNS server addresses.</summary>
    private static string DescribeVpnAtTheStart(HomeEvidenceRow vpnRow)
    {
        string device = vpnRow.AdapterDescription.Length > 0 ? vpnRow.AdapterDescription : vpnRow.Source;
        return JoinLines(device, $"Named \"{vpnRow.ConnectionName}\" in Windows", DescribeAddressesByKind(vpnRow));
    }

    /// <summary>The connection's DNS server addresses, a line for each kind that has any: "IPv4: ..." and "IPv6: ...".</summary>
    private static string DescribeAddressesByKind(HomeEvidenceRow row)
    {
        return JoinLines(
            row.Ipv4DnsServers.Count > 0 ? $"IPv4: {string.Join(", ", row.Ipv4DnsServers)}" : string.Empty,
            row.Ipv6DnsServers.Count > 0 ? $"IPv6: {string.Join(", ", row.Ipv6DnsServers)}" : string.Empty);
    }

    /// <summary>
    /// How the connection's DNS servers were set: one sentence when both kinds were set
    /// the same way or only one kind has servers, a sentence for each kind otherwise.
    /// Empty when Windows does not say.
    /// </summary>
    private static string DescribeHowTheDnsServersWereSet(HomeEvidenceRow row, string label)
    {
        string howIpv4 = row.Ipv4DnsServers.Count > 0 ? row.HowIpv4DnsServersWereSet : string.Empty;
        string howIpv6 = row.Ipv6DnsServers.Count > 0 ? row.HowIpv6DnsServersWereSet : string.Empty;
        if (howIpv4.Length > 0 && howIpv6.Length > 0 && !string.Equals(howIpv4, howIpv6, StringComparison.Ordinal))
        {
            return $"IPv4 DNS servers: {howIpv4} IPv6 DNS servers: {howIpv6}";
        }

        string how = howIpv4.Length > 0 ? howIpv4 : howIpv6;
        return how.Length > 0 ? label + how : string.Empty;
    }

    private static string JoinLines(params string[] lines)
    {
        return string.Join((char)10, lines.Where(line => line.Length > 0));
    }

    /// <summary>
    /// The explainer for numbered rows, from fixed phrases, and the same for a screen
    /// reader with the rows' names in place of the numbers.
    /// </summary>
    private static (List<string> Explainer, string SpokenExplainer) DescribeNumberedRows(
        List<LookupPathLine> lines,
        HomeEvidenceRow? vpnAskedFirst,
        bool hasInternetAccess,
        Quad9TestReport? testReport,
        string testedAt)
    {
        LookupPathLine first = lines.First(line => line.OrderNumber == 1);
        LookupPathLine? second = lines.FirstOrDefault(line => line.OrderNumber == 2);

        List<string> explainer = [];
        List<string> spoken = [];
        if (second is not null)
        {
            explainer.Add("Windows asks 1 first, then 2.");
            spoken.Add($"Windows asks {first.StartLabel} first, then {second.StartLabel}.");
        }

        if (vpnAskedFirst is not null)
        {
            List<string> aboutTheVpn = DescribeVpnAskedFirst(vpnAskedFirst, hasInternetAccess ? testReport : null, testedAt, CannotSeeInsideThisVpn);
            explainer.AddRange(aboutTheVpn);
            spoken.AddRange(aboutTheVpn);
        }
        else
        {
            // A rule for every name. Nothing is said of when your own connection is
            // asked: Microsoft's page does not say what Windows does when a rule's
            // servers do not answer.
            explainer.Add("1 comes before your connections' own DNS servers.");
            spoken.Add($"The {char.ToLowerInvariant(first.StartLabel[0])}{first.StartLabel[1..]} comes before your connections' own DNS servers.");
        }

        if (!hasInternetAccess)
        {
            explainer.Add(NotCheckedWithoutInternetAccess);
            spoken.Add(NotCheckedWithoutInternetAccess);
        }

        return (explainer, string.Join(" ", spoken));
    }

    private const string NotCheckedWithoutInternetAccess = "Not checked without Internet access.";

    /// <summary>The explainer when no row carries a number: what is known of the path, one sentence to a line.</summary>
    private static List<string> DescribeSentences(
        HomeSummary homeSummary,
        HomeEvidenceRow? vpnAskedFirst,
        bool isRuleAskedFirst,
        List<HomeEvidenceRow> ownRows,
        List<LookupPathLine> lines,
        Quad9TestReport? testReport,
        string testedAt,
        bool hasInternetAccess)
    {
        if (!hasInternetAccess)
        {
            return [NotCheckedWithoutInternetAccess];
        }

        if (vpnAskedFirst is not null)
        {
            // A VPN alone: no connection of the person's own has DNS servers.
            return DescribeVpnAskedFirst(vpnAskedFirst, testReport, testedAt, "Inside the VPN first, which DNS Guardian cannot see into.");
        }

        if (isRuleAskedFirst)
        {
            return [$"Sent by a rule to {homeSummary.WhereTheRuleForEveryNameSends} first, which DNS Guardian cannot see into."];
        }

        HomeEvidenceRow? ownRow = ownRows.FirstOrDefault();
        if (ownRow is null)
        {
            return ["No connection with DNS servers was found."];
        }

        // Without a VPN or a rule asked first, the first row is the person's own.
        LookupPathLine ownLine = lines[0];
        if (ownLine.Stops.Count == 1)
        {
            string provider = ownLine.Stops[0].Label;
            return
            [
                ownLine.Stretches[0] switch
                {
                    PathStretchMark.Encrypted => $"Encrypted from this PC all the way to {provider}.",
                    PathStretchMark.EncryptedWithFallback => $"Encrypted from this PC to {provider}, unless Windows falls back to unencrypted DNS.",
                    PathStretchMark.Readable => ownLine.Stops[0].Kind == PathStopKind.DnsService
                        ? $"Readable from this PC all the way to {provider}."
                        : "Readable from this PC to a DNS server that is not recognized.",
                    _ => "How lookups leave this PC could not be confirmed.",
                },
            ];
        }

        // A first stop on the local network. What lies beyond it comes from the test.
        // One short line (request 17, part D): the time of the test and the name the
        // DNS service gives itself are in the hover text and on Details, not here.
        string stop = ownRow.ProviderLabel.StartsWith("Your router", StringComparison.Ordinal) ? "your router" : "the server on your network";
        string asFarAsTheStop = ownLine.Stretches[0] switch
        {
            PathStretchMark.Encrypted => $"Encrypted from this PC as far as {stop}.",
            PathStretchMark.EncryptedWithFallback => $"Encrypted from this PC as far as {stop}, unless Windows falls back to unencrypted DNS.",
            PathStretchMark.Readable => $"Readable as far as {stop}.",
            _ => $"As far as {stop}, not known.",
        };
        string beyond = testReport?.Outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps or Quad9TestOutcome.AnsweredOverDnsOverTls or Quad9TestOutcome.AnsweredOverDnsCrypt =>
                "Encrypted from there to Quad9.",
            Quad9TestOutcome.AnsweredOverPlainDns => "Readable from there to Quad9.",
            Quad9TestOutcome.AnsweredNotRecognized => "Quad9 answers beyond it; how lookups reach it is not known.",
            _ => HowLookupsTravelAfterThatIsNotKnown,
        };
        return [$"{asFarAsTheStop} {beyond}"];
    }

    /// <summary>The strip's words for what lies beyond a first stop on the local network when nothing tells the app.</summary>
    public const string HowLookupsTravelAfterThatIsNotKnown = "How lookups travel after that is not known.";

    /// <summary>
    /// The mark on a VPN's stretch: encrypted only where the tunnel's driver cannot
    /// carry anything unencrypted. Never decided by a product's or an adapter's name.
    /// </summary>
    private static PathStretchMark DescribeVpnStretch(HomeEvidenceRow vpnRow)
    {
        return vpnRow.IsTunnelThatAlwaysEncrypts ? PathStretchMark.InsideEncryptingVpn : PathStretchMark.InsideVpn;
    }

    private static string Capitalize(string text)
    {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
