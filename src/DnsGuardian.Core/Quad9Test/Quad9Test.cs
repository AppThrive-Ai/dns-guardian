using System.Net;
using System.Text.RegularExpressions;

namespace DnsGuardian.Core.Quad9Test;

/// <summary>What the test "Ask Quad9" found.</summary>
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
public sealed record Quad9TestReport(Quad9TestOutcome Outcome, string Sentence, IReadOnlyList<string> Captions);

/// <summary>
/// The test "Ask Quad9": one lookup that only Quad9 answers, to see whether Quad9 answers
/// this PC's lookups and how the lookup reached it (request 11; owner, 2026-12-10).
/// </summary>
/// <remarks>
/// <para>
/// Quad9 documents the lookup (docs.quad9.net, FAQ, "Protocol Test"): the text record of
/// <c>proto.on.quad9.net.</c> says over which protocol Quad9 received the question, and
/// for any other DNS service the name does not exist.
/// </para>
/// <para>
/// The test is information shown beside the state. It never decides the state, and it
/// never changes DNS. It is made only when the person presses Test, and once after a
/// change to Quad9 that was kept. Never on a timer, at a network change, at the start of
/// the app or by Check again.
/// </para>
/// </remarks>
public static partial class Quad9ProtocolTest
{
    /// <summary>Quad9's test name. Fixed here; nothing else is ever looked up for this test.</summary>
    public const string Quad9TestName = "proto.on.quad9.net.";

    /// <summary>
    /// Akamai's name that answers with the address of the DNS service that asked. Not
    /// <c>whoami.akamai.net</c>, whose retirement its operator announced.
    /// </summary>
    public const string AkamaiWhoAskedName = "whoami.ds.akahelp.net.";

    /// <summary>The label of the one record of Akamai's reply that is read.</summary>
    public const string AkamaiLabelOfTheDnsServiceAddress = "ns";

    /// <summary>
    /// Added when Quad9 received the lookup encrypted although Windows holds no DNS
    /// encryption for the connection it asks first.
    /// </summary>
    public const string EncryptedOnTheWaySentence = "It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.";

    /// <summary>The caption under every result.</summary>
    public const string CaptionUnderEveryResult = "One lookup, just now. It shows this lookup, not every lookup.";

    /// <summary>The caption added when the second lookup, of Akamai's name, was made.</summary>
    public const string CaptionWhenTheAddressIsShown = "The address is the DNS service's own, as Akamai's server saw it.";

