using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// How Windows reports that the test lookup left this PC, said on "Checked with Quad9"
/// and on Technical details (the approved plan: report only). The rules these
/// tests protect: a sentence is said only when Windows reported a transport; it says what
/// Windows reported and no more; and nothing decides a state from it.
/// </summary>
public sealed class TestLookupTransportTests
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(8);

    private static DnsTestLookupResult Answered(string text, LookupTransport transport) =>
        new(DnsTestLookupOutcome.Answered, [[text]]) { Transport = transport };

    private static DnsTestLookupResult NameDoesNotExist(LookupTransport transport) =>
        new(DnsTestLookupOutcome.NameDoesNotExist, []) { Transport = transport };

    [Theory]
    [InlineData(LookupTransport.PlainUdp, "Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC. It left this PC unencrypted.")]
    [InlineData(LookupTransport.PlainTcp, "Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC. It left this PC unencrypted.")]
    [InlineData(LookupTransport.DnsOverHttps, "Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC. It left this PC encrypted, over DNS over HTTPS.")]
    [InlineData(LookupTransport.DnsOverTls, "Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC. It left this PC encrypted, over DNS over TLS.")]
    [InlineData(LookupTransport.NotReported, "Quad9 did not answer this lookup. Another DNS service did. DNS Guardian cannot tell which from this PC.")]
    public async Task WhenAnotherServiceAnswered_TheSentenceSaysHowItLeft_OnlyWhenWindowsReportedIt(LookupTransport transport, string expectedSentence)
    {
        FakeLookup lookup = new(NameDoesNotExist(transport));

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfPreferredVpn: null, TimeLimit);

        Assert.Equal(expectedSentence, report.Sentence);
        Assert.Equal(transport, report.Transport);
    }

    [Fact]
    public async Task WhenQuad9Answered_TheEncryptedReportIsSaidAfterWhatQuad9Received()
    {
        FakeLookup lookup = new(Answered("doh", LookupTransport.DnsOverHttps));

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfPreferredVpn: null, TimeLimit);

        Assert.Equal("Quad9 answered, and received the lookup over DNS over HTTPS. It left this PC encrypted, over DNS over HTTPS.", report.Sentence);
    }

    [Fact]
    public async Task WhenWindowsHoldsNoEncryptionButReportsTheLookupEncrypted_TheDeviceOnTheWaySentenceIsNotSaid()
    {
        // Windows' own report says the PC encrypted it (an automatic upgrade of a well-known
        // server); the older sentence, that a device on the way did, would then be untrue.
        FakeLookup lookup = new(Answered("doh", LookupTransport.DnsOverHttps));

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(
            lookup, isFirstStopOnTheLocalNetwork: true, nameOfPreferredVpn: null, TimeLimit,
            doesWindowsHoldNoEncryptionForTheConnectionTheTestWentThrough: true);

        Assert.DoesNotContain("a device on the way", report.Sentence, StringComparison.Ordinal);
        Assert.EndsWith("It left this PC encrypted, over DNS over HTTPS.", report.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenWindowsHoldsNoEncryptionAndReportsTheLookupUnencrypted_TheDeviceOnTheWaySentenceStandsAlone()
    {
        FakeLookup lookup = new(Answered("doh", LookupTransport.PlainUdp));

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(
            lookup, isFirstStopOnTheLocalNetwork: true, nameOfPreferredVpn: null, TimeLimit,
            doesWindowsHoldNoEncryptionForTheConnectionTheTestWentThrough: true);

        Assert.Equal(
            "Quad9 answered, and received the lookup over DNS over HTTPS. It left this PC without DNS encryption, so a device on the way, usually your router, passed it on.",
            report.Sentence);
    }

    [Fact]
    public async Task WhenAVpnIsPreferred_NoTransportIsSaid_BecauseTheLookupLeftThroughTheTunnelNotTheConnection()
    {
        FakeLookup lookup = new(Answered("doh", LookupTransport.PlainUdp));

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: false, nameOfPreferredVpn: "WireGuard", TimeLimit);

        Assert.Equal(LookupTransport.IntoVpnTunnel, report.Transport);
        Assert.DoesNotContain("left this PC", report.Sentence, StringComparison.Ordinal);
        Assert.Equal(
            "The lookup went into a VPN's tunnel. How it travelled from there is not known.",
            LookupTransportDescriber.DescribeOnTechnicalDetails(report.Transport, hasTestLookupBeenMade: true));
        Assert.Null(LookupTransportDescriber.DescribeOnCheckedWithQuad9(report.Transport));
    }

    [Fact]
    public async Task WhenWindowsReportsNothing_TheOlderSentenceIsKept()
    {
        FakeLookup lookup = new(Answered("doh", LookupTransport.NotReported));

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(
            lookup, isFirstStopOnTheLocalNetwork: true, nameOfPreferredVpn: null, TimeLimit,
            doesWindowsHoldNoEncryptionForTheConnectionTheTestWentThrough: true);

        Assert.EndsWith("a device on the way, usually your router, passed it on.", report.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoReply_SaysNothingAboutHowItLeft()
    {
        FakeLookup lookup = new(new DnsTestLookupResult(DnsTestLookupOutcome.NoReply, []) { Transport = LookupTransport.DnsOverHttps });

        Quad9TestReport report = await Quad9ProtocolTest.RunAsync(lookup, isFirstStopOnTheLocalNetwork: true, nameOfPreferredVpn: null, TimeLimit);

        Assert.Equal("The test lookup got no reply.", report.Sentence);
        Assert.Equal(LookupTransport.NotReported, report.Transport);
    }

    [Theory]
    [InlineData(LookupTransport.PlainUdp, "Unencrypted (UDP), as Windows reported it.")]
    [InlineData(LookupTransport.PlainTcp, "Unencrypted (TCP), as Windows reported it.")]
    [InlineData(LookupTransport.DnsOverHttps, "Encrypted (DNS over HTTPS), as Windows reported it.")]
    [InlineData(LookupTransport.DnsOverTls, "Encrypted (DNS over TLS), as Windows reported it.")]
    public void TechnicalDetails_SaysWhatWindowsReported(LookupTransport transport, string expected)
    {
        Assert.Equal(expected, LookupTransportDescriber.DescribeOnTechnicalDetails(transport, hasTestLookupBeenMade: true));
    }

    [Theory]
    [InlineData(true, "Not reported by Windows for this lookup.")]
    [InlineData(false, "No test lookup has been made yet.")]
    public void TechnicalDetails_SaysWhenWindowsReportedNothing(bool hasTestLookupBeenMade, string expected)
    {
        Assert.Equal(expected, LookupTransportDescriber.DescribeOnTechnicalDetails(LookupTransport.NotReported, hasTestLookupBeenMade));
    }

    private sealed class FakeLookup(DnsTestLookupResult quad9Reply) : IDnsTestLookup
    {
        public Task<DnsTestLookupResult> LookUpQuad9TestTextAsync(TimeSpan timeLimit) => Task.FromResult(quad9Reply);

        public Task<IReadOnlyList<string>> LookUpNamesTheDnsServiceGivesItselfAsync(TimeSpan timeLimit) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }
}
