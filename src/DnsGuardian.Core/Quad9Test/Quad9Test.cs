using System.Text.RegularExpressions;

namespace DnsGuardian.Core.Quad9Test;

/// <summary>What Quad9's test found.</summary>
public enum Quad9TestOutcome
{
    /// <summary>No reply within the time limit, or an error.</summary>
    NoResult = 0,

    /// <summary>Another DNS service answered: Quad9's test name did not exist for it.</summary>
    AnotherServiceAnswered = 1,

    /// <summary>Quad9 answered, with a text that is not one of the documented values.</summary>
    AnsweredNotRecognized = 2,

    /// <summary>Quad9 answered and received the lookup as plain DNS.</summary>
    AnsweredOverPlainDns = 3,

    /// <summary>Quad9 answered and received the lookup over DNSCrypt.</summary>
    AnsweredOverDnsCrypt = 4,

    /// <summary>Quad9 answered and received the lookup over DNS over TLS.</summary>
    AnsweredOverDnsOverTls = 5,

    /// <summary>Quad9 answered and received the lookup over DNS over HTTPS.</summary>
    AnsweredOverDnsOverHttps = 6,
}

/// <summary>The result of one test, in the words the person reads.</summary>
/// <param name="Outcome">What was found.</param>
/// <param name="Sentence">What it means, in one or two sentences. It says what Quad9 received, never more.</param>
/// <param name="Captions">The small print under it.</param>
public sealed record Quad9TestReport(Quad9TestOutcome Outcome, string Sentence, IReadOnlyList<string> Captions)
{
    /// <summary>
    /// The host name the DNS service gave itself when Quad9 did not answer and the
    /// service was asked, or null. It "names itself" so: the answer came over an
    /// unencrypted stretch and has not been verified.
    /// </summary>
    public string? NameTheDnsServiceGivesItself { get; init; }

    /// <summary>The provider that publishes that host name, when it is on the list, or null.</summary>
    public string? ProviderOfThatName { get; init; }

    /// <summary>
    /// How Windows reported that this one lookup left this PC, or
    /// <see cref="LookupTransport.NotReported"/>. It informs and never decides a state.
    /// </summary>
    public LookupTransport Transport { get; init; }
}

/// <summary>
/// Quad9's test, shown on Details as "Checked with Quad9": one lookup that only Quad9 answers, to see whether Quad9 answers
/// this PC's lookups and how the lookup reached it (request 11; owner, 2026-12-10).
/// </summary>
/// <remarks>
/// <para>
/// Quad9 documents the lookup (docs.quad9.net, FAQ, "Protocol Test"): the text record of
/// <c>proto.on.quad9.net.</c> says over which protocol Quad9 received the question, and
/// for any other DNS service the name does not exist.
/// </para>
/// <para>
/// When Quad9 did not answer and the first stop is on the local network, the DNS service
/// behind it is asked to name itself (request 15): an Internet standard, Discovery of
/// Designated Resolvers (RFC 9462), lets a client ask a DNS service for the name of its
/// own encrypted service. Only the DNS service already in use is asked; no third party
/// is involved.
/// </para>
/// <para>
/// The test is information shown beside the state. It never decides the state, and it
/// never changes DNS.
/// </para>
/// </remarks>
public static partial class Quad9ProtocolTest
{
    /// <summary>Quad9's test name. Fixed here.</summary>
    public const string Quad9TestName = "proto.on.quad9.net.";

    /// <summary>
    /// The name a client asks a DNS service for, with record type SVCB, to learn the name
    /// of the service's own encrypted DNS (RFC 9462, section 4). Fixed here.
    /// </summary>
    public const string DnsServiceNamesItselfName = "_dns.resolver.arpa.";

    /// <summary>
    /// Added when Quad9 received the lookup encrypted although Windows holds no DNS
    /// encryption for the connection it asks first.
    /// </summary>
    public const string EncryptedOnTheWaySentence = "It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.";

    /// <summary>The caption under every result.</summary>
    public const string CaptionUnderEveryResult = "One lookup, not every lookup.";

    /// <summary>
    /// The second caption under every result. It holds for Quad9's own test as well as
    /// for the name a DNS service gives itself.
    /// </summary>
    public const string CaptionAboutForgedAnswers = "An answer that arrived over an unencrypted stretch could be forged by someone on that stretch.";

    private static readonly string[] Captions = [CaptionUnderEveryResult, CaptionAboutForgedAnswers];

