using System.Net;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The test "Ask Quad9" (request 11). The rules these tests protect: only the two fixed
/// names and one reverse lookup are ever asked for; the second lookup is made only for
/// a test the person started and only when Quad9 did not answer; of Akamai's reply only
/// the DNS service's address is used; a provider is named only on the documented
/// pattern; and each sentence says what Quad9 received, never more.
/// </summary>
public sealed class Quad9ProtocolTestTests
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(8);

    [Theory]
    [InlineData("doh", Quad9TestOutcome.AnsweredOverDnsOverHttps, "Quad9 answered, and received the lookup over DNS over HTTPS.")]
    [InlineData("dot", Quad9TestOutcome.AnsweredOverDnsOverTls, "Quad9 answered, and received the lookup over DNS over TLS.")]
    [InlineData("dnscrypt-udp", Quad9TestOutcome.AnsweredOverDnsCrypt, "Quad9 answered, and received the lookup over DNSCrypt.")]
    [InlineData("dnscrypt-tcp", Quad9TestOutcome.AnsweredOverDnsCrypt, "Quad9 answered, and received the lookup over DNSCrypt.")]
    [InlineData("do53-udp", Quad9TestOutcome.AnsweredOverPlainDns, "Quad9 answered, and received the lookup as plain DNS, without DNS encryption.")]
    [InlineData("do53-tcp", Quad9TestOutcome.AnsweredOverPlainDns, "Quad9 answered, and received the lookup as plain DNS, without DNS encryption.")]
    [InlineData("something-new", Quad9TestOutcome.AnsweredNotRecognized, "Quad9 answered. How the lookup arrived was not recognized.")]
    [InlineData("<script>alert(1)</script>", Quad9TestOutcome.AnsweredNotRecognized, "Quad9 answered. How the lookup arrived was not recognized.")]
    public async Task EachTextQuad9CanAnswerWith_HasItsSentence_AndAnUnknownTextIsNeverShown(string text, Quad9TestOutcome expectedOutcome, string expectedSentence)
    {
        FakeTestLookup lookup = new() { Quad9Reply = Answered([text]) };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(expectedOutcome, report.Outcome);
        Assert.Equal(expectedSentence, report.Sentence);
        Assert.Equal(["One lookup, just now. It shows this lookup, not every lookup."], report.Captions);

        // Quad9 answered: nothing more is looked up.
        Assert.Equal([FixedTestLookupName.Quad9ProtocolTest], lookup.TextLookups);
        Assert.Empty(lookup.ReverseLookups);
    }

    [Fact]
    public async Task PlainDnsThroughAVpnThatIsAskedFirst_SaysThatItWentThroughIt()
    {
        FakeTestLookup lookup = new() { Quad9Reply = Answered(["do53-udp"]) };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: "Quad9", TimeLimit);

        Assert.Equal("Quad9 answered, and received the lookup as plain DNS. It went through \"Quad9\", which may protect it in its own way.", report.Sentence);
    }

    [Theory]
    [InlineData("doh", "Quad9 answered, and received the lookup over DNS over HTTPS. It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.")]
    [InlineData("dot", "Quad9 answered, and received the lookup over DNS over TLS. It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.")]
    [InlineData("dnscrypt-udp", "Quad9 answered, and received the lookup over DNSCrypt. It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.")]
    [InlineData("do53-udp", "Quad9 answered, and received the lookup as plain DNS, without DNS encryption.")]
    [InlineData("something-new", "Quad9 answered. How the lookup arrived was not recognized.")]
    public async Task WhenWindowsHoldsNoEncryptionForTheConnectionAskedFirst_AnEncryptedArrivalIsSaidToBeSomeoneElsesDoing(string text, string expectedSentence)
    {
        // Seen on the owner's PC: automatic DNS, the router forwards to Quad9 over DNS
        // over HTTPS, the test answers "doh", and the state is rightly DNS Not Secured.
        FakeTestLookup lookup = new() { Quad9Reply = Answered([text]) };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(
            lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit, doesWindowsHoldNoEncryptionForTheConnectionAskedFirst: true);

        Assert.Equal(expectedSentence, report.Sentence);
    }

    [Fact]
    public async Task WhenQuad9DidNotAnswer_ThatSentenceIsNotAdded()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(
            lookup, mayAskWhoAnswered: false, nameOfVpnAskedFirst: null, TimeLimit, doesWindowsHoldNoEncryptionForTheConnectionAskedFirst: true);

        Assert.Equal("Quad9 did not answer this lookup. Another DNS service did.", report.Sentence);
    }

    [Fact]
    public async Task NoReply_IsNoResult_AndNothingMoreIsLookedUp()
    {
        FakeTestLookup lookup = new() { Quad9Reply = DnsTestLookupResult.NoReply };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(Quad9TestOutcome.NoResult, report.Outcome);
        Assert.Equal("The test lookup got no reply.", report.Sentence);
        Assert.Equal([FixedTestLookupName.Quad9ProtocolTest], lookup.TextLookups);
    }

    [Fact]
    public async Task AfterUseQuad9_WhenQuad9DidNotAnswer_TheSecondLookupIsNeverMade()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: false, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(Quad9TestOutcome.AnotherServiceAnswered, report.Outcome);
        Assert.Equal("Quad9 did not answer this lookup. Another DNS service did.", report.Sentence);
        Assert.Equal(["One lookup, just now. It shows this lookup, not every lookup."], report.Captions);
        Assert.Equal([FixedTestLookupName.Quad9ProtocolTest], lookup.TextLookups);
        Assert.Empty(lookup.ReverseLookups);
    }

    [Fact]
    public async Task WithTheButton_WhenQuad9DidNotAnswer_TheAddressOfTheServiceThatDidIsShown_WithItsReverseName()
    {
        FakeTestLookup lookup = new()
        {
            Quad9Reply = NameDoesNotExist,
            AkamaiReply = Answered(["ns", "203.0.113.53"]),
            ReverseName = "dns.example-isp.net.",
        };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal("Quad9 did not answer this lookup. It was answered from the address 203.0.113.53 (dns.example-isp.net).", report.Sentence);
        Assert.Equal(
            ["One lookup, just now. It shows this lookup, not every lookup.", "The address is the DNS service's own, as Akamai's server saw it."],
            report.Captions);
        Assert.Equal([FixedTestLookupName.Quad9ProtocolTest, FixedTestLookupName.AkamaiWhoAsked], lookup.TextLookups);
        Assert.Equal([IPAddress.Parse("203.0.113.53")], lookup.ReverseLookups);
    }

    [Fact]
    public async Task WithoutAReverseName_OrWithOneThatIsNotAHostName_OnlyTheAddressIsShown()
    {
        foreach (string? reverseName in (string?[])[null, "", "<b>not a name</b>", "name with spaces.example"])
        {
            FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, AkamaiReply = Answered(["ns", "203.0.113.53"]), ReverseName = reverseName };

            Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

            Assert.Equal("Quad9 did not answer this lookup. It was answered from the address 203.0.113.53.", report.Sentence);
        }
    }

    [Fact]
    public async Task WhenAkamaisLookupFindsNothing_TheSentenceSaysOnlyThatAnotherServiceAnswered()
    {
        foreach (DnsTestLookupResult akamaiReply in (DnsTestLookupResult[])[DnsTestLookupResult.NoReply, NameDoesNotExist, Answered(), Answered(["ns", "not an address"]), Answered(["ns"])])
        {
            FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, AkamaiReply = akamaiReply };

            Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

            Assert.Equal("Quad9 did not answer this lookup. Another DNS service did.", report.Sentence);
            Assert.Empty(lookup.ReverseLookups);
        }
    }

    [Fact]
    public async Task TheValuesAboutThePersonsOwnNetwork_AreNeverUsedOrShown()
    {
        // A boundary that, against its contract, hands over every record: still only
        // the one labelled "ns" is used, and nothing of the others reaches the report.
        FakeTestLookup lookup = new()
        {
            Quad9Reply = NameDoesNotExist,
            AkamaiReply = new DnsTestLookupResult(
                DnsTestLookupOutcome.Answered,
                [["ecs", "198.51.100.0/24/24"], ["ip", "198.51.100.77"], ["ns", "203.0.113.53"]]),
        };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

        string everythingShown = report.Sentence + string.Concat(report.Captions);
        Assert.DoesNotContain("198.51.100", everythingShown, StringComparison.Ordinal);
        Assert.Contains("203.0.113.53", everythingShown, StringComparison.Ordinal);
        Assert.Equal([IPAddress.Parse("203.0.113.53")], lookup.ReverseLookups);
    }

    [Theory]
    [InlineData("res100.iad.rrdns.pch.net", true)]
    [InlineData("res6000.ams-1.rrdns.pch.net.", true)]
    [InlineData("RES100.IAD.RRDNS.PCH.NET", true)]
    [InlineData("res100.iad.rrdns.pch.net.example.org", false)]
    [InlineData("resx.iad.rrdns.pch.net", false)]
    [InlineData("iad.rrdns.pch.net", false)]
    [InlineData("dns.quad9.net", false)]
    [InlineData("dns.google", false)]
    public async Task AProviderIsNamedOnlyOnTheDocumentedPattern(string reverseName, bool isNamedAsQuad9)
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, AkamaiReply = Answered(["ns", "203.0.113.53"]), ReverseName = reverseName };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeLimit);

        if (isNamedAsQuad9)
        {
            // Both facts as found: Quad9's own name did not exist, and the address is Quad9's.
            Assert.Equal("Quad9 did not answer this lookup. It was answered from Quad9's network (203.0.113.53).", report.Sentence);
        }
        else
        {
            Assert.StartsWith("Quad9 did not answer this lookup. It was answered from the address 203.0.113.53", report.Sentence, StringComparison.Ordinal);
            Assert.DoesNotContain("network", report.Sentence, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheTimeLimitGiven_IsTheOneEveryLookupGets()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, AkamaiReply = Answered(["ns", "203.0.113.53"]), ReverseName = "dns.example.net" };

        await Quad9ProtocolTest.RunAsync(lookup, mayAskWhoAnswered: true, nameOfVpnAskedFirst: null, TimeSpan.FromSeconds(3));

        Assert.Equal([TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)], lookup.TimeLimits);
    }

    [Fact]
    public void TheNamesAreFixed()
    {
        Assert.Equal("proto.on.quad9.net.", Quad9ProtocolTest.GetName(FixedTestLookupName.Quad9ProtocolTest));
        Assert.Equal("whoami.ds.akahelp.net.", Quad9ProtocolTest.GetName(FixedTestLookupName.AkamaiWhoAsked));
        Assert.Equal(2, Enum.GetValues<FixedTestLookupName>().Length);
    }

    private static DnsTestLookupResult NameDoesNotExist { get; } = new(DnsTestLookupOutcome.NameDoesNotExist, []);

    private static DnsTestLookupResult Answered(params string[][] records)
    {
        return new DnsTestLookupResult(DnsTestLookupOutcome.Answered, records);
    }

    private sealed class FakeTestLookup : IDnsTestLookup
    {
        public DnsTestLookupResult Quad9Reply { get; init; } = DnsTestLookupResult.NoReply;

        public DnsTestLookupResult AkamaiReply { get; init; } = DnsTestLookupResult.NoReply;

        public string? ReverseName { get; init; }

        public List<FixedTestLookupName> TextLookups { get; } = [];

        public List<IPAddress> ReverseLookups { get; } = [];

        public List<TimeSpan> TimeLimits { get; } = [];

        public Task<DnsTestLookupResult> LookUpTextAsync(FixedTestLookupName name, TimeSpan timeLimit)
        {
            TextLookups.Add(name);
            TimeLimits.Add(timeLimit);
            return Task.FromResult(name == FixedTestLookupName.Quad9ProtocolTest ? Quad9Reply : AkamaiReply);
        }

        public Task<string?> LookUpReverseNameAsync(IPAddress address, TimeSpan timeLimit)
        {
            ReverseLookups.Add(address);
            TimeLimits.Add(timeLimit);
            return Task.FromResult(ReverseName);
        }
    }
}
