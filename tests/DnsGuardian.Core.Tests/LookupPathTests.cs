using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The strip on Home that draws the path a lookup takes (request 13, part B). The rules
/// these tests protect: from this PC a stretch's mark comes from Windows' settings;
/// beyond a local first stop it comes from Quad9's test and is otherwise "not known";
/// what comes from the test is said with the time; and only the order Microsoft states
/// is claimed.
/// </summary>
public sealed class LookupPathTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 10, 11, 17, 0, TimeSpan.Zero);
    private static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");
    private static readonly string[] TheTwoCaptions = [Quad9ProtocolTest.CaptionUnderEveryResult, Quad9ProtocolTest.CaptionAboutForgedAnswers];

    private static readonly NetworkAdapterDnsConfiguration EthernetOnRouter = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("192.168.10.1")]) with { Ipv4InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration EthernetWithQuad9 = CreateEthernetWithQuad9(allowsFallback: false);

    private static readonly NetworkAdapterDnsConfiguration Tunnel = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Quad9",
        ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = 5 };

    private static readonly NetworkAdapterDnsConfiguration Tailscale =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale") with { Ipv4InterfaceMetric = 5 };

    // ---- One line: the four cases of the drawing ---------------------------------------

    [Fact]
    public void AnOrdinaryHomeNetwork_IsReadableToTheRouter_AndNotKnownBeyondIt()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], testReport: null);

        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal(string.Empty, line.Heading);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], line.Stretches);
        Assert.Equal([new PathStop("Your router", PathStopKind.LocalNetwork), new PathStop("Not known", PathStopKind.NotKnown)], line.Stops);
        Assert.Equal("Readable on your network as far as the router. Beyond it, not known.", strip.Sentence);
    }

    [Fact]
    public void WithQuad9SetOnlyOnTheRouter_TheSecondStretchIsEncrypted_AsQuad9Reported()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverDnsOverHttps));

        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.Encrypted], line.Stretches);
        Assert.Equal("Quad9", line.Stops[1].Label);
        Assert.Equal("Readable on your network as far as the router. Encrypted from there to Quad9, as Quad9 reported at 11:17 AM.", strip.Sentence);
    }

    [Fact]
    public void WithQuad9SetOnThisPc_ThereIsNoStopBetween_AndNothingNeedsTheTest()
    {
        LookupPathStrip strip = Describe([EthernetWithQuad9], testReport: null);

        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal([PathStretchMark.Encrypted], line.Stretches);
        Assert.Equal([new PathStop("Quad9", PathStopKind.DnsService)], line.Stops);
        Assert.Equal("Encrypted from this PC all the way to Quad9.", strip.Sentence);
    }

    [Fact]
    public void WithFallbackAllowed_TheStretchCarriesThePartlySecuredLock()
    {
        LookupPathStrip strip = Describe([CreateEthernetWithQuad9(allowsFallback: true)], testReport: null);

        Assert.Equal([PathStretchMark.EncryptedWithFallback], strip.Lines[0].Stretches);
        Assert.Equal("Encrypted from this PC to Quad9, unless Windows falls back to unencrypted DNS.", strip.Sentence);
    }

    [Theory]
    [InlineData(Quad9TestOutcome.AnsweredOverPlainDns, PathStretchMark.Readable, "Quad9", "Readable on your network as far as the router. Readable from there to Quad9, as Quad9 reported at 11:17 AM.")]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverTls, PathStretchMark.Encrypted, "Quad9", "Readable on your network as far as the router. Encrypted from there to Quad9, as Quad9 reported at 11:17 AM.")]
    [InlineData(Quad9TestOutcome.AnsweredNotRecognized, PathStretchMark.NotKnown, "Quad9", "Readable on your network as far as the router. Beyond it Quad9 answers, as Quad9 reported at 11:17 AM; how lookups reach it is not known.")]
    [InlineData(Quad9TestOutcome.AnotherServiceAnswered, PathStretchMark.NotKnown, "Not known", "Readable on your network as far as the router. Beyond it, not known.")]
    [InlineData(Quad9TestOutcome.NoResult, PathStretchMark.NotKnown, "Not known", "Readable on your network as far as the router. Beyond it, not known.")]
    public void BeyondTheRouter_TheMarkAndTheServiceComeFromTheTest(Quad9TestOutcome outcome, PathStretchMark expectedMark, string expectedService, string expectedSentence)
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(outcome));

        Assert.Equal(expectedMark, strip.Lines[0].Stretches[1]);
        Assert.Equal(expectedService, strip.Lines[0].Stops[1].Label);
        Assert.Equal(expectedSentence, strip.Sentence);
    }

    [Fact]
    public void WhenTheDnsServiceNamesItself_ThatNameStandsAtTheEnd_AndTheSentenceSaysNamesItself()
    {
        Quad9TestReport named = Test(Quad9TestOutcome.AnotherServiceAnswered) with { NameTheDnsServiceGivesItself = "dns.google", ProviderOfThatName = "Google Public DNS" };
        Quad9TestReport unlisted = Test(Quad9TestOutcome.AnotherServiceAnswered) with { NameTheDnsServiceGivesItself = "resolver.example.net" };

        LookupPathStrip strip = Describe([EthernetOnRouter], named);
        Assert.Equal(new PathStop("Google Public DNS", PathStopKind.DnsService), strip.Lines[0].Stops[1]);
        Assert.Equal(PathStretchMark.NotKnown, strip.Lines[0].Stretches[1]);
        Assert.Equal("Readable on your network as far as the router. Beyond it, the DNS service names itself dns.google (Google Public DNS); how lookups reach it is not known.", strip.Sentence);

        Assert.Equal("resolver.example.net", Describe([EthernetOnRouter], unlisted).Lines[0].Stops[1].Label);
    }

    [Fact]
    public void WhileATestIsRunning_TheStretchItWillFillShowsTheQuestionMark_AndTheSentenceSaysAsking()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverDnsOverHttps), isTestRunning: true);

        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], strip.Lines[0].Stretches);
        Assert.Equal(LookupPathStrip.AskingQuad9, strip.Sentence);
    }

    [Fact]
    public void WithoutInternetAccess_NothingIsClaimed()
    {
        LookupPathStrip strip = Describe([EthernetWithQuad9], testReport: null, connectivityLevel: WindowsConnectivityLevel.None);

        Assert.All(strip.Lines, line => Assert.All(line.Stretches, mark => Assert.Equal(PathStretchMark.NotKnown, mark)));
        Assert.Equal("Not checked without Internet access.", strip.Sentence);
    }

    // ---- Several paths -------------------------------------------------------------------

    [Fact]
    public void WithAVpnAskedFirst_ThereIsALinePerPath_InTheOrderWindowsAsks()
    {
        LookupPathStrip strip = Describe(
            [EthernetWithQuad9, Tunnel, Tailscale],
            Test(Quad9TestOutcome.AnsweredOverPlainDns),
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        Assert.Equal(3, strip.Lines.Count);
        Assert.StartsWith("Asked first", strip.Lines[0].Heading, StringComparison.Ordinal);
        Assert.EndsWith("VPN \"Quad9\"", strip.Lines[0].Heading, StringComparison.Ordinal);
        Assert.StartsWith("Asked next", strip.Lines[1].Heading, StringComparison.Ordinal);
        Assert.EndsWith("Ethernet 2", strip.Lines[1].Heading, StringComparison.Ordinal);
        Assert.StartsWith("Asked for some names", strip.Lines[2].Heading, StringComparison.Ordinal);
        Assert.EndsWith("Tailscale", strip.Lines[2].Heading, StringComparison.Ordinal);
        Assert.Equal([PathStretchMark.InsideVpn], strip.Lines[0].Stretches);
        Assert.Equal("Quad9", strip.Lines[0].Stops[0].Label);
        Assert.Equal([PathStretchMark.Encrypted], strip.Lines[1].Stretches);
        Assert.Equal([PathStretchMark.InsideVpn], strip.Lines[2].Stretches);
        Assert.Equal("Its own DNS", strip.Lines[2].Stops[0].Label);
        Assert.Equal("Inside the VPN first, which DNS Guardian cannot see into. If it does not answer, lookups go encrypted to Quad9.", strip.Sentence);
    }

    [Fact]
    public void AVpnThatQuad9DidNotAnswerThrough_EndsAtItsOwnDns_AndTheTestSaysNothingAboutYourOwnLine()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter, Tunnel], Test(Quad9TestOutcome.AnotherServiceAnswered));

        Assert.Equal("Its own DNS", strip.Lines[0].Stops[0].Label);

        // The test's lookup went through the VPN: beyond the router nothing is known.
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], strip.Lines[1].Stretches);
        Assert.Equal("Inside the VPN first, which DNS Guardian cannot see into. If it does not answer, lookups leave this PC readable as far as the router.", strip.Sentence);
    }

    [Fact]
    public void BesideARuleForEveryName_YourConnectionCarriesNoOrderWord_AndTheSentenceDoesNotSayWhenItIsAsked()
    {
        LookupPathStrip strip = Describe(
            [EthernetWithQuad9],
            testReport: null,
            rules: [new NameResolutionRule(["."], [IPAddress.Parse("127.0.0.1")], null)]);

        Assert.Equal(2, strip.Lines.Count);
        Assert.StartsWith("Asked first", strip.Lines[0].Heading, StringComparison.Ordinal);
        Assert.EndsWith("Rule for every name", strip.Lines[0].Heading, StringComparison.Ordinal);
        Assert.StartsWith("Your connection", strip.Lines[1].Heading, StringComparison.Ordinal);
        Assert.Equal([PathStretchMark.ByRule], strip.Lines[0].Stretches);
        Assert.Equal("A program on this PC (127.0.0.1)", strip.Lines[0].Stops[0].Label);
        Assert.Equal("Sent by a rule to a program on this PC (127.0.0.1) first, which DNS Guardian cannot see into.", strip.Sentence);
        Assert.DoesNotContain("If it does not answer", strip.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void WithOnlyAVpnAskedForSomeNamesBeside_YourConnectionIsNotCalledFirstOrNext()
    {
        LookupPathStrip strip = Describe(
            [EthernetOnRouter, Tailscale],
            testReport: null,
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        Assert.Equal(2, strip.Lines.Count);
        Assert.StartsWith("Your connection", strip.Lines[0].Heading, StringComparison.Ordinal);
        Assert.StartsWith("Asked for some names", strip.Lines[1].Heading, StringComparison.Ordinal);
    }

    [Fact]
    public void AtMostFourLinesAreDrawn_AndTheRestAreCounted()
    {
        NetworkAdapterDnsConfiguration[] adapters =
        [
            EthernetOnRouter,
            .. Enumerable.Range(1, 5).Select(number => TestAdapters.Create(
                isOperational: true,
                TestAdapters.SoftwareEthernet,
                displayName: $"VPN {number}",
                ipv4DnsServers: [IPAddress.Parse($"10.{number}.0.1")]) with { Ipv4InterfaceMetric = 50 }),
        ];

        LookupPathStrip strip = Describe(adapters, testReport: null);

        Assert.Equal(4, strip.Lines.Count);
        Assert.Equal(2, strip.LinesNotShown);
        Assert.EndsWith("2 more on Details.", strip.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsConveyedByTheDrawingAlone()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverDnsOverHttps));

        Assert.Equal(
            "Readable on your network as far as the router. Encrypted from there to Quad9, as Quad9 reported at 11:17 AM. From this PC readable by others to Your router, then encrypted to Quad9.",
            strip.SpokenSentence);
    }

    // ---- Use Quad9 when Quad9 already answers through the router -------------------------

    [Fact]
    public void WhenQuad9AlreadyAnswersThroughTheRouter_UseQuad9StaysOffered_WithItsOwnReason()
    {
        HomeSummary onRouter = Summarize([EthernetOnRouter]);

        Assert.Equal(
            "Quad9 already answers through your router. Set here too, it stays if the router changes, and lookups leave this PC encrypted.",
            LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(onRouter, Test(Quad9TestOutcome.AnsweredOverDnsOverHttps)));
        Assert.True(onRouter.OffersUseQuad9);

        // Without a current result that says so, the ordinary lines stand.
        Assert.Null(LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(onRouter, null));
        Assert.Null(LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(onRouter, Test(Quad9TestOutcome.AnotherServiceAnswered)));
        Assert.Null(LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(Summarize([EthernetOnRouter, Tunnel]), Test(Quad9TestOutcome.AnsweredOverPlainDns)));
        Assert.Null(LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(Summarize([EthernetWithQuad9]), Test(Quad9TestOutcome.AnsweredOverDnsOverHttps)));
    }

    private static NetworkAdapterDnsConfiguration CreateEthernetWithQuad9(bool allowsFallback)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet 2",
            ipv4DnsServers: [Quad9Address],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Address, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: allowsFallback)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25 };
    }

    private static Quad9TestReport Test(Quad9TestOutcome outcome)
    {
        return new Quad9TestReport(outcome, Quad9ProtocolTest.DescribeOutcome(outcome, null), TheTwoCaptions);
    }

    private static HomeSummary Summarize(
        NetworkAdapterDnsConfiguration[] adapters,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules ?? [],
        };
        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely: false);
    }

    private static LookupPathStrip Describe(
        NetworkAdapterDnsConfiguration[] adapters,
        Quad9TestReport? testReport,
        bool isTestRunning = false,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null)
    {
        return LookupPathDescriber.Describe(Summarize(adapters, connectivityLevel, rules), testReport, "11:17 AM", isTestRunning);
    }
}