    /// <summary>Makes the test and says what it found.</summary>
    /// <param name="testLookup">The boundary that lets Windows make the lookups.</param>
    /// <param name="isFirstStopOnTheLocalNetwork">
    /// True when the connection Windows asks first is one of the person's own and its DNS
    /// server is on the local network, usually the router. Only then, and only when
    /// Quad9 did not answer, is the DNS service behind it asked to name itself.
    /// </param>
    /// <param name="nameOfVpnAskedFirst">The VPN or virtual network Windows asks first, or null. A plain lookup went through it, and it may protect it in its own way.</param>
    /// <param name="timeLimit">How long to wait for each reply.</param>
    /// <param name="doesWindowsHoldNoEncryptionForTheConnectionAskedFirst">
    /// True when the connection Windows asks first is one of the person's own and
    /// Windows holds no DNS encryption for it. When Quad9 then says the lookup arrived
    /// encrypted, it was not this PC that encrypted it, and the report says so.
    /// </param>
    /// <param name="recognizedProviders">The providers whose host names are known, to match the name a DNS service gives itself. Null for the built-in list.</param>
    /// <param name="doesTheVpnAskedFirstAlwaysEncrypt">True when that VPN's tunnel is made by a driver that cannot carry anything unencrypted (WireGuard's own). A plain lookup that went through it is then said to have been encrypted on that stretch.</param>
    /// <param name="deviceOfVpnAskedFirst">That VPN's device as Windows names it ("WireGuard Tunnel"), the name Home uses for it, or null when Windows does not identify it. Said before the adapter's name when the tunnel always encrypts.</param>
    public static async Task<Quad9TestReport> RunAsync(
        IDnsTestLookup testLookup,
        bool isFirstStopOnTheLocalNetwork,
        string? nameOfVpnAskedFirst,
        TimeSpan timeLimit,
        bool doesWindowsHoldNoEncryptionForTheConnectionAskedFirst = false,
        IReadOnlyList<Evaluation.DnsProvider>? recognizedProviders = null,
        bool doesTheVpnAskedFirstAlwaysEncrypt = false,
        string? deviceOfVpnAskedFirst = null)
    {
        ArgumentNullException.ThrowIfNull(testLookup);

        DnsTestLookupResult reply = await testLookup.LookUpQuad9TestTextAsync(timeLimit).ConfigureAwait(false);
        Quad9TestOutcome outcome = InterpretReply(reply);

        // With a VPN asked first the lookup went into its tunnel, so how it left this PC
        // says nothing about the stretch to the provider: Windows' report is left out, and
        // the Test lookup card says the lookup went into the tunnel.
        LookupTransport transport = nameOfVpnAskedFirst is null || reply.Transport == LookupTransport.NotReported
            ? reply.Transport
            : LookupTransport.IntoVpnTunnel;
        if (outcome != Quad9TestOutcome.AnotherServiceAnswered || !isFirstStopOnTheLocalNetwork)
        {
            string sentence = DescribeOutcome(outcome, nameOfVpnAskedFirst, doesTheVpnAskedFirstAlwaysEncrypt, deviceOfVpnAskedFirst);

            // Quad9 received it encrypted, but Windows is not set to encrypt lookups on
            // the connection it asks first: something on the way did. Without this the
            // card would suggest that the PC's own lookups are encrypted (seen on the
            // owner's PC, 2026-12-10: the router forwarded to Quad9 over DNS over HTTPS).
            bool didQuad9ReceiveItEncrypted = outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
                or Quad9TestOutcome.AnsweredOverDnsOverTls
                or Quad9TestOutcome.AnsweredOverDnsCrypt;
            // Windows' own report of how the lookup left says it directly; the sentence
            // above stays for a Windows that reports nothing, and for a lookup Windows
            // reports as unencrypted, which it already says in more words.
            string? howItLeft = outcome == Quad9TestOutcome.NoResult ? null : LookupTransportDescriber.DescribeOnCheckedWithQuad9(transport);
            bool saysItLeftEncrypted = howItLeft is not null && !LookupTransportDescriber.IsUnencrypted(transport);
            if (didQuad9ReceiveItEncrypted && doesWindowsHoldNoEncryptionForTheConnectionAskedFirst && !saysItLeftEncrypted)
            {
                sentence = $"{sentence} {EncryptedOnTheWaySentence}";
            }
            else if (howItLeft is not null)
            {
                sentence = $"{sentence} {howItLeft}";
            }

            return new Quad9TestReport(outcome, sentence, Captions) { Transport = outcome == Quad9TestOutcome.NoResult ? LookupTransport.NotReported : transport };
        }

        // Quad9 did not answer, and the first stop is local: the DNS service behind it
        // is asked to name itself. A name on the list gives the provider; a name not
        // on the list is shown as given; everything else in the answer is ignored.
        List<string> names = (await testLookup.LookUpNamesTheDnsServiceGivesItselfAsync(timeLimit).ConfigureAwait(false))
            .Select(CleanHostName)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0)
        {
            // Many routers do not pass the question on: the standard tells a forwarder
            // not to. No answer is ordinary and is not shown as a fault.
            return new Quad9TestReport(
                outcome,
                AppendHowItLeft("Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC.", transport),
                Captions)
            {
                Transport = transport,
            };
        }

