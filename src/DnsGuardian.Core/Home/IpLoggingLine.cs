using DnsGuardian.Core.Evaluation;

namespace DnsGuardian.Core.Home;

/// <summary>
/// The line of its own that Home and Details show wherever a DNS provider is named: what
/// that provider's own policy states about logging the IP addresses of the queries it
/// answers, with a press that opens the quote, the page and the day it was read; or
/// "Not known" and why, where the app cannot name who answers (decision 177).
/// </summary>
/// <remarks>
/// The app never says a provider logs or does not log as its own claim: it cannot verify
/// a policy, so each sentence is "states". It does not name Internet providers, whose
/// servers differ by region. Pure: it restates what the strip and the connections already
/// say and reads nothing from Windows or the network.
/// </remarks>
/// <param name="Statement">The provider's statement, or null where nothing is named: the line then reads Not known.</param>
/// <param name="Why">The reason for Not known; empty beside a statement.</param>
public sealed record IpLoggingLine(ProviderLoggingStatement? Statement, string Why)
{
    /// <summary>What the line says where no provider can be named.</summary>
    public const string NotKnownSentence = "Logging of your IP address: Not known.";

    /// <summary>The words of the press that opens the quote.</summary>
    public const string PressToOpenTheQuote = "What the policy says";

    /// <summary>The reason after a router that passes lookups on.</summary>
    public const string RouterPassesLookupsOn = "DNS Guardian cannot see which service answers after your router. On most home networks it is your Internet provider.";

    /// <summary>The reason after a DNS server on the network that is not the router.</summary>
    public const string DnsServerOnTheNetworkPassesLookupsOn = "DNS Guardian cannot see which service answers after the DNS server it reaches first.";

    /// <summary>The reason where the service at the end is none the app recognizes.</summary>
    public const string ServiceNotRecognized = "DNS Guardian does not recognize the DNS service these lookups go to.";

    /// <summary>The reason inside a VPN.</summary>
    public const string CannotSeeInsideThisVpn = "DNS Guardian cannot see inside this VPN.";

    /// <summary>The reason while Quad9's test, which will name the service, is running or still to be made.</summary>
    public const string AskingWhichServiceAnswers = "DNS Guardian is asking Quad9 which service answers beyond your router.";

    /// <summary>The reason where lookups can go to several services, or to a service and something else.</summary>
    public const string MoreThanOneService = "Lookups on this connection can go to more than one place, so DNS Guardian cannot say which policy applies.";

    /// <summary>The reason where nothing is known of how lookups leave this PC.</summary>
    public const string NothingKnownYet = "DNS Guardian has not found who answers: how lookups leave this PC is not known.";

    /// <summary>The line's sentence: the provider's statement, or the Not known sentence.</summary>
    public string Sentence => Statement?.Sentence ?? NotKnownSentence;

    /// <summary>A line that names a provider's statement.</summary>
    public static IpLoggingLine Named(ProviderLoggingStatement statement) => new(statement, string.Empty);

    /// <summary>A line that says Not known, and why.</summary>
    public static IpLoggingLine NotKnown(string why) => new(null, why);

    /// <summary>
    /// The line for Home's first row of the path: the provider the row ends at where the
    /// app recognizes it, otherwise Not known with the reason. Null without a path.
    /// </summary>
    /// <param name="strip">Home's strip of the path a lookup takes.</param>
    public static IpLoggingLine? Make(LookupPathStrip strip)
    {
        ArgumentNullException.ThrowIfNull(strip);
        if (strip.Lines.Count == 0)
        {
            return null;
        }

        return Make(strip.Lines[0]);
    }

    /// <summary>
    /// The line for one of the person's own connections on Details: what the strip on Home
    /// says for that connection's row, so that the two never name different services. Null
    /// for a VPN or virtual network, whose DNS the app does not read into, for a connection
    /// whose setting was not confirmed or reached (as <see cref="ConnectionDnsStatement"/>
    /// says nothing then), and where the strip has no row for it.
    /// </summary>
    /// <param name="strip">Home's strip of the paths a lookup takes.</param>
    /// <param name="row">The connection's row.</param>
    public static IpLoggingLine? ForConnection(LookupPathStrip strip, HomeEvidenceRow row)
    {
        ArgumentNullException.ThrowIfNull(strip);
        ArgumentNullException.ThrowIfNull(row);
        if (row.Group != HomeConnectionGroup.WifiAndEthernet
            || row.LineKind is EvidenceLineKind.NotConfirmed or EvidenceLineKind.NotReached)
        {
            return null;
        }

        LookupPathLine? ownLine = strip.Lines.FirstOrDefault(line => line.StartLabel == row.ConnectionName);
        return ownLine is null ? null : Make(ownLine);
    }

    private static IpLoggingLine Make(LookupPathLine line)
    {
        switch (line.Stretches[0])
        {
            case PathStretchMark.InsideVpn or PathStretchMark.InsideEncryptingVpn:
                return NotKnown(CannotSeeInsideThisVpn);
            case PathStretchMark.ByRule:
                return NotKnown($"A rule sends lookups to {line.Stops[^1].SpokenLabel ?? line.Stops[^1].Label} first, which DNS Guardian cannot see into.");
            case PathStretchMark.NotKnown when line.Stops[^1].Kind != PathStopKind.DnsService:
                return NotKnown(NothingKnownYet);
        }

        PathStop end = line.Stops[^1];
        if (end.Kind == PathStopKind.BeingChecked)
        {
            return NotKnown(AskingWhichServiceAnswers);
        }

        if (end.Kind == PathStopKind.DnsService)
        {
            // A service the strip names is named here, also behind a router: the router
            // reason below is for a service nobody has named.
            (List<ProviderLoggingStatement> statements, bool isAnythingElseAsked) = Recognize(end.Label);
            if (statements.Count == 1 && !isAnythingElseAsked)
            {
                return Named(statements[0]);
            }

            return NotKnown(statements.Count > 0 ? MoreThanOneService : ServiceNotRecognized);
        }

        if (line.Stops[0].Kind == PathStopKind.LocalNetwork)
        {
            return NotKnown(line.Stops[0].Place == PathStopPlace.Router ? RouterPassesLookupsOn : DnsServerOnTheNetworkPassesLookupsOn);
        }

        return NotKnown(Recognize(end.Label).Statements.Count > 0 ? MoreThanOneService : ServiceNotRecognized);
    }

    /// <summary>
    /// The statements of the built-in providers a label names, such as "Cloudflare and Google
    /// Public DNS", each once, and whether the label also names something else ("your
    /// router"). A label joins names with "and", and some names hold "and" themselves, so
    /// the names are taken out longest first.
    /// </summary>
    private static (List<ProviderLoggingStatement> Statements, bool IsAnythingElseAsked) Recognize(string label)
    {
        List<ProviderLoggingStatement> statements = [];
        string remainder = label;
        foreach (DnsProvider provider in DnsProvider.BuiltIn.OrderByDescending(candidate => candidate.ProviderName.Length))
        {
            if (provider.LoggingStatement is ProviderLoggingStatement statement && remainder.Contains(provider.ProviderName, StringComparison.Ordinal))
            {
                remainder = remainder.Replace(provider.ProviderName, string.Empty, StringComparison.Ordinal);
                if (!statements.Contains(statement))
                {
                    statements.Add(statement);
                }
            }
        }

        string[] leftOver = remainder.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        return (statements, leftOver.Any(word => word != "and"));
    }
}
