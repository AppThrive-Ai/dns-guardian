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
}

/// <summary>What stands at a stop of the path.</summary>
public enum PathStopKind
{
    /// <summary>The router, or another DNS server on the local network: lookups are handed over there.</summary>
    LocalNetwork = 0,

    /// <summary>A DNS service, named.</summary>
    DnsService = 1,

    /// <summary>The DNS service is not known. Drawn with a dashed outline.</summary>
    NotKnown = 2,
}

/// <summary>A stop of the path, after this PC.</summary>
/// <param name="Label">The words under it, such as "Your router" or "Quad9".</param>
/// <param name="Kind">What it is.</param>
public sealed record PathStop(string Label, PathStopKind Kind);

/// <summary>One way a lookup can go: from this PC, a stretch to each stop in turn.</summary>
/// <param name="Heading">The short heading above the line, such as "Asked first · VPN "Quad9"". Empty when there is only one line.</param>
/// <param name="Stretches">The mark on the stretch that leads to each stop. As many as <paramref name="Stops"/>.</param>
/// <param name="Stops">The stops after this PC, the DNS service last.</param>
public sealed record LookupPathLine(string Heading, IReadOnlyList<PathStretchMark> Stretches, IReadOnlyList<PathStop> Stops)
{
    /// <summary>The line in words, for a screen reader: nothing is conveyed by the drawing alone.</summary>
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
                    PathStretchMark.ByRule => "by the rule",
                    _ => "not known how",
                };
                parts.Add($"{how} to {Stops[index].Label}");
            }

            string path = $"From this PC {string.Join(", then ", parts)}.";
            return Heading.Length == 0 ? path : $"{Heading}: {path}";
        }
    }
}

/// <summary>The strip on Home: the path a lookup takes, as lines and as a sentence.</summary>
/// <param name="Lines">The lines shown, in the order Windows asks them. At most <see cref="MostLinesShown"/>.</param>
/// <param name="LinesNotShown">How many more ways there are; they are on Details.</param>
/// <param name="Sentence">One or two plain sentences that say the same as the drawing.</param>
public sealed record LookupPathStrip(IReadOnlyList<LookupPathLine> Lines, int LinesNotShown, string Sentence)
{
    /// <summary>The most lines the strip draws.</summary>
    public const int MostLinesShown = 4;

    /// <summary>What the strip says while Quad9's test is running.</summary>
    public const string AskingQuad9 = "Asking Quad9…";

    /// <summary>Everything the strip says, for a screen reader, which reads it as one element.</summary>
    public string SpokenSentence =>
        string.Join(" ", (string[])[Sentence, .. Lines.Select(line => line.SpokenSentence), .. LinesNotShown > 0 ? (string[])[DescribeLinesNotShown(LinesNotShown)] : []]);

    /// <summary>The words for the ways that are not drawn.</summary>
    public static string DescribeLinesNotShown(int count) => count == 1 ? "1 more on Details." : $"{count} more on Details.";
}

