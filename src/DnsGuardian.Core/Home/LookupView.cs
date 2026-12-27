using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.HostsFile;

namespace DnsGuardian.Core.Home;

/// <summary>Whether the view draws what Windows holds now, or what Secure my DNS would have it hold.</summary>
public enum LookupViewMoment
{
    /// <summary>The settings as Windows holds them.</summary>
    Now = 0,

    /// <summary>What Windows would hold after Secure my DNS: nothing is changed by drawing it.</summary>
    After = 1,
}

/// <summary>What a stop on this PC, before any connection, is.</summary>
public enum LookupViewLeadKind
{
    /// <summary>The app that asks.</summary>
    App = 0,

    /// <summary>Windows itself, which takes the question.</summary>
    Windows = 1,

    /// <summary>The hosts file, which answers its own names with no lookup. Drawn only where it was read.</summary>
    HostsFile = 2,

    /// <summary>Windows' name-resolution rules, which are looked at before a connection is chosen.</summary>
    NameRules = 3,
}

/// <summary>A stop on this PC that every lookup passes before it reaches a connection. Its legs carry no mark: nobody on a network sees them.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Label">The words under it.</param>
/// <param name="HoverText">The text shown when the pointer rests on it, or null.</param>
public sealed record LookupViewLead(LookupViewLeadKind Kind, string Label, string? HoverText);

/// <summary>One way from the name rules to a DNS service: a connection of the person's own, a VPN, or a rule's.</summary>
/// <param name="Line">The way, as Home's strip draws it: same marks, same stops.</param>
/// <param name="ForNames">The names a rule sends here, or empty for the ordinary names every other lookup carries.</param>
public sealed record LookupViewBranch(LookupPathLine Line, IReadOnlyList<string> ForNames)
{
    /// <summary>True for a way that only some names take, by a rule.</summary>
    public bool IsForSomeNames => ForNames.Count > 0;
}

/// <summary>One sentence of the step list, lit when the example reaches the stop it speaks of.</summary>
/// <param name="Text">The sentence.</param>
/// <param name="BranchIndex">The branch whose stop it speaks of, or -1 for a stop on this PC before any branch.</param>
/// <param name="PassIndex">The pass whose dot lights it.</param>
/// <param name="StopIndex">The stop it speaks of: in <see cref="LookupView.Lead"/> where the branch is -1, otherwise in the branch's stops, the connection being 0 and the DNS service the last.</param>
public sealed record LookupViewStep(string Text, int BranchIndex, int PassIndex, int StopIndex);

/// <summary>One lookup the example plays: its name and the branches it travels.</summary>
/// <param name="Name">The name, as it is labelled.</param>
/// <param name="BranchIndexes">The branches it travels to, all at once. Empty where the hosts file answers it, which ends the lookup at that stop.</param>
public sealed record LookupViewPass(string Name, IReadOnlyList<int> BranchIndexes);

/// <summary>
/// The view a page of its own draws: this PC's route a lookup can take, from an app to
/// each DNS service, with the marks Home gives each leg, and the words that say the same
/// to someone who cannot see it.
/// </summary>
public sealed record LookupView(
    string Caption,
    LookupViewMoment Moment,
    IReadOnlyList<LookupViewLead> Lead,
    IReadOnlyList<LookupViewBranch> Branches,
    IReadOnlyList<LookupViewPass> Passes,
    IReadOnlyList<LookupViewStep> Steps,
    IReadOnlyList<string> Notes,
    string WhatIsLeftOut,
    bool CanOfferSecureMyDns)
{
    /// <summary>True when there is no route to draw, as without Internet access and without a connection with DNS servers.</summary>
    public bool IsEmpty => Branches.Count == 0;
}

