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

    /// <summary>
    /// Quad9's test, which will tell, is running or still to be made. A small turning
    /// ring on a grey dashed line: not a finding, and so not the question mark of
    /// <see cref="NotKnown"/> (owner, 2026-12-13, decision 145).
    /// </summary>
    BeingChecked = 7,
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

    /// <summary>Quad9's test is running or still to be made. A turning ring in place of the plate.</summary>
    BeingChecked = 5,
}

/// <summary>What stands at a stop of the path.</summary>
public enum PathStopKind
{
    /// <summary>The router, or another DNS server on the local network, that answers lookups: they are handed over there.</summary>
    LocalNetwork = 0,

    /// <summary>A DNS service, named.</summary>
    DnsService = 1,

    /// <summary>The DNS service is not known.</summary>
    NotKnown = 2,

    /// <summary>
    /// The first stop on the network where no DNS server is on it: the router, or the
    /// network the connection leads to. It answers no lookup and passes them on to the
    /// DNS service Windows holds (owner, 2026-12-13).
    /// </summary>
    OnTheWay = 3,

    /// <summary>The DNS service at the end while Quad9's test, which will name it, is running or still to be made.</summary>
    BeingChecked = 4,
}

/// <summary>Which picture and words the first stop on the network has.</summary>
public enum PathStopPlace
{
    /// <summary>"Your router": the connection's default gateway.</summary>
    Router = 0,

    /// <summary>"A DNS server on your network": a DNS server at a local address that is not the default gateway.</summary>
    DnsServerOnTheNetwork = 1,

    /// <summary>"This network": no gateway at a private or link-local address to call the router.</summary>
    ThisNetwork = 2,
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

    /// <summary>For the first stop on the network, which it is; null for the DNS service at the end.</summary>
    public PathStopPlace? Place { get; init; }

    /// <summary>
    /// What the first stop on the network does with these lookups, as the rest of a
    /// sentence ("passes these lookups on and cannot read them"), for the hover text
    /// and the spoken description; null where nothing is known or for the DNS service.
    /// </summary>
    public string? WhatItDoes { get; init; }

    /// <summary>
    /// The stop as it is said inside a sentence, where <see cref="Label"/> would read
    /// badly there: "your router" for "Your router", "a DNS service that is not known"
    /// for "Not known". Null where the label is a name and is said as it stands.
    /// </summary>
    public string? SpokenLabel { get; init; }
}

/// <summary>One row of the strip: one way a lookup can go, from a connection, a stretch to each stop in turn.</summary>
/// <param name="StartLabel">
/// What the row starts with: a connection's name ("Ethernet 2"), a VPN's device as
/// Windows names it ("WireGuard Tunnel"), or "Rule for every name".
/// </param>
/// <param name="StartCategory">The kind of connection the row starts with, for its icon; null for a rule for every name.</param>
/// <param name="OrderNumber">
/// The number the strip's sentence calls the row by: 1, 2, 3 by interface metric, the
/// lowest first, as HomeSummary numbers the connections; 1 for a rule for every name
/// or a VPN such a rule sends every name to. Null for rows that share a metric, rows
/// beside a rule, a single row, and a row the sentence does not speak of.
/// Null for a single row and for a row the sentence does not speak of.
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

    /// <summary>
    /// The mark at the end of the row. It follows from the last stretch: how the lookup
    /// arrives. An end that is being checked turns, whatever the stretch before it is:
    /// behind a VPN the stretch keeps its pill, which Windows' settings give.
    /// </summary>
    public PathEndMark EndMark => Stops[^1].Kind == PathStopKind.BeingChecked ? PathEndMark.BeingChecked : Stretches[^1] switch
    {
        PathStretchMark.Encrypted => PathEndMark.Encrypted,
        PathStretchMark.EncryptedWithFallback => PathEndMark.EncryptedWithFallback,
        PathStretchMark.Readable => PathEndMark.PlainDns,
        // Also behind a tunnel that encrypts: that says nothing about what happens
        // beyond the tunnel.
        PathStretchMark.InsideVpn or PathStretchMark.InsideEncryptingVpn or PathStretchMark.ByRule => PathEndMark.NotSeenInto,
        PathStretchMark.BeingChecked => PathEndMark.BeingChecked,
        _ => PathEndMark.NotKnown,
    };

    /// <summary>
    /// The row in words, for a screen reader: nothing is conveyed by the drawing alone.
    /// The row's number is not spoken: the strip's spoken explainer names the rows in
    /// place of their numbers.
    /// </summary>
    public string SpokenSentence
    {
        get
        {
            // Nothing known of any stretch, as without Internet access: said once and
            // plainly, in place of "not known how to …, then not known how to …".
            if (Stretches.All(mark => mark == PathStretchMark.NotKnown))
            {
                return $"{StartLabel}: how lookups travel is not known.";
            }

            List<string> parts = [];
            int lastStretchWithFallback = -1;
            for (int index = 0; index < Stops.Count; index++)
            {
                PathStop stop = Stops[index];
                string where = stop.SpokenLabel ?? stop.Label;

                // The possible fallback is said once, after the last stretch it applies
                // to, and not inside each part of the sentence.
                string? whatItDoes = stop.WhatItDoes == LookupPathDescriber.PassesOnAndCannotReadUnlessWindowsFallsBack
                    ? LookupPathDescriber.PassesOnAndCannotRead
                    : stop.WhatItDoes;
                string whatTheStopDoes = whatItDoes is null ? string.Empty : $", which {whatItDoes}";
                string part = Stretches[index] switch
                {
                    PathStretchMark.Encrypted or PathStretchMark.EncryptedWithFallback => $"encrypted to {where}{whatTheStopDoes}",
                    PathStretchMark.Readable => $"readable by others to {where}{whatTheStopDoes}",
                    PathStretchMark.InsideVpn => $"inside the VPN to {where}",
                    PathStretchMark.InsideEncryptingVpn => $"encrypted inside the VPN to {where}",
                    PathStretchMark.ByRule => $"by the rule to {where}",

                    // Beyond a stop that answers, with nothing to tell how lookups go on,
                    // or nothing yet.
                    _ => stop.Kind is PathStopKind.NotKnown or PathStopKind.BeingChecked ? $"on to {where}" : $"on to {where}, though how is not known",
                };
                if (Stretches[index] == PathStretchMark.EncryptedWithFallback)
                {
                    lastStretchWithFallback = index;
                }

                parts.Add(part);
            }

            if (lastStretchWithFallback >= 0)
            {
                parts[lastStretchWithFallback] += ", unless Windows falls back to unencrypted DNS";
            }

            return $"{StartLabel}: {string.Join(", then ", parts)}.";
        }
    }
}