/// <summary>
/// Works out the strip from what Home already says about the connections and from the
/// current result of Quad9's test (request 13, part B).
/// </summary>
/// <remarks>
/// <para>
/// From this PC, a stretch's mark comes from Windows' settings. Beyond a first stop on
/// the local network nothing in Windows says how lookups go on: there the mark comes
/// from Quad9's test, and only for the way Windows asks first, which is the way the
/// test's lookup took. What comes from the test is said with "as Quad9 reported at
/// {time}". Without a current result that stretch is "not known".
/// </para>
/// <para>
/// Only the order Microsoft states is claimed: name-resolution rules first, then the
/// preferred interface, then all interfaces after a timeout. So a person's own
/// connection is "asked next" behind a VPN that is asked first by its interface metric,
/// and beside a rule for every name it carries no order word at all.
/// </para>
/// <para>Pure and deterministic. It restates what was observed and detects nothing.</para>
/// </remarks>
public static class LookupPathDescriber
{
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
            return new LookupPathStrip([], 0, string.Empty);
        }

        bool hasInternetAccess = homeSummary.State != DnsProtectionState.NoInternet;
        HomeEvidenceRow? vpnAskedFirst = homeSummary.EvidenceRows.FirstOrDefault(row => row.LookupsTag == HomeEvidenceRow.AskedFirstTag);
        bool isRuleAskedFirst = vpnAskedFirst is null && homeSummary.WhereTheRuleForEveryNameSends is not null;
        List<HomeEvidenceRow> ownRows = homeSummary.EvidenceRows.Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet).ToList();
        List<HomeEvidenceRow> otherVpnRows = homeSummary.EvidenceRows
            .Where(row => row.Group == HomeConnectionGroup.VpnOrVirtualNetwork && row.LookupsTag != HomeEvidenceRow.AskedFirstTag)
            .ToList();

        // The test's lookup went the way Windows asks first. Its result says something
        // about that way only.
        bool didQuad9Answer = testReport?.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt
            or Quad9TestOutcome.AnsweredOverPlainDns
            or Quad9TestOutcome.AnsweredNotRecognized;

        List<LookupPathLine> lines = [];
        if (vpnAskedFirst is not null)
        {
            lines.Add(new LookupPathLine(
                $"Asked first · VPN \"{vpnAskedFirst.ConnectionName}\"",
                [PathStretchMark.InsideVpn],
                [didQuad9Answer ? new PathStop("Quad9", PathStopKind.DnsService) : new PathStop("Its own DNS", PathStopKind.DnsService)]));
        }
        else if (isRuleAskedFirst)
        {
            lines.Add(new LookupPathLine(
                $"Asked first · {HomeRuleCard.RuleForEveryNameTitle}",
                [PathStretchMark.ByRule],
                [new PathStop(Capitalize(homeSummary.WhereTheRuleForEveryNameSends!), PathStopKind.DnsService)]));
        }

        bool isOwnConnectionAskedFirst = vpnAskedFirst is null && !isRuleAskedFirst;
        for (int index = 0; index < ownRows.Count; index++)
        {
            HomeEvidenceRow row = ownRows[index];

            // The order word, as far as Microsoft's stated order supports one.
            // "Asked next" only behind a VPN that is asked first by its interface
            // metric. Beside a rule, or beside a VPN asked for some names, your own
            // connection carries no order word.
            string heading = vpnAskedFirst is not null && index == 0
                ? $"Asked next · {row.ConnectionName}"
                : $"Your connection · {row.ConnectionName}";
            bool isTheWayTheTestTook = isOwnConnectionAskedFirst && index == 0;
            lines.Add(DescribeOwnConnection(row, heading, hasInternetAccess, isTheWayTheTestTook ? testReport : null, isTheWayTheTestTook && isTestRunning));
        }

        foreach (HomeEvidenceRow row in otherVpnRows)
        {
            string heading = row.LookupsTag == HomeEvidenceRow.AskedForSomeNamesTag
                ? $"Asked for some names · {row.ConnectionName}"
                : $"VPN \"{row.ConnectionName}\"";
            lines.Add(new LookupPathLine(heading, [PathStretchMark.InsideVpn], [new PathStop("Its own DNS", PathStopKind.DnsService)]));
        }

        string sentence = isTestRunning && hasInternetAccess
            ? LookupPathStrip.AskingQuad9
            : DescribeSentence(homeSummary, vpnAskedFirst, isRuleAskedFirst, ownRows, lines, testReport, testedAt, hasInternetAccess);

        // With a single line there is no heading: nothing needs telling apart.
        if (lines.Count == 1)
        {
            lines[0] = lines[0] with { Heading = string.Empty };
        }

        int linesNotShown = Math.Max(0, lines.Count - LookupPathStrip.MostLinesShown);
        return new LookupPathStrip(lines.Take(LookupPathStrip.MostLinesShown).ToList(), linesNotShown, sentence);
    }

    /// <summary>
    /// The lines under <c>Use Quad9</c> when Quad9 already answers through the router:
    /// the current test says Quad9 answered, the first stop is on the local network,
    /// and Windows holds no encryption for it. The button stays the recommended action
    /// there, because the first stretch is still readable; its reason changes (owner,
    /// 2026-12-10). Null in every other case: the ordinary lines then stand.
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

    /// <summary>The first line under <c>Use Quad9</c> when Quad9 already answers through the router.</summary>
    public const string UseQuad9WhenQuad9AlreadyAnswers =
        "Quad9 already answers through your router. Set here too, it stays if the router changes, and lookups leave this PC encrypted.";

    private static LookupPathLine DescribeOwnConnection(HomeEvidenceRow row, string heading, bool hasInternetAccess, Quad9TestReport? testReport, bool isTestRunning)
    {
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
            return new LookupPathLine(heading, [fromThisPc], [new PathStop(row.ProviderLabel, kind)]);
        }

        PathStretchMark beyond = isTestRunning ? PathStretchMark.NotKnown : testReport?.Outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps or Quad9TestOutcome.AnsweredOverDnsOverTls or Quad9TestOutcome.AnsweredOverDnsCrypt => PathStretchMark.Encrypted,
            Quad9TestOutcome.AnsweredOverPlainDns => PathStretchMark.Readable,
            _ => PathStretchMark.NotKnown,
        };
        PathStop dnsService = isTestRunning || testReport is null ? new PathStop("Not known", PathStopKind.NotKnown)
            : testReport.Outcome is Quad9TestOutcome.AnotherServiceAnswered or Quad9TestOutcome.NoResult
                ? testReport.NameTheDnsServiceGivesItself is string name
                    ? new PathStop(testReport.ProviderOfThatName ?? name, PathStopKind.DnsService)
                    : new PathStop("Not known", PathStopKind.NotKnown)
                : new PathStop("Quad9", PathStopKind.DnsService);
        return new LookupPathLine(heading, [fromThisPc, beyond], [new PathStop(row.ProviderLabel, PathStopKind.LocalNetwork), dnsService]);
    }

    private static string DescribeSentence(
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
            return "Not checked without Internet access.";
        }

        LookupPathLine? ownLine = ownRows.Count == 0 ? null : lines[vpnAskedFirst is not null || isRuleAskedFirst ? 1 : 0];
        HomeEvidenceRow? ownRow = ownRows.FirstOrDefault();

        if (vpnAskedFirst is not null)
        {
            // Asked next is what Microsoft's order supports behind the preferred interface.
            string first = "Inside the VPN first, which DNS Guardian cannot see into.";
            return ownLine is null || ownRow is null ? first : $"{first} If it does not answer, lookups {DescribeHowLookupsLeave(ownLine, ownRow)}.";
        }

        if (isRuleAskedFirst)
        {
            // Nothing is said of when your own connection is asked: Microsoft's page
            // does not say what Windows does when a rule's servers do not answer.
            return $"Sent by a rule to {homeSummary.WhereTheRuleForEveryNameSends} first, which DNS Guardian cannot see into.";
        }

        if (ownLine is null || ownRow is null)
        {
            return "No connection with DNS servers was found.";
        }

        if (ownLine.Stops.Count == 1)
        {
            string provider = ownLine.Stops[0].Label;
            return ownLine.Stretches[0] switch
            {
                PathStretchMark.Encrypted => $"Encrypted from this PC all the way to {provider}.",
                PathStretchMark.EncryptedWithFallback => $"Encrypted from this PC to {provider}, unless Windows falls back to unencrypted DNS.",
                PathStretchMark.Readable => ownLine.Stops[0].Kind == PathStopKind.DnsService
                    ? $"Readable from this PC all the way to {provider}."
                    : "Readable from this PC to a DNS server that is not recognized.",
                _ => "How lookups leave this PC could not be confirmed.",
            };
        }

        // A first stop on the local network. What lies beyond it comes from the test.
        string stop = DescribeLocalStop(ownRow);
        string asFarAsTheStop = ownLine.Stretches[0] switch
        {
            PathStretchMark.Encrypted => $"Encrypted from this PC as far as {stop}.",
            PathStretchMark.EncryptedWithFallback => $"Encrypted from this PC as far as {stop}, unless Windows falls back to unencrypted DNS.",
            PathStretchMark.Readable => $"Readable on your network as far as {stop}.",
            _ => $"As far as {stop}, not known.",
        };
        string beyond = testReport?.Outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps or Quad9TestOutcome.AnsweredOverDnsOverTls or Quad9TestOutcome.AnsweredOverDnsCrypt =>
                $"Encrypted from there to Quad9, as Quad9 reported at {testedAt}.",
            Quad9TestOutcome.AnsweredOverPlainDns => $"Readable from there to Quad9, as Quad9 reported at {testedAt}.",
            Quad9TestOutcome.AnsweredNotRecognized => $"Beyond it Quad9 answers, as Quad9 reported at {testedAt}; how lookups reach it is not known.",
            Quad9TestOutcome.AnotherServiceAnswered when testReport.NameTheDnsServiceGivesItself is string name =>
                testReport.ProviderOfThatName is string provider
                    ? $"Beyond it, the DNS service names itself {name} ({provider}); how lookups reach it is not known."
                    : $"Beyond it, the DNS service names itself {name}; how lookups reach it is not known.",
            _ => "Beyond it, not known.",
        };
        return $"{asFarAsTheStop} {beyond}";
    }

    /// <summary>How lookups leave this PC on the person's own connection, for the sentence behind a VPN.</summary>
    private static string DescribeHowLookupsLeave(LookupPathLine ownLine, HomeEvidenceRow ownRow)
    {
        if (ownLine.Stops.Count > 1)
        {
            string stop = DescribeLocalStop(ownRow);
            return ownLine.Stretches[0] switch
            {
                PathStretchMark.Encrypted => $"go encrypted as far as {stop}",
                PathStretchMark.EncryptedWithFallback => $"go encrypted as far as {stop}, unless Windows falls back",
                PathStretchMark.Readable => $"leave this PC readable as far as {stop}",
                _ => $"go to {stop}, not known how",
            };
        }

        string provider = ownLine.Stops[0].Label;
        return ownLine.Stretches[0] switch
        {
            PathStretchMark.Encrypted => $"go encrypted to {provider}",
            PathStretchMark.EncryptedWithFallback => $"go encrypted to {provider}, unless Windows falls back",
            PathStretchMark.Readable => ownLine.Stops[0].Kind == PathStopKind.DnsService ? $"leave this PC readable to {provider}" : "leave this PC readable",
            _ => "leave this PC in a way that could not be confirmed",
        };
    }

    private static string DescribeLocalStop(HomeEvidenceRow ownRow)
    {
        return ownRow.ProviderLabel.StartsWith("Your router", StringComparison.Ordinal) ? "the router" : "the server on your network";
    }

    private static string Capitalize(string text)
    {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