        IReadOnlyList<Evaluation.DnsProvider> providers = recognizedProviders ?? Evaluation.DnsProvider.BuiltIn;
        string name = names.FirstOrDefault(candidate => Evaluation.DnsProvider.FindByEncryptedDnsHostName(candidate, providers) is not null) ?? names[0];
        string? providerName = Evaluation.DnsProvider.FindByEncryptedDnsHostName(name, providers)?.ProviderName;

        // "Names itself", never "is": the answer came over an unencrypted stretch and
        // the standard itself requires verification before a client relies on it.
        return new Quad9TestReport(
            outcome,
            AppendHowItLeft(
                providerName is null
                    ? $"Quad9 did not answer this lookup. The DNS service behind your router names itself {name}."
                    : $"Quad9 did not answer this lookup. The DNS service behind your router names itself {name} ({providerName}).",
                transport),
            Captions)
        {
            Transport = transport,
            NameTheDnsServiceGivesItself = name,
            ProviderOfThatName = providerName,
        };
    }

    private static string AppendHowItLeft(string sentence, LookupTransport transport)
    {
        string? howItLeft = LookupTransportDescriber.DescribeOnCheckedWithQuad9(transport);
        return howItLeft is null ? sentence : $"{sentence} {howItLeft}";
    }

    /// <summary>Reads the reply to the lookup of Quad9's test name.</summary>
    public static Quad9TestOutcome InterpretReply(DnsTestLookupResult reply)
    {
        ArgumentNullException.ThrowIfNull(reply);

        if (reply.Outcome == DnsTestLookupOutcome.NoReply)
        {
            return Quad9TestOutcome.NoResult;
        }

        // "If you do not receive a response (NXDOMAIN), then Quad9 was not used."
        if (reply.Outcome == DnsTestLookupOutcome.NameDoesNotExist)
        {
            return Quad9TestOutcome.AnotherServiceAnswered;
        }

        // Any text at all means Quad9 answered. The six documented values say how the
        // lookup arrived; anything else is not interpreted.
        List<string> texts = reply.Records.SelectMany(record => record).Select(text => text.Trim()).ToList();
        foreach (string text in texts)
        {
            switch (text)
            {
                case "doh":
                    return Quad9TestOutcome.AnsweredOverDnsOverHttps;
                case "dot":
                    return Quad9TestOutcome.AnsweredOverDnsOverTls;
                case "dnscrypt-udp" or "dnscrypt-tcp":
                    return Quad9TestOutcome.AnsweredOverDnsCrypt;
                case "do53-udp" or "do53-tcp":
                    return Quad9TestOutcome.AnsweredOverPlainDns;
            }
        }

        return Quad9TestOutcome.AnsweredNotRecognized;
    }

    /// <summary>The sentence for an outcome, without the second lookup's findings.</summary>
    public static string DescribeOutcome(Quad9TestOutcome outcome, string? nameOfVpnAskedFirst, bool doesTheVpnAskedFirstAlwaysEncrypt = false, string? deviceOfVpnAskedFirst = null)
    {
        return outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps => "Quad9 answered, and received the lookup over DNS over HTTPS.",
            Quad9TestOutcome.AnsweredOverDnsOverTls => "Quad9 answered, and received the lookup over DNS over TLS.",
            Quad9TestOutcome.AnsweredOverDnsCrypt => "Quad9 answered, and received the lookup over DNSCrypt.",
            Quad9TestOutcome.AnsweredOverPlainDns => nameOfVpnAskedFirst is null
                ? "Quad9 answered, and received the lookup as plain DNS, without DNS encryption."
                : doesTheVpnAskedFirstAlwaysEncrypt
                    ? $"Quad9 answered, and received the lookup as plain DNS. It went through {(string.IsNullOrWhiteSpace(deviceOfVpnAskedFirst) ? string.Empty : deviceOfVpnAskedFirst.Trim() + " ")}\"{nameOfVpnAskedFirst}\", which encrypts what goes through it."
                    : $"Quad9 answered, and received the lookup as plain DNS. It went through \"{nameOfVpnAskedFirst}\", which may protect it in its own way.",
            Quad9TestOutcome.AnsweredNotRecognized => "Quad9 answered. How the lookup arrived was not recognized.",
            Quad9TestOutcome.AnotherServiceAnswered => "Quad9 did not answer this lookup. Another DNS service did.",
            _ => "The test lookup got no reply.",
        };
    }

    /// <summary>
    /// A host name from an answer is text from the network. It is used only when it has
    /// the shape of a host name and an ordinary length; otherwise it is ignored.
    /// </summary>
    internal static string? CleanHostName(string? hostName)
    {
        string? name = hostName?.Trim().TrimEnd('.');
        return name is { Length: > 0 and <= 253 } && HostNamePattern().IsMatch(name) ? name : null;
    }

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HostNamePattern();
}