/// <summary>The strip on Home: the path a lookup takes, as rows and as a short explainer.</summary>
/// <param name="Lines">The rows shown, the one whose answers Windows uses first. At most <see cref="MostLinesShown"/>.</param>
/// <param name="LinesNotShown">How many more ways there are; they are on Details.</param>
/// <param name="Explainer">The short sentences at the bottom of the card, each on a line of its own.</param>
/// <param name="SpokenExplainer">
/// What a screen reader is told after the rows' own sentences: only what those
/// sentences do not already say, with the rows' names in place of their numbers.
/// Empty where the rows say it all.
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

    /// <summary>
    /// What the strip says while Quad9's test is running or still to be made: under
    /// the turning ring at the end of the row, and to a screen reader after the row.
    /// </summary>
    public const string AskingQuad9 = "Asking Quad9…";

    /// <summary>The second sentence under the drawing while the test is still to answer, after what is known of the first stretch.</summary>
    public const string AskingQuad9WhereLookupsGoFromThere = "Asking Quad9 where lookups go from there.";

    /// <summary>The same for a VPN that is asked first, after what is known of the VPN.</summary>
    public const string AskingQuad9WhatLiesBeyondTheVpn = "Asking Quad9 what lies beyond it.";

    /// <summary>The explainer as one piece of text.</summary>
    public string Sentence => string.Join(" ", Explainer);

    /// <summary>
    /// Under a path whose first row is readable on its first stretch: who can record each
    /// name there, as a sentence of its own under the explainer (decision 178). Empty for
    /// any other path. It says who is on the stretch, which is true of any unencrypted
    /// lookup, and nothing of what any of them does.
    /// </summary>
    public string WhoCanRecordEachName
    {
        get
        {
            if (Lines.Count == 0 || Lines[0].Stretches[0] != PathStretchMark.Readable)
            {
                return string.Empty;
            }

            LookupPathLine first = Lines[0];
            if (first.Stops[0].Kind == PathStopKind.LocalNetwork)
            {
                return "Anyone on this network can record each name.";
            }

            PathStop end = first.Stops[^1];
            return end.Kind == PathStopKind.DnsService
                ? $"Anyone on the way to {end.Label} can record each name."
                : "Anyone on the way can record each name.";
        }
    }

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
/// comes from Quad9's test, and only for the way whose answer Windows uses, which is
/// the way the test's answer came. What comes from the test is said with "as Quad9
/// reported at {time}". While the test is running or still to be made, that stretch
/// and the end of the row are "being checked"; "not known" is said only once a test
/// has answered and left it open, or where no test is made.
/// </para>
/// <para>
/// Only what was measured on Windows 11 with two ordinary connections is claimed
/// (owner, 2026-12-27): Windows sends a lookup to the DNS servers of both at the same
/// moment and uses the answer of the one with the lower interface metric, unless that
/// one says the name does not exist or does not answer; a name-resolution rule sends
/// the names it covers to its own servers alone. So the connection with the lowest
/// interface metric is 1 and the rows behind it, numbered by metric while no two share
/// one, are ones Windows "may" ask at the same time: a VPN can keep lookups from leaving any other way, and DNS Guardian
/// cannot see whether it does. A rule for every name is 1, as is a VPN such a rule
/// sends every name to, and the rows beside them carry no number.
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
    private static List<string> DescribeVpnAskedFirst(HomeEvidenceRow vpnAskedFirst, Quad9TestReport? testReport, string testedAt, string whenNothingMoreIsKnown, bool isBeingChecked)
    {
        // Until the test has answered: what is true whatever it answers, and that
        // Quad9 is being asked. "Beyond it, DNS Guardian cannot see" is a finding.
        if (isBeingChecked)
        {
            return
            [
                vpnAskedFirst.IsTunnelThatAlwaysEncrypts ? WireGuardEncryptsWhatGoesThroughIt : whenNothingMoreIsKnown,
                LookupPathStrip.AskingQuad9WhatLiesBeyondTheVpn,
            ];
        }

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

    /// <summary>The explainer's line about a VPN that stands alone on the strip and that the app knows nothing more about.</summary>
    private const string InsideTheVpn = "Inside the VPN, which DNS Guardian cannot see into.";

    /// <summary>What a screen reader is told lies beyond a tunnel that always encrypts, when nothing is known of it.</summary>
    public const string CannotSeeBeyondTheVpn = "Beyond the VPN, DNS Guardian cannot see.";

    /// <summary>
    /// The same as <see cref="DescribeVpnAskedFirst"/> for a screen reader, after the
    /// VPN's row has been read as a sentence. That sentence already says "encrypted
    /// inside the VPN" for a tunnel that always encrypts, so "WireGuard encrypts what
    /// goes through it" is not said again.
    /// </summary>
    private static List<string> DescribeVpnAskedFirstForAScreenReader(HomeEvidenceRow vpnAskedFirst, Quad9TestReport? testReport, string testedAt, string whenNothingMoreIsKnown, bool isBeingChecked)
    {
        // The row's own sentence ends "…to a DNS service that is being checked."
        if (isBeingChecked)
        {
            return vpnAskedFirst.IsTunnelThatAlwaysEncrypts
                ? [LookupPathStrip.AskingQuad9]
                : [whenNothingMoreIsKnown, LookupPathStrip.AskingQuad9];
        }

        if (testReport?.Outcome == Quad9TestOutcome.AnsweredOverPlainDns)
        {
            return vpnAskedFirst.IsTunnelThatAlwaysEncrypts
                ? [DescribeBeyondTheTunnel(testedAt)]
                : [CannotSeeInsideThisVpn, DescribeBeyondTheTunnel(testedAt)];
        }

        return [vpnAskedFirst.IsTunnelThatAlwaysEncrypts ? CannotSeeBeyondTheVpn : whenNothingMoreIsKnown];
    }

    /// <summary>Describes the strip.</summary>
    /// <param name="homeSummary">What Home says about the observation.</param>
    /// <param name="testReport">The result of Quad9's test made for this observation, or null when there is none.</param>
    /// <param name="testedAt">When that test was made, in the words of the clock ("11:17 AM"). Ignored without a result.</param>
    /// <param name="isTestPending">True while a test for this observation is running or still to be made.</param>
    public static LookupPathStrip Describe(HomeSummary homeSummary, Quad9TestReport? testReport, string testedAt, bool isTestPending)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);

        if (homeSummary.State is null)
        {
            return new LookupPathStrip([], 0, [], string.Empty);
        }

        bool hasInternetAccess = homeSummary.State != DnsProtectionState.NoInternet;
        HomeEvidenceRow? vpnAskedFirst = homeSummary.EvidenceRows.FirstOrDefault(row => row.IsVpnAskedFirst);
        bool isRuleAskedFirst = vpnAskedFirst is null && homeSummary.WhereTheRuleForEveryNameSends is not null;

        // The connection with the lowest interface metric is the row Windows prefers,
        // and Quad9's test went the way that row's lookups go. Unnumbered rows keep
        // the order Home gave them.
        List<HomeEvidenceRow> ownRows = homeSummary.EvidenceRows
            .Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet)
            .Select((row, index) => (row, index))
            .OrderBy(entry => entry.row.PreferencePlace ?? int.MaxValue)
            .ThenBy(entry => entry.index)
            .Select(entry => entry.row)
            .ToList();

        // A VPN that is asked only for some names carries no ordinary lookups: no row.
        List<HomeEvidenceRow> otherVpnRows = homeSummary.EvidenceRows
            .Where(row => row.Group == HomeConnectionGroup.VpnOrVirtualNetwork && row.LookupsTag.Length == 0)
            .ToList();

        // Windows uses the answer that came the way it prefers. The test's result says
        // something about that way only.
        bool didQuad9Answer = testReport?.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt
            or Quad9TestOutcome.AnsweredOverPlainDns
            or Quad9TestOutcome.AnsweredNotRecognized;

        // The test's lookup goes through a VPN that is asked first, and its answer can
        // put Quad9 at the end of the VPN's row. Until it has answered, that end is
        // being checked, as the end of a row behind a router is (owner, 2026-12-14).
        bool isTheVpnAskedFirstBeingChecked = isTestPending && hasInternetAccess && vpnAskedFirst is not null;

        // A number only where there is more than one row, and only for the rows the
        // strip's sentence speaks of.
        bool hasOwnRows = ownRows.Count > 0;
        bool hasSeveralRows = (vpnAskedFirst is not null || isRuleAskedFirst ? 1 : 0) + ownRows.Count + otherVpnRows.Count > 1;

        List<LookupPathLine> lines = [];
        if (vpnAskedFirst is not null)
        {
            lines.Add(new LookupPathLine(
                homeSummary.DescribeVpnOnHome(vpnAskedFirst),
                vpnAskedFirst.Category,
                hasOwnRows ? vpnAskedFirst.PreferencePlace : null,
                [DescribeVpnStretch(vpnAskedFirst)],
                [isTheVpnAskedFirstBeingChecked
                    ? new PathStop(LookupPathStrip.AskingQuad9, PathStopKind.BeingChecked) { SpokenLabel = "a DNS service that is being checked", HoverText = AskingQuad9WhichDnsServiceAnswersBeyondTheVpn }
                    : didQuad9Answer
                    ? new PathStop("Quad9", PathStopKind.DnsService) { HoverText = DescribeQuad9AnsweredATest(testedAt) }
                    : new PathStop("Its own DNS", PathStopKind.DnsService) { SpokenLabel = "its own DNS", HoverText = DescribeProviderAndItsAddresses("Its own DNS", vpnAskedFirst) }])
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
                [new PathStop(Capitalize(homeSummary.WhereTheRuleForEveryNameSends!), PathStopKind.DnsService) { SpokenLabel = homeSummary.WhereTheRuleForEveryNameSends }]));
        }

        bool isOwnConnectionAskedFirst = vpnAskedFirst is null && !isRuleAskedFirst;
        for (int index = 0; index < ownRows.Count; index++)
        {
            HomeEvidenceRow row = ownRows[index];

            // Beside a rule, or a VPN a rule sends every name to, your own connection
            // carries no number: a rule was measured to send the names it covers to its
            // own servers alone (HomeSummary numbers by interface metric and knows this).
            int? orderNumber = row.PreferencePlace;
            bool isTheWayTheTestTook = isOwnConnectionAskedFirst && index == 0;
            lines.Add(DescribeOwnConnection(row, orderNumber, hasInternetAccess, homeSummary.IsOrganizationLikely, isTheWayTheTestTook ? testReport : null, isTheWayTheTestTook && isTestPending, testedAt));
        }

        foreach (HomeEvidenceRow row in otherVpnRows)
        {
            lines.Add(new LookupPathLine(
                homeSummary.DescribeVpnOnHome(row),
                row.Category,
                row.PreferencePlace,
                [DescribeVpnStretch(row)],
                [new PathStop("Its own DNS", PathStopKind.DnsService) { SpokenLabel = "its own DNS", HoverText = DescribeProviderAndItsAddresses("Its own DNS", row) }])
            {
                StartHoverText = DescribeVpnAtTheStart(row),
            });
        }

        // Numbered rows first, in their order; the rest keep theirs.
        lines = lines
            .Select((line, index) => (line, index))
            .OrderBy(entry => entry.line.OrderNumber ?? int.MaxValue)
            .ThenBy(entry => entry.index)
            .Select(entry => entry.line)
            .ToList();

        // Without Internet access and without one connection to draw, there is no
        // path, and nothing to say of one: Home then shows its card Details in the
        // path's place. The sentence "Not checked without Internet access." stood
        // there alone under an empty drawing, with every adapter off (acceptance run
        // on build 0.1.1197.0, draft 43).
        if (lines.Count == 0 && !hasInternetAccess)
        {
            return new LookupPathStrip([], 0, [], string.Empty);
        }

        List<LookupPathLine> linesShown = lines.Take(LookupPathStrip.MostLinesShown).ToList();
        List<string> explainer;
        string spokenExplainer;
        if (linesShown.Any(line => line.OrderNumber is not null))
        {
            (explainer, spokenExplainer) = DescribeNumberedRows(linesShown, vpnAskedFirst, isRuleAskedFirst, hasInternetAccess, isTestPending ? null : testReport, testedAt, isTheVpnAskedFirstBeingChecked);
            if (vpnAskedFirst is null && !isRuleAskedFirst && hasInternetAccess)
            {
                // Your own connection is 1: what is known of its path follows the
                // numbers, as it does where no row is numbered. A screen reader has the
                // row's own sentence for that, unless the test is still being asked.
                explainer.AddRange(DescribeSentences(homeSummary, vpnAskedFirst, isRuleAskedFirst, ownRows, lines, testReport, testedAt, hasInternetAccess, isTheVpnAskedFirstBeingChecked));
                if (lines[0].Stops[^1].Kind == PathStopKind.BeingChecked)
                {
                    spokenExplainer = $"{spokenExplainer} {LookupPathStrip.AskingQuad9}";
                }
            }
        }
        else
        {
            // The test is waited for only where its answer changes what the strip
            // says: behind a first stop on the local network, and for a VPN that
            // stands alone. Where the DNS servers set on this PC are a provider's, or a
            // rule sends every name, Windows' settings say all there is to say here,
            // and nothing waits.
            bool isTheEndOfTheOwnRowBeingChecked = lines.Count > 0 && isOwnConnectionAskedFirst && lines[0].Stops[^1].Kind == PathStopKind.BeingChecked;
            bool isAskingQuad9 = isTheEndOfTheOwnRowBeingChecked || isTheVpnAskedFirstBeingChecked;
            explainer = DescribeSentences(homeSummary, vpnAskedFirst, isRuleAskedFirst, ownRows, lines, testReport, testedAt, hasInternetAccess, isTheVpnAskedFirstBeingChecked);

            // A screen reader reads each row as a sentence and then the explainer.
            // Where the first row is the person's own connection, the explainer says
            // again what that row's sentence has just said, stretch by stretch
            // ("…then encrypted to Quad9. Readable as far as your router. Encrypted
            // from there to Quad9."; acceptance run on build 0.1.1168.0), so it is
            // not read there. It is still read where it adds something: while Quad9
            // is being asked, without Internet access, and for a VPN or a rule.
            bool doTheRowsSayItAll = !isAskingQuad9 && hasInternetAccess && isOwnConnectionAskedFirst && ownRows.Count > 0;
            spokenExplainer = doTheRowsSayItAll ? string.Empty
                : isTheEndOfTheOwnRowBeingChecked ? LookupPathStrip.AskingQuad9
                : hasInternetAccess && vpnAskedFirst is not null
                    ? string.Join(" ", DescribeVpnAskedFirstForAScreenReader(vpnAskedFirst, testReport, testedAt, InsideTheVpn, isTheVpnAskedFirstBeingChecked))
                    : string.Join(" ", explainer);
        }

        // One row, the person's own connection, encrypted all the way to a provider:
        // the sentence would only repeat the header ("Lookups go to Quad9,
        // encrypted."), so it is not shown, and not read: the row's own words say it.
        IReadOnlyList<string> explainerInPlaceOfTheDrawing = [];
        bool doesTheSentenceOnlyRepeatTheHeader = hasInternetAccess
            && isOwnConnectionAskedFirst
            && lines.Count == 1
            && ownRows.Count == 1
            && lines[0] is { } onlyLine
            && onlyLine.Stops[0].Kind == PathStopKind.OnTheWay
            && onlyLine.Stretches[0] == PathStretchMark.Encrypted;
        if (doesTheSentenceOnlyRepeatTheHeader)
        {
            explainerInPlaceOfTheDrawing = DescribeSentences(homeSummary, vpnAskedFirst, isRuleAskedFirst, ownRows, lines, testReport, testedAt, hasInternetAccess, isTheVpnAskedFirstBeingChecked);
            explainer = [];
            spokenExplainer = string.Empty;
        }

        return new LookupPathStrip(linesShown, Math.Max(0, lines.Count - LookupPathStrip.MostLinesShown), explainer, spokenExplainer)
        {
            ExplainerInPlaceOfTheDrawing = explainerInPlaceOfTheDrawing,
        };
    }

    /// <summary>
    /// The reason on Home's card with <c>Secure my DNS</c> when Quad9 already answers through the router:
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
        if (!isApplicable)
        {
            return null;
        }

        // "Your router" only where the DNS server is the connection's default gateway.
        return ownConnectionAskedFirst!.FirstStop == HomeFirstStopKind.RouterAnswers && !homeSummary.IsOrganizationLikely
            ? UseQuad9WhenQuad9AlreadyAnswers
            : UseQuad9WhenQuad9AlreadyAnswersThroughADnsServer;
    }

    /// <summary>The reason on the card with <c>Secure my DNS</c> when Quad9 already answers through the router. It names Quad9 because the button does not (owner decision, 2026-12-22).</summary>
    public const string UseQuad9WhenQuad9AlreadyAnswers =
        "Sets Quad9 on this PC, so lookups are encrypted as they leave it, even if the router changes. Windows asks you first, and you can undo it.";

    /// <summary>The same reason where the DNS server on the network is not the router.</summary>
    public const string UseQuad9WhenQuad9AlreadyAnswersThroughADnsServer =
        "Sets Quad9 on this PC, so lookups are encrypted as they leave it, even if that server changes. Windows asks you first, and you can undo it.";

    /// <summary>The first stop's label where it is the connection's default gateway.</summary>
    public const string YourRouter = "Your router";

    /// <summary>The first stop's label where a DNS server at a local address is not the default gateway.</summary>
    public const string ADnsServerOnYourNetwork = "A DNS server on your network";

    /// <summary>The first stop's label where lookups go straight to a provider and nothing on the way can be called the router.</summary>
    public const string ThisNetwork = "This network";

    /// <summary>What a stop does that only passes encrypted lookups on.</summary>
    public const string PassesOnAndCannotRead = "passes these lookups on and cannot read them";

    /// <summary>The same where Windows may fall back to unencrypted DNS: then the stop could read them.</summary>
    public const string PassesOnAndCannotReadUnlessWindowsFallsBack = "passes these lookups on and cannot read them, unless Windows falls back to unencrypted DNS";

    /// <summary>What a stop does that passes unencrypted lookups on.</summary>
    public const string PassesOnAndCanRead = "passes these lookups on and can read them";

    /// <summary>What a DNS server on the network does: it answers, and asks a DNS service in its turn.</summary>
    public const string AnswersAndPassesOn = "answers these lookups and passes them on";

    /// <summary>
    /// The row of one of the person's own connections: always the connection, the
    /// first stop on the network, and the DNS service, with a mark on each of the two
    /// stretches (owner, 2026-12-13). The shape no longer changes with the state.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Where a DNS server is on the local network, it is the stop: it answers, and
    /// what lies beyond it Windows does not know, so that stretch comes from Quad9's
    /// test or is "not known", as before.
    /// </para>
    /// <para>
    /// Where none is, lookups go straight to the servers Windows holds, and the stop
    /// is what they pass on the way: the router, or the network. Windows' setting then
    /// covers the whole way, so both stretches carry the same mark, and the stop is
    /// said to pass the lookups on and to be able to read them or not.
    /// </para>
    /// <para>
    /// Where an organization likely runs the PC nothing is called "your router", as
    /// on the rest of Home: the stop is then a DNS server on the network, or the network.
    /// </para>
    /// </remarks>
    private static LookupPathLine DescribeOwnConnection(HomeEvidenceRow row, int? orderNumber, bool hasInternetAccess, bool isOrganizationLikely, Quad9TestReport? testReport, bool isTestPending, string testedAt)
    {
        string startHoverText = JoinLines(row.ConnectionName, row.AdapterDescription, DescribeHowTheDnsServersWereSet(row, "DNS servers: "));

        PathStretchMark fromThisPc = !hasInternetAccess ? PathStretchMark.NotKnown : row.LineKind switch
        {
            EvidenceLineKind.EncryptionRequired => PathStretchMark.Encrypted,
            EvidenceLineKind.FallbackAllowed => PathStretchMark.EncryptedWithFallback,
            EvidenceLineKind.NotEncrypted => PathStretchMark.Readable,
            _ => PathStretchMark.NotKnown,
        };

        // A row that was not given its first stop (none is, outside tests) is read from
        // what stands at its end alone.
        HomeFirstStopKind firstStop = row.FirstStop != HomeFirstStopKind.None
            ? row.FirstStop
            : row.DestinationKind == HomeDestinationKind.LocalNetwork ? HomeFirstStopKind.DnsServerOnTheNetworkAnswers : HomeFirstStopKind.ThisNetworkPassesOn;
        bool doesTheStopAnswer = firstStop is HomeFirstStopKind.RouterAnswers or HomeFirstStopKind.DnsServerOnTheNetworkAnswers;
        bool isTheStopTheRouter = !isOrganizationLikely && firstStop is HomeFirstStopKind.RouterAnswers or HomeFirstStopKind.RouterPassesOn;
        PathStopPlace place = isTheStopTheRouter ? PathStopPlace.Router
            : doesTheStopAnswer ? PathStopPlace.DnsServerOnTheNetwork : PathStopPlace.ThisNetwork;
        string label = place switch
        {
            PathStopPlace.Router => YourRouter,
            PathStopPlace.DnsServerOnTheNetwork => ADnsServerOnYourNetwork,
            _ => ThisNetwork,
        };

        if (!doesTheStopAnswer)
        {
            // Straight to the servers Windows holds: its setting covers the whole way,
            // so the second stretch is marked as the first.
            string? whatThePassingStopDoes = fromThisPc switch
            {
                PathStretchMark.Encrypted => PassesOnAndCannotRead,
                PathStretchMark.EncryptedWithFallback => PassesOnAndCannotReadUnlessWindowsFallsBack,
                PathStretchMark.Readable => PassesOnAndCanRead,
                _ => null,
            };
            PathStopKind kind = row.DestinationKind == HomeDestinationKind.DnsProvider ? PathStopKind.DnsService : PathStopKind.NotKnown;
            return new LookupPathLine(
                row.ConnectionName,
                row.Category,
                orderNumber,
                [fromThisPc, fromThisPc],
                [
                    new PathStop(label, PathStopKind.OnTheWay)
                    {
                        Place = place,
                        SpokenLabel = SayInsideASentence(label),
                        WhatItDoes = whatThePassingStopDoes,
                        HoverText = JoinLines(DescribeDefaultGatewaysByKind(row), DescribeAsASentence(whatThePassingStopDoes)),
                    },
                    new PathStop(row.ProviderLabel, kind)
                    {
                        SpokenLabel = row.ProviderLabel == "Not recognized" ? "a DNS server that is not recognized" : null,
                        HoverText = DescribeProviderAndItsAddresses(row.ProviderLabel, row),
                    },
                ])
            {
                StartHoverText = startHoverText,
            };
        }

        // A DNS server on the network answers. Quad9's test says something about what
        // lies beyond it only where that server is what Windows asks: with Internet
        // access, and on a connection whose servers are not all a provider's.
        // Until the test has answered, that stretch and the end are being checked,
        // which is not the same as not known.
        bool isBeingChecked = hasInternetAccess && isTestPending && row.DestinationKind == HomeDestinationKind.LocalNetwork;
        bool doesTheTestTellWhatLiesBeyond = hasInternetAccess && !isTestPending && row.DestinationKind == HomeDestinationKind.LocalNetwork;
        PathStretchMark beyond = isBeingChecked ? PathStretchMark.BeingChecked : !doesTheTestTellWhatLiesBeyond ? PathStretchMark.NotKnown : testReport?.Outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps or Quad9TestOutcome.AnsweredOverDnsOverTls or Quad9TestOutcome.AnsweredOverDnsCrypt => PathStretchMark.Encrypted,
            Quad9TestOutcome.AnsweredOverPlainDns => PathStretchMark.Readable,
            _ => PathStretchMark.NotKnown,
        };
        // Behind a stop on the local network Windows holds no address of the DNS
        // service: the end is known from Quad9's test or from what the service names
        // itself, and the hover text says so and gives no address.
        PathStop notKnown = new("Not known", PathStopKind.NotKnown) { SpokenLabel = "a DNS service that is not known", HoverText = NotKnownFromThisPc };
        PathStop dnsService = !hasInternetAccess
            ? new PathStop(row.ProviderLabel, PathStopKind.NotKnown) { HoverText = DescribeProviderAndItsAddresses(row.ProviderLabel, row) }
            : isBeingChecked ? new PathStop(LookupPathStrip.AskingQuad9, PathStopKind.BeingChecked) { SpokenLabel = "a DNS service that is being checked", HoverText = AskingQuad9WhichDnsServiceAnswers }
            : !doesTheTestTellWhatLiesBeyond || testReport is null ? notKnown
            : testReport.Outcome is Quad9TestOutcome.AnotherServiceAnswered or Quad9TestOutcome.NoResult
                ? testReport.NameTheDnsServiceGivesItself is string name
                    ? new PathStop(testReport.ProviderOfThatName ?? name, PathStopKind.DnsService) { HoverText = DescribeNamedItself(name, testReport.ProviderOfThatName, testedAt) }
                    : notKnown
                : new PathStop("Quad9", PathStopKind.DnsService) { HoverText = DescribeQuad9AnsweredATest(testedAt) };
        string? whatTheAnsweringStopDoes = hasInternetAccess ? AnswersAndPassesOn : null;
        return new LookupPathLine(
            row.ConnectionName,
            row.Category,
            orderNumber,
            [fromThisPc, beyond],
            [
                new PathStop(label, PathStopKind.LocalNetwork)
                {
                    Place = place,
                    SpokenLabel = SayInsideASentence(label),
                    WhatItDoes = whatTheAnsweringStopDoes,
                    HoverText = JoinLines(
                        DescribeAddressesByKind(row),
                        DescribeHowTheDnsServersWereSet(row, string.Empty),
                        DescribeAsASentence(whatTheAnsweringStopDoes)),
                },
                dnsService,
            ])
        {
            StartHoverText = startHoverText,
        };
    }

    /// <summary>A first stop's label as it is said inside a sentence: "your router", "this network".</summary>
    private static string SayInsideASentence(string label)
    {
        return char.ToLowerInvariant(label[0]) + label[1..];
    }

    /// <summary>What a stop does, as a sentence of its own for a hover text; empty for nothing known.</summary>
    private static string DescribeAsASentence(string? whatTheStopDoes)
    {
        return whatTheStopDoes is null ? string.Empty : $"{Capitalize(whatTheStopDoes)}.";
    }

    /// <summary>The connection's default gateway addresses, a line for each kind that has one.</summary>
    private static string DescribeDefaultGatewaysByKind(HomeEvidenceRow row)
    {
        return JoinLines(
            row.Ipv4DefaultGateways.Count > 0 ? $"{HomeDescriber.Ipv4DefaultGatewayLabel}: {string.Join(", ", row.Ipv4DefaultGateways)}" : string.Empty,
            row.Ipv6DefaultGateways.Count > 0 ? $"{HomeDescriber.Ipv6DefaultGatewayLabel}: {string.Join(", ", row.Ipv6DefaultGateways)}" : string.Empty);
    }

    /// <summary>The hover text of an end that is being checked.</summary>
    public const string AskingQuad9WhichDnsServiceAnswers = "DNS Guardian is asking Quad9 whether it answers behind this stop.";

    /// <summary>The same at the end of the row of a VPN that is asked first.</summary>
    public const string AskingQuad9WhichDnsServiceAnswersBeyondTheVpn = "DNS Guardian is asking Quad9 whether it answers beyond this VPN.";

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
    /// reader with the rows' names in place of the numbers. It says which answer
    /// Windows uses, not an order of asking: Windows was measured to ask the DNS servers
    /// of both connections at the same moment (owner, 2026-12-27).
    /// </summary>
    private static (List<string> Explainer, string SpokenExplainer) DescribeNumberedRows(
        List<LookupPathLine> lines,
        HomeEvidenceRow? vpnAskedFirst,
        bool isRuleAskedFirst,
        bool hasInternetAccess,
        Quad9TestReport? testReport,
        string testedAt,
        bool isTheVpnAskedFirstBeingChecked)
    {
        LookupPathLine first = lines.First(line => line.OrderNumber == 1);
        List<LookupPathLine> numberedBehindTheFirst = lines.Where(line => line.OrderNumber > 1).OrderBy(line => line.OrderNumber).ToList();

        List<string> explainer = [];
        List<string> spoken = [];
        if (isRuleAskedFirst)
        {
            // A rule for every name sends lookups to its servers alone.
            explainer.Add("1 is asked instead of your connections' own DNS servers.");
            spoken.Add($"The {char.ToLowerInvariant(first.StartLabel[0])}{first.StartLabel[1..]} is asked instead of your connections' own DNS servers.");
        }
        else if (vpnAskedFirst?.LookupsTag == HomeEvidenceRow.AskedForEveryNameTag)
        {
            explainer.Add("A rule sends every name to 1.");
            spoken.Add($"A rule sends every name to {first.StartLabel}.");
        }
        else
        {
            // "May": a VPN can keep lookups from leaving any other way, and DNS
            // Guardian cannot see whether it does. Rows that share a metric carry no
            // number and are "the others".
            string numbersAsked = numberedBehindTheFirst.Count == 0
                ? "the others"
                : JoinNumbers(numberedBehindTheFirst.Select(line => line.OrderNumber!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList());
            string namesAsked = numberedBehindTheFirst.Count == 0
                ? "the others"
                : JoinNumbers(numberedBehindTheFirst.Select(line => line.StartLabel).ToList());
            explainer.Add($"Windows uses 1's answer if it has one, and may ask {numbersAsked} at the same time.");
            spoken.Add($"Windows uses {first.StartLabel}'s answer if it has one, and may ask {namesAsked} at the same time.");
        }

        if (vpnAskedFirst is not null)
        {
            explainer.AddRange(DescribeVpnAskedFirst(vpnAskedFirst, hasInternetAccess ? testReport : null, testedAt, CannotSeeInsideThisVpn, isTheVpnAskedFirstBeingChecked));
            spoken.AddRange(DescribeVpnAskedFirstForAScreenReader(vpnAskedFirst, hasInternetAccess ? testReport : null, testedAt, CannotSeeInsideThisVpn, isTheVpnAskedFirstBeingChecked));
        }

        if (!hasInternetAccess)
        {
            explainer.Add(NotCheckedWithoutInternetAccess);
            spoken.Add(NotCheckedWithoutInternetAccess);
        }

        return (explainer, string.Join(" ", spoken));
    }

    private static string JoinNumbers(List<string> items)
    {
        return items.Count <= 2
            ? string.Join(" and ", items)
            : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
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
        bool hasInternetAccess,
        bool isTheVpnAskedFirstBeingChecked)
    {
        if (!hasInternetAccess)
        {
            return [NotCheckedWithoutInternetAccess];
        }

        if (vpnAskedFirst is not null)
        {
            // A VPN alone: no connection of the person's own has DNS servers.
            return DescribeVpnAskedFirst(vpnAskedFirst, testReport, testedAt, InsideTheVpn, isTheVpnAskedFirstBeingChecked);
        }

        if (isRuleAskedFirst)
        {
            return [$"Sent by a rule to {homeSummary.WhereTheRuleForEveryNameSends}, which DNS Guardian cannot see into."];
        }

        HomeEvidenceRow? ownRow = ownRows.FirstOrDefault();
        if (ownRow is null)
        {
            return ["No connection with DNS servers was found."];
        }

        // Without a VPN Windows prefers or a rule for every name, the first row is the
        // person's own.
        // Where the first stop only passes lookups on, Windows' setting covers the
        // whole way and the sentence speaks of the whole way, as it did before the
        // stop was drawn: "all the way" is still true with a router in between.
        LookupPathLine ownLine = lines[0];
        if (ownLine.Stops[0].Kind == PathStopKind.OnTheWay)
        {
            PathStop end = ownLine.Stops[^1];
            string provider = end.Label;
            return
            [
                ownLine.Stretches[0] switch
                {
                    PathStretchMark.Encrypted => $"Encrypted from this PC all the way to {provider}.",
                    PathStretchMark.EncryptedWithFallback => $"Encrypted from this PC to {provider}, unless Windows falls back to unencrypted DNS.",
                    PathStretchMark.Readable => end.Kind == PathStopKind.DnsService
                        ? $"Readable from this PC all the way to {provider}."
                        : "Readable from this PC to a DNS server that is not recognized.",
                    _ => "How lookups leave this PC could not be confirmed.",
                },
            ];
        }

        // A first stop on the local network. What lies beyond it comes from the test.
        // One short line (request 17, part D): the time of the test and the name the
        // DNS service gives itself are in the hover text and on Details, not here.
        string stop = ownLine.Stops[0].Place == PathStopPlace.Router ? "your router" : "the DNS server on your network";
        string asFarAsTheStop = ownLine.Stretches[0] switch
        {
            PathStretchMark.Encrypted => $"Encrypted from this PC as far as {stop}.",
            PathStretchMark.EncryptedWithFallback => $"Encrypted from this PC as far as {stop}, unless Windows falls back to unencrypted DNS.",
            PathStretchMark.Readable => $"Readable as far as {stop}.",
            _ => $"As far as {stop}, not known.",
        };
        string beyond = ownLine.Stops[^1].Kind == PathStopKind.BeingChecked ? LookupPathStrip.AskingQuad9WhereLookupsGoFromThere : testReport?.Outcome switch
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