/// <summary>
/// Builds <see cref="LookupView"/> from what the app already reads: Home's summary and
/// the strip that draws its path (<see cref="LookupPathDescriber"/>), and, for the one
/// stop that is new, the hosts file. Pure and deterministic; it restates settings and
/// detects nothing.
/// </summary>
/// <remarks>
/// Truth rules (owner, 2026-12-27): no firewall stop; no "answer used"; nothing claimed
/// inside or beyond a VPN; colour says encrypted or readable only (the marks are Home's);
/// no alarm words; nothing about Quad9's blocking beyond what was measured on Windows 11
/// with two ordinary connections (DNG-141). The measured rule is Windows' preference, so
/// it is stated as that and never as which service answered a lookup.
/// </remarks>
public static class LookupViewDescriber
{
    /// <summary>The name the example looks up.</summary>
    public const string ExampleName = "example.com";

    /// <summary>The caption under the drawing: the lookup it plays is not one the person made.</summary>
    public const string ExampleCaption = "example.com is an example, not a name you looked up.";

    /// <summary>The note that says what the view does not draw. The hosts file is named only where it is not read.</summary>
    public static string DescribeWhatIsLeftOut(bool isHostsFileRead)
    {
        string hosts = isHostsFileRead ? string.Empty : "the hosts file, ";
        return $"Not drawn: {hosts}Windows' cache, add-on name providers, firewall filters, and browsers that use their own DNS.";
    }

    /// <summary>The first note after the drawing for the After view.</summary>
    public const string AfterWhatItIs = "After Secure my DNS: what Windows would hold. Nothing changes until you press Secure my DNS and approve.";

    /// <summary>The note after the drawing when Secure my DNS would change nothing.</summary>
    public const string AfterChangesNothing = "Secure my DNS would change nothing here.";

    /// <summary>The note that says the change is questioned first where a VPN or an organization may be involved.</summary>
    public const string AfterAsksFirst = "It asks you to confirm first, because a VPN or an organization may be involved.";

    /// <summary>The note about a second connection whose DNS can give an address where Quad9 says a name is blocked. Measured, DNG-141.</summary>
    public const string QuadNineBlockingNeedsEveryConnection =
        "If another connection's DNS gives an address for a name Quad9 blocks, Windows uses that address. Quad9's blocking holds only where every connection that is asked says not found.";