    /// <summary>The name behind each of the fixed lookups.</summary>
    public static string GetName(FixedTestLookupName name)
    {
        return name switch
        {
            FixedTestLookupName.Quad9ProtocolTest => Quad9TestName,
            FixedTestLookupName.AkamaiWhoAsked => AkamaiWhoAskedName,
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    /// <summary>Makes the test and says what it found.</summary>
    /// <param name="testLookup">The boundary that lets Windows make the lookups.</param>
    /// <param name="mayAskWhoAnswered">
    /// True only for a test the person started with the Test button. When Quad9 did not
    /// answer, one lookup of Akamai's name and one reverse lookup then say which DNS
    /// service did. False after Use Quad9: those two are never made then.
    /// </param>
    /// <param name="nameOfVpnAskedFirst">The VPN or virtual network Windows asks first, or null. A plain lookup went through it, and it may protect it in its own way.</param>
    /// <param name="timeLimit">How long to wait for each reply.</param>
    /// <param name="doesWindowsHoldNoEncryptionForTheConnectionAskedFirst">
    /// True when the connection Windows asks first is one of the person's own and
    /// Windows holds no DNS encryption for it. When Quad9 then says the lookup arrived
    /// encrypted, it was not this PC that encrypted it, and the report says so.
    /// </param>
    public static async Task<Quad9TestReport> RunAsync(
        IDnsTestLookup testLookup,
        bool mayAskWhoAnswered,
        string? nameOfVpnAskedFirst,
        TimeSpan timeLimit,
        bool doesWindowsHoldNoEncryptionForTheConnectionAskedFirst = false)
    {
        ArgumentNullException.ThrowIfNull(testLookup);

        DnsTestLookupResult reply = await testLookup.LookUpTextAsync(FixedTestLookupName.Quad9ProtocolTest, timeLimit).ConfigureAwait(false);
        Quad9TestOutcome outcome = InterpretReply(reply);
        if (outcome != Quad9TestOutcome.AnotherServiceAnswered || !mayAskWhoAnswered)
        {
            string sentence = DescribeOutcome(outcome, nameOfVpnAskedFirst);

            // Quad9 received it encrypted, but Windows is not set to encrypt lookups on
            // the connection it asks first: something on the way did. Without this the
            // card would suggest that the PC's own lookups are encrypted (seen on the
            // owner's PC, 2026-12-10: the router forwarded to Quad9 over DNS over HTTPS).
            bool didQuad9ReceiveItEncrypted = outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
                or Quad9TestOutcome.AnsweredOverDnsOverTls
                or Quad9TestOutcome.AnsweredOverDnsCrypt;
            if (didQuad9ReceiveItEncrypted && doesWindowsHoldNoEncryptionForTheConnectionAskedFirst)
            {
                sentence = $"{sentence} {EncryptedOnTheWaySentence}";
            }

            return new Quad9TestReport(outcome, sentence, [CaptionUnderEveryResult]);
        }

        // Quad9 did not answer a test the person started: say who did, as far as
        // documented evidence goes.
        DnsTestLookupResult akamaiReply = await testLookup.LookUpTextAsync(FixedTestLookupName.AkamaiWhoAsked, timeLimit).ConfigureAwait(false);
        IPAddress? addressOfTheDnsService = FindAddressOfTheDnsService(akamaiReply);
        if (addressOfTheDnsService is null)
        {
            return new Quad9TestReport(outcome, DescribeOutcome(outcome, nameOfVpnAskedFirst), [CaptionUnderEveryResult, CaptionWhenTheAddressIsShown]);
        }

        string? reverseName = CleanReverseName(await testLookup.LookUpReverseNameAsync(addressOfTheDnsService, timeLimit).ConfigureAwait(false));
        string? providerName = FindProviderByReverseName(reverseName);

        // Should the address turn out to be Quad9's although Quad9's own test name did
        // not exist, both facts are shown as found. The contradiction is not resolved.
        string whoAnswered = providerName is not null
            ? $"It was answered from {providerName}'s network ({addressOfTheDnsService})."
            : reverseName is not null
                ? $"It was answered from the address {addressOfTheDnsService} ({reverseName})."
                : $"It was answered from the address {addressOfTheDnsService}.";
        return new Quad9TestReport(
            outcome,
            $"Quad9 did not answer this lookup. {whoAnswered}",
            [CaptionUnderEveryResult, CaptionWhenTheAddressIsShown]);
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
    public static string DescribeOutcome(Quad9TestOutcome outcome, string? nameOfVpnAskedFirst)
    {
        return outcome switch
        {
            Quad9TestOutcome.AnsweredOverDnsOverHttps => "Quad9 answered, and received the lookup over DNS over HTTPS.",
            Quad9TestOutcome.AnsweredOverDnsOverTls => "Quad9 answered, and received the lookup over DNS over TLS.",
            Quad9TestOutcome.AnsweredOverDnsCrypt => "Quad9 answered, and received the lookup over DNSCrypt.",
            Quad9TestOutcome.AnsweredOverPlainDns => nameOfVpnAskedFirst is null
                ? "Quad9 answered, and received the lookup as plain DNS, without DNS encryption."
                : $"Quad9 answered, and received the lookup as plain DNS. It went through \"{nameOfVpnAskedFirst}\", which may protect it in its own way.",
            Quad9TestOutcome.AnsweredNotRecognized => "Quad9 answered. How the lookup arrived was not recognized.",
            Quad9TestOutcome.AnotherServiceAnswered => "Quad9 did not answer this lookup. Another DNS service did.",
            _ => "The test lookup got no reply.",
        };
    }

    /// <summary>
    /// The address of the DNS service that asked Akamai's server: the value of the
    /// record labelled <c>ns</c>. Nothing else of the reply is read.
    /// </summary>
    internal static IPAddress? FindAddressOfTheDnsService(DnsTestLookupResult akamaiReply)
    {
        if (akamaiReply.Outcome != DnsTestLookupOutcome.Answered)
        {
            return null;
        }

        foreach (IReadOnlyList<string> record in akamaiReply.Records)
        {
            if (record.Count == 2
                && string.Equals(record[0], AkamaiLabelOfTheDnsServiceAddress, StringComparison.Ordinal)
                && IPAddress.TryParse(record[1], out IPAddress? address))
            {
                return address;
            }
        }

        return null;
    }

    /// <summary>
    /// Names a provider from a reverse name, only on documented evidence. Today that is
    /// one pattern: Quad9's FAQ states that its resolvers' reverse names have the form
    /// <c>res{digits}.{site}.rrdns.pch.net</c>. A name that merely looks right names nobody.
    /// </summary>
    internal static string? FindProviderByReverseName(string? reverseName)
    {
        return reverseName is not null && Quad9ReverseNamePattern().IsMatch(reverseName) ? "Quad9" : null;
    }

    /// <summary>
    /// A reverse name is text from the network. It is shown only when it has the shape
    /// of a host name and an ordinary length; otherwise nothing of it is shown.
    /// </summary>
    internal static string? CleanReverseName(string? reverseName)
    {
        string? name = reverseName?.Trim().TrimEnd('.');
        return name is { Length: > 0 and <= 253 } && HostNamePattern().IsMatch(name) ? name : null;
    }

    [GeneratedRegex(@"^res\d+\.[a-z0-9-]+\.rrdns\.pch\.net$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Quad9ReverseNamePattern();

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HostNamePattern();
}
