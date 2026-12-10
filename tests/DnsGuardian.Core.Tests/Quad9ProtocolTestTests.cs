using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The test "Ask Quad9" (requests 11 and 15). The rules these tests protect: only the
/// two fixed names are ever looked up; the DNS service is asked to name itself only
/// when Quad9 did not answer and the first stop is on the local network; a provider is
/// named only for a host name on the list; the service "names itself", never "is"; and
/// each sentence says what Quad9 received, never more.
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

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(expectedOutcome, report.Outcome);
        Assert.Equal(expectedSentence, report.Sentence);

        // Quad9 answered: nothing more is looked up.
        Assert.Equal(1, lookup.Quad9Lookups);
        Assert.Equal(0, lookup.SelfNamingLookups);
    }

    [Fact]
    public async Task PlainDnsThroughAVpnThatIsAskedFirst_SaysThatItWentThroughIt()
    {
        FakeTestLookup lookup = new() { Quad9Reply = Answered(["do53-udp"]) };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: "Quad9", TimeLimit);

        Assert.Equal("Quad9 answered, and received the lookup as plain DNS. It went through \"Quad9\", which may protect it in its own way.", report.Sentence);

        // A tunnel made by WireGuard's own driver cannot carry anything unencrypted
        // (owner, 2026-12-10): the sentence then says so, as Home's strip does.
        Quad9TestReport throughWireGuard = await Quad9ProtocolTest.RunAsync(
            lookup,
            isFirstStopOnTheLocalNetwork: true,
            nameOfVpnAskedFirst: "Quad9",
            TimeLimit,
            doesTheVpnAskedFirstAlwaysEncrypt: true,
            deviceOfVpnAskedFirst: "WireGuard Tunnel");

        // Named as Home names it, by its device, with the adapter's name beside it.
        Assert.Equal("Quad9 answered, and received the lookup as plain DNS. It went through WireGuard Tunnel \"Quad9\", which encrypts what goes through it.", throughWireGuard.Sentence);

        // Without a device name from Windows, the adapter's name alone.
        Quad9TestReport withoutADeviceName = await Quad9ProtocolTest.RunAsync(
            lookup,
            isFirstStopOnTheLocalNetwork: true,
            nameOfVpnAskedFirst: "Quad9",
            TimeLimit,
            doesTheVpnAskedFirstAlwaysEncrypt: true);
        Assert.Equal("Quad9 answered, and received the lookup as plain DNS. It went through \"Quad9\", which encrypts what goes through it.", withoutADeviceName.Sentence);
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
            lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit, doesWindowsHoldNoEncryptionForTheConnectionAskedFirst: true);

        Assert.Equal(expectedSentence, report.Sentence);
    }

    [Fact]
    public async Task WhenQuad9DidNotAnswer_ThatSentenceIsNotAdded()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(
            lookup, isFirstStopOnTheLocalNetwork: false, nameOfVpnAskedFirst: null, TimeLimit, doesWindowsHoldNoEncryptionForTheConnectionAskedFirst: true);

        Assert.Equal("Quad9 did not answer this lookup. Another DNS service did.", report.Sentence);
    }

    [Fact]
    public async Task NoReply_IsNoResult_AndNothingMoreIsLookedUp()
    {
        FakeTestLookup lookup = new() { Quad9Reply = DnsTestLookupResult.NoReply };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(Quad9TestOutcome.NoResult, report.Outcome);
        Assert.Equal("The test lookup got no reply.", report.Sentence);
        Assert.Equal(0, lookup.SelfNamingLookups);
    }

    [Fact]
    public async Task WhenQuad9DidNotAnswer_AndTheFirstStopIsNotLocal_TheServiceIsNotAskedToNameItself()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = ["dns.google"] };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: false, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(Quad9TestOutcome.AnotherServiceAnswered, report.Outcome);
        Assert.Equal("Quad9 did not answer this lookup. Another DNS service did.", report.Sentence);
        Assert.Equal(0, lookup.SelfNamingLookups);
        Assert.Null(report.NameTheDnsServiceGivesItself);
    }

    [Fact]
    public async Task BehindALocalFirstStop_AListedName_GivesTheProvider_AndTheServiceIsSaidToNameItself()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = ["dns.google."] };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal("Quad9 did not answer this lookup. The DNS service behind your router names itself dns.google (Google Public DNS).", report.Sentence);
        Assert.Equal("dns.google", report.NameTheDnsServiceGivesItself);
        Assert.Equal("Google Public DNS", report.ProviderOfThatName);
        Assert.Equal(1, lookup.SelfNamingLookups);
        Assert.DoesNotContain(" is ", report.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnlistedName_IsShownAsGiven_WithoutAProvider()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = ["resolver.example-isp.net"] };

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal("Quad9 did not answer this lookup. The DNS service behind your router names itself resolver.example-isp.net.", report.Sentence);
        Assert.Null(report.ProviderOfThatName);
    }

    [Fact]
    public async Task OfSeveralNames_AListedOneIsTaken_OtherwiseTheFirst()
    {
        FakeTestLookup withAListedName = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = ["other.example.net", "one.one.one.one", "cloudflare-dns.com"] };
        FakeTestLookup withoutOne = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = ["b.example.net", "a.example.net"] };

        Assert.Equal(
            "Quad9 did not answer this lookup. The DNS service behind your router names itself one.one.one.one (Cloudflare).",
            (await Quad9ProtocolTest.RunAsync(withAListedName, true, null, TimeLimit)).Sentence);
        Assert.Equal(
            "Quad9 did not answer this lookup. The DNS service behind your router names itself b.example.net.",
            (await Quad9ProtocolTest.RunAsync(withoutOne, true, null, TimeLimit)).Sentence);
    }

    [Fact]
    public async Task NoAnswer_OrAnAnswerThatIsNotAHostName_IsOrdinary_AndSaidWithoutAFault()
    {
        foreach (string[] names in (string[][])[[], [""], ["<b>not a name</b>"], ["name with spaces.example"]])
        {
            FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = names };

            Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit);

            Assert.Equal("Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC.", report.Sentence);
            Assert.Null(report.NameTheDnsServiceGivesItself);
        }
    }

    [Fact]
    public async Task WhenQuad9Answered_TheServiceIsNeverAskedToNameItself()
    {
        FakeTestLookup lookup = new() { Quad9Reply = Answered(["doh"]), NamesTheServiceGivesItself = ["dns.quad9.net"] };

        await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeLimit);

        Assert.Equal(0, lookup.SelfNamingLookups);
    }

    [Fact]
    public async Task EveryResult_CarriesTheTwoCaptions()
    {
        foreach (FakeTestLookup lookup in (FakeTestLookup[])[new() { Quad9Reply = Answered(["doh"]) }, new() { Quad9Reply = NameDoesNotExist }, new()])
        {
            Assert.Equal(
                ["One lookup, just now. It shows this lookup, not every lookup.", "An answer that arrived over an unencrypted stretch could be forged by someone on that stretch."],
                (await Quad9ProtocolTest.RunAsync(lookup, true, null, TimeLimit)).Captions);
        }
    }

    [Fact]
    public async Task TheTimeLimitGiven_IsTheOneEveryLookupGets()
    {
        FakeTestLookup lookup = new() { Quad9Reply = NameDoesNotExist, NamesTheServiceGivesItself = ["dns.google"] };

        await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfVpnAskedFirst: null, TimeSpan.FromSeconds(3));

        Assert.Equal([TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3)], lookup.TimeLimits);
    }

    [Fact]
    public void TheNamesAreFixed_AndTheBoundaryTakesNoName()
    {
        Assert.Equal("proto.on.quad9.net.", Quad9ProtocolTest.Quad9TestName);
        Assert.Equal("_dns.resolver.arpa.", Quad9ProtocolTest.DnsServiceNamesItselfName);

        // Nothing but the two fixed names can be looked up: no method of the boundary
        // takes a name or an address.
        Assert.All(
            typeof(IDnsTestLookup).GetMethods(),
            method => Assert.Equal([typeof(TimeSpan)], method.GetParameters().Select(parameter => parameter.ParameterType)));
    }

    private static DnsTestLookupResult NameDoesNotExist { get; } = new(DnsTestLookupOutcome.NameDoesNotExist, []);

    private static DnsTestLookupResult Answered(params string[][] records)
    {
        return new DnsTestLookupResult(DnsTestLookupOutcome.Answered, records);
    }

    private sealed class FakeTestLookup : IDnsTestLookup
    {
        public DnsTestLookupResult Quad9Reply { get; init; } = DnsTestLookupResult.NoReply;

        public IReadOnlyList<string> NamesTheServiceGivesItself { get; init; } = [];

        public int Quad9Lookups { get; private set; }

        public int SelfNamingLookups { get; private set; }

        public List<TimeSpan> TimeLimits { get; } = [];

        public Task<DnsTestLookupResult> LookUpQuad9TestTextAsync(TimeSpan timeLimit)
        {
            Quad9Lookups++;
            TimeLimits.Add(timeLimit);
            return Task.FromResult(Quad9Reply);
        }

        public Task<IReadOnlyList<string>> LookUpNamesTheDnsServiceGivesItselfAsync(TimeSpan timeLimit)
        {
            SelfNamingLookups++;
            TimeLimits.Add(timeLimit);
            return Task.FromResult(NamesTheServiceGivesItself);
        }
    }
}