    /// <summary>Builds the view.</summary>
    /// <param name="homeSummary">What Home says about the observation.</param>
    /// <param name="strip">The strip Home draws for it (<see cref="LookupPathDescriber.Describe"/>).</param>
    /// <param name="testedAt">When it was made, as on Home.</param>
    /// <param name="hostsFile">The hosts file as read when the page opened, or null where it was not read.</param>
    /// <param name="moment">Now or After.</param>
    public static LookupView Describe(HomeSummary homeSummary, LookupPathStrip strip, string testedAt, HostsFileReading? hostsFile, LookupViewMoment moment)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);
        ArgumentNullException.ThrowIfNull(strip);

        bool isHostsFileRead = hostsFile is not null;
        string leftOut = DescribeWhatIsLeftOut(isHostsFileRead);
        bool hasRoute = strip.Lines.Count > 0;
        if (!hasRoute)
        {
            return new LookupView(ExampleCaption, moment, [], [], [], [], ["Nothing to draw: no connection with DNS servers was found, or Windows reports no Internet access."], leftOut, CanOfferSecureMyDns: false);
        }

        List<LookupViewBranch> branches = [];
        bool isAnOwnConnectionChanged = false;
        foreach (LookupPathLine line in strip.Lines)
        {
            LookupPathLine shown = moment == LookupViewMoment.After ? AsSecureMyDnsWouldHaveIt(line, homeSummary.OffersUseQuad9) : line;
            branches.Add(new LookupViewBranch(shown, []));
            isAnOwnConnectionChanged |= IsChangedBySecureMyDns(line);
        }

        // A VPN or virtual network that rules send only some names to has no row on
        // Home. Here it is a way of its own, from the name rules, and only for those names.
        foreach (HomeEvidenceRow vpnRow in homeSummary.EvidenceRows.Where(row => row.Group == HomeConnectionGroup.VpnOrVirtualNetwork && row.LookupsTag == HomeEvidenceRow.AskedForSomeNamesTag && row.NamesAskedFor.Count > 0))
        {
            PathStretchMark mark = vpnRow.IsTunnelThatAlwaysEncrypts ? PathStretchMark.InsideEncryptingVpn : PathStretchMark.InsideVpn;
            LookupPathLine ruleLine = new(
                homeSummary.DescribeVpnOnHome(vpnRow),
                vpnRow.Category,
                OrderNumber: null,
                [mark],
                [new PathStop("Its own DNS", PathStopKind.DnsService) { SpokenLabel = "its own DNS" }]);
            branches.Add(new LookupViewBranch(ruleLine, vpnRow.NamesAskedFor));
        }

        // With a rule for every name (a rule of its own, or a VPN that one sends every
        // name to), Windows asks that rule's server instead of the connections' own, as
        // Home says and the measurement found: 130 of 130 such lookups went to it alone.
        // Home's strip puts that way first.
        int? ruleForEveryNameIndex = FindTheWayEveryNameTakes(homeSummary, branches);
        List<int> byRule = [.. Enumerable.Range(0, branches.Count).Where(index => branches[index].IsForSomeNames)];
        List<int> ordinary = ruleForEveryNameIndex is int onlyWay
            ? [onlyWay]
            : [.. Enumerable.Range(0, branches.Count).Where(index => !branches[index].IsForSomeNames)];

        // A rule that sends names to a VPN's own DNS has that VPN's row, not a rule card.
        bool hasRules = byRule.Count > 0 || ruleForEveryNameIndex is not null || homeSummary.OtherNameResolutionRules.Count > 0 || homeSummary.RuleForEveryNameCard is not null;

        // The hosts file is a stop only where it lists a name: Windows' own file lists none.
        HostsFileReading? hostsFileShown = hostsFile is { NameCount: > 0 } ? hostsFile : null;
        List<LookupViewLead> lead =
        [
            new(LookupViewLeadKind.App, "An app", null),
            new(LookupViewLeadKind.Windows, "Windows", null),
        ];
        int hostsStopIndex = -1;
        if (hostsFileShown is not null)
        {
            hostsStopIndex = lead.Count;
            lead.Add(new LookupViewLead(LookupViewLeadKind.HostsFile, "Hosts file", HostsNamesText(hostsFileShown.NameCount)));
        }

        int nameRulesStopIndex = lead.Count;
        lead.Add(new LookupViewLead(LookupViewLeadKind.NameRules, "Name rules", !hasRules ? "No name-resolution rules." : "This PC has name-resolution rules."));

        bool doesTheHostsFileAnswerTheExample = hostsFileShown?.Answers(ExampleName) == true;

        // The example is the first pass, whichever way it goes; each rule for some names
        // then has a pass of its own, with its own name, so the dot never carries one
        // rule's name to another's connection.
        const int ExamplePass = 0;
        List<LookupViewPass> passes = [new LookupViewPass(ExampleName, doesTheHostsFileAnswerTheExample ? [] : ordinary)];
        List<LookupViewStep> steps = [new($"An app asks Windows for {ExampleName}.", -1, ExamplePass, 0)];
        if (hostsFileShown is not null)
        {
            steps.Add(new LookupViewStep(
                DescribeTheHostsFileLookingUp(hostsFileShown.NameCount, doesTheHostsFileAnswerTheExample),
                -1,
                ExamplePass,
                hostsStopIndex));
        }

        if (!doesTheHostsFileAnswerTheExample)
        {
            string nameRulesSentence;
            if (ruleForEveryNameIndex is int everyNameIndex)
            {
                LookupPathLine everyNameLine = branches[everyNameIndex].Line;
                string where = everyNameLine.Stretches[0] == PathStretchMark.ByRule ? everyNameLine.Stops[0].SpokenLabel ?? everyNameLine.Stops[0].Label : everyNameLine.StartLabel;
                nameRulesSentence = $"Windows checks its name rules: one sends every name, {ExampleName} included, to {where}.";
            }
            else
            {
                nameRulesSentence = !hasRules
                    ? "Windows checks its name rules. This PC has none."
                    : byRule.Count > 0
                        ? $"Windows checks its name rules: none lists {ExampleName}."
                        : $"Windows checks its name rules: none sends {ExampleName} anywhere on its own.";
            }

            steps.Add(new LookupViewStep(nameRulesSentence, -1, ExamplePass, nameRulesStopIndex));
            steps.AddRange(DescribeTheOrdinaryWays(branches, ordinary, ruleForEveryNameIndex is not null, testedAt, ExamplePass));
        }

        foreach (int index in byRule)
        {
            LookupViewBranch branch = branches[index];
            int passIndex = passes.Count;
            passes.Add(new LookupViewPass(branch.ForNames[0], [index]));
            steps.Add(new LookupViewStep($"A name rule lists {branch.ForNames[0]}, so Windows sends names under it to the rule's DNS server.", -1, passIndex, nameRulesStopIndex));
            steps.Add(new LookupViewStep($"Inside {branch.Line.StartLabel}, which DNS Guardian cannot see into.", index, passIndex, 1));
        }

        List<string> notes = [];
        if (strip.LinesNotShown > 0)
        {
            notes.Add($"{LookupPathStrip.DescribeLinesNotShown(strip.LinesNotShown)} Details lists every way.");
        }

        bool doesAnOwnConnectionEndAtQuadNine = ordinary.Any(index => IsOwnConnection(branches[index].Line) && branches[index].Line.Stops[^1].Label == "Quad9");
        if (ordinary.Count(index => IsOwnConnection(branches[index].Line)) > 1 && doesAnOwnConnectionEndAtQuadNine)
        {
            notes.Add(QuadNineBlockingNeedsEveryConnection);
        }

        bool offersTheChange = homeSummary.OffersUseQuad9;
        if (moment == LookupViewMoment.After)
        {
            notes.Insert(0, AfterWhatItIs);
            if (!offersTheChange || !isAnOwnConnectionChanged)
            {
                notes.Insert(1, AfterChangesNothing);
            }
            else if (homeSummary.IsOrganizationLikely || homeSummary.HasVpnOrVirtualNetwork || homeSummary.WhereTheRuleForEveryNameSends is not null)
            {
                notes.Insert(1, AfterAsksFirst);
            }
        }

        return new LookupView(ExampleCaption, moment, lead, branches, passes, steps, notes, leftOut, offersTheChange);
    }

    private static string DescribeTheHostsFileLookingUp(int count, bool isTheExampleListed)
    {
        string opening = $"Windows looks in the hosts file first: {ExampleName}";
        if (count == 1)
        {
            return isTheExampleListed
                ? $"{opening} is the one name it lists, so Windows answers it from the file."
                : $"{opening} is not the one name it lists.";
        }

        return isTheExampleListed
            ? $"{opening} is one of its {count} names, so Windows answers it from the file."
            : $"{opening} is not among its {count} names.";
    }

    private static string HostsNamesPhrase(int count)
    {
        return count == 1 ? "1 name" : $"{count} names";
    }

    private static string HostsNamesText(int count)
    {
        return $"{HostsNamesPhrase(count)} answered from the hosts file.";
    }

    /// <summary>
    /// The way a rule for every name sends every lookup, or null where there is none:
    /// the rule's own row, or the VPN such a rule sends every name to, which Home's
    /// strip puts first.
    /// </summary>
    private static int? FindTheWayEveryNameTakes(HomeSummary homeSummary, List<LookupViewBranch> branches)
    {
        int ruleRow = branches.FindIndex(branch => branch.Line.Stretches[0] == PathStretchMark.ByRule);
        if (ruleRow >= 0)
        {
            return ruleRow;
        }

        HomeEvidenceRow? vpnAskedFirst = homeSummary.EvidenceRows.FirstOrDefault(row => row.IsVpnAskedFirst);
        return vpnAskedFirst?.LookupsTag == HomeEvidenceRow.AskedForEveryNameTag && branches.Count > 0 ? 0 : null;
    }

    /// <summary>True for a connection of the person's own: not a VPN, and not a rule for every name.</summary>
    private static bool IsOwnConnection(LookupPathLine line)
    {
        return line.StartCategory is not null
            && line.Stretches[0] is not (PathStretchMark.InsideVpn or PathStretchMark.InsideEncryptingVpn or PathStretchMark.ByRule);
    }

    /// <summary>
    /// True for what Secure my DNS changes: an active hardware Wi-Fi or Ethernet connection
    /// (the adapters <c>AdapterPolicy</c> calls candidates). A phone's tethering or another
    /// connection Home marks "Not managed by DNS Guardian." is left as it is.
    /// </summary>
    private static bool IsChangedBySecureMyDns(LookupPathLine line)
    {
        return IsOwnConnection(line) && line.StartCategory is AdapterCategory.PhysicalWifi or AdapterCategory.PhysicalEthernet;
    }

    /// <summary>
    /// A connection's way once Secure my DNS has set Quad9 on it: encrypted from this PC
    /// to the first stop and on to Quad9, which Windows' setting covers the whole way. A
    /// VPN's way and a rule's are left as they are: Secure my DNS does not touch them.
    /// </summary>
    private static LookupPathLine AsSecureMyDnsWouldHaveIt(LookupPathLine line, bool offersTheChange)
    {
        if (!offersTheChange || !IsChangedBySecureMyDns(line))
        {
            return line;
        }

        PathStop firstStop = line.Stops[0];
        PathStopPlace place = firstStop.Place == PathStopPlace.Router ? PathStopPlace.Router : PathStopPlace.ThisNetwork;
        string label = place == PathStopPlace.Router ? LookupPathDescriber.YourRouter : LookupPathDescriber.ThisNetwork;
        return line with
        {
            Stretches = [PathStretchMark.Encrypted, PathStretchMark.Encrypted],
            Stops =
            [
                new PathStop(label, PathStopKind.OnTheWay)
                {
                    Place = place,
                    SpokenLabel = char.ToLowerInvariant(label[0]) + label[1..],
                    WhatItDoes = LookupPathDescriber.PassesOnAndCannotRead,
                },
                new PathStop("Quad9", PathStopKind.DnsService),
            ],
        };
    }

    private static List<LookupViewStep> DescribeTheOrdinaryWays(List<LookupViewBranch> branches, List<int> ordinary, bool isTheWayEveryNameTakes, string testedAt, int passIndex)
    {
        List<LookupViewStep> steps = [];
        List<int> own = [.. ordinary.Where(index => IsOwnConnection(branches[index].Line))];
        if (own.Count == 1 && ordinary.Count == 1)
        {
            string name = branches[own[0]].Line.StartLabel;
            steps.Add(new LookupViewStep($"{name} is the only connection with DNS servers, so the name goes out through {name}.", own[0], passIndex, 0));
        }
        else if (ordinary.Count > 1)
        {
            // Measured on Windows 11 with two ordinary connections (DNG-141): both are
            // asked at the same moment, and the preferred one's answer is taken if it
            // has one. Said as the rule Windows holds, never as which service answered.
            string names = string.Join(" and ", ordinary.Select(index => branches[index].Line.StartLabel));
            steps.Add(new LookupViewStep(
                ordinary.Count == 2
                    ? $"Windows may send the name to the DNS servers of {names} at the same moment, and uses the preferred connection's answer if it has one."
                    : $"Windows may send the name to the DNS servers of several connections at the same moment: {names}.",
                ordinary[0],
                passIndex,
                0));
        }

        foreach (int index in ordinary)
        {
            LookupPathLine line = branches[index].Line;
            string where = ordinary.Count > 1 && IsOwnConnection(line) ? $"Through {line.StartLabel}: " : string.Empty;
            steps.AddRange(DescribeOneWay(line, index, passIndex, where, testedAt));
            if (isTheWayEveryNameTakes)
            {
                steps.Add(new LookupViewStep("Windows asks it instead of your connections' own DNS servers.", index, passIndex, line.Stops.Count));
            }
        }

        return steps;
    }

    private static IEnumerable<LookupViewStep> DescribeOneWay(LookupPathLine line, int branchIndex, int passIndex, string where, string testedAt)
    {
        PathStretchMark first = line.Stretches[0];
        PathStop firstStop = line.Stops[0];
        string stop = firstStop.SpokenLabel ?? firstStop.Label;
        bool isFirstStopOnTheNetworkAnswering = firstStop.Kind == PathStopKind.LocalNetwork;

        switch (first)
        {
            case PathStretchMark.ByRule:
                yield return new LookupViewStep($"{where}A rule sends every name to {line.Stops[0].SpokenLabel ?? line.Stops[0].Label}, which DNS Guardian cannot see into.", branchIndex, passIndex, 1);
                yield break;
            case PathStretchMark.InsideEncryptingVpn:
                yield return new LookupViewStep($"{where}{LookupPathDescriber.WireGuardEncrypts}", branchIndex, passIndex, 1);
                yield break;
            case PathStretchMark.InsideVpn:
                yield return new LookupViewStep($"{where}Inside {line.StartLabel}, which DNS Guardian cannot see into.", branchIndex, passIndex, 1);
                yield break;
            case PathStretchMark.Readable:
                string whoCanRecord = isFirstStopOnTheNetworkAnswering
                    ? "anyone on this network can record the name"
                    : line.Stops[^1].Kind == PathStopKind.DnsService
                        ? $"anyone on the way to {line.Stops[^1].Label} can record the name"
                        : "anyone on the way can record the name";
                yield return new LookupViewStep($"{where}Readable as far as {stop}: {whoCanRecord}.", branchIndex, passIndex, 1);
                break;
            case PathStretchMark.Encrypted:
                yield return new LookupViewStep($"{where}Encrypted from this PC: {stop} passes it on and cannot read it.", branchIndex, passIndex, 1);
                break;
            case PathStretchMark.EncryptedWithFallback:
                yield return new LookupViewStep(
                    $"{where}Encrypted from this PC, unless Windows falls back to unencrypted DNS. Windows gives no notice when it does.",
                    branchIndex,
                    passIndex,
                    1);
                break;
            default:
                yield return new LookupViewStep($"{where}How the name leaves this PC could not be confirmed.", branchIndex, passIndex, 1);
                break;
        }

        PathStop end = line.Stops[^1];
        if (isFirstStopOnTheNetworkAnswering)
        {
            string beyond = line.Stretches[1] switch
            {
                PathStretchMark.Encrypted => $"{LookupPathDescriber.DescribeQuad9AnsweredATest(testedAt)} It reported the way on from {stop} as encrypted.",
                PathStretchMark.Readable => $"{LookupPathDescriber.DescribeQuad9AnsweredATest(testedAt)} It reported the way on from {stop} as readable.",
                PathStretchMark.BeingChecked => LookupPathStrip.AskingQuad9WhereLookupsGoFromThere,
                _ => $"Beyond {stop}, where it goes is not known.",
            };
            yield return new LookupViewStep(beyond, branchIndex, passIndex, 2);
        }

        if (end.Kind == PathStopKind.DnsService)
        {
            yield return new LookupViewStep($"{end.Label} reads the name to answer it, as every DNS service must.", branchIndex, passIndex, line.Stops.Count);
        }
    }
}
