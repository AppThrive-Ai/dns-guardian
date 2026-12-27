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
/// The strip on Home that draws the path a lookup takes (request 13, part B; as numbered
/// rows since request 16). The rules
/// these tests protect: from this PC a stretch's mark comes from Windows' settings;
/// beyond a local first stop it comes from Quad9's test and is otherwise "not known";
/// what comes from the test is said with the time; and only what was measured is
/// claimed: whose answer Windows uses, never an order of asking.
/// </summary>
public sealed class LookupPathTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 10, 11, 17, 0, TimeSpan.Zero);
    private static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");

    // The router of the home network in these tests: the default gateway of Ethernet 2,
    // and its DNS server where the network's own DNS is used.
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.10.1");
    private static readonly string[] LabelsOfDifferentProviders = ["Quad9", "Cloudflare", "Not known", "Its own DNS"];
    private static readonly string[] TheTwoCaptions = [Quad9ProtocolTest.CaptionUnderEveryResult, Quad9ProtocolTest.CaptionAboutForgedAnswers];

    private static readonly NetworkAdapterDnsConfiguration EthernetOnRouter = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("192.168.10.1")]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };

    private static readonly NetworkAdapterDnsConfiguration EthernetWithQuad9 = CreateEthernetWithQuad9(allowsFallback: false);

    private static readonly NetworkAdapterDnsConfiguration Tunnel = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Quad9",
        ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = 5, AdapterDescription = "WireGuard Tunnel" };

    private static readonly NetworkAdapterDnsConfiguration Tailscale =
        TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tailscale") with { Ipv4InterfaceMetric = 5 };

    // ---- One line: the four cases of the drawing ---------------------------------------

    [Fact]
    public void AnOrdinaryHomeNetwork_IsReadableToTheRouter_AndNotKnownBeyondIt()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], testReport: null);

        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal("Ethernet 2", line.StartLabel);
        Assert.Equal(AdapterCategory.PhysicalEthernet, line.StartCategory);
        Assert.Null(line.OrderNumber);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], line.Stretches);
        Assert.Equal([new PathStop("Your router", PathStopKind.LocalNetwork), new PathStop("Not known", PathStopKind.NotKnown)], WithoutHoverText(line.Stops));
        Assert.Equal("Readable as far as your router. How lookups travel after that is not known.", strip.Sentence);
    }

    [Fact]
    public void WithQuad9SetOnlyOnTheRouter_TheSecondStretchIsEncrypted_AsQuad9Reported()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverDnsOverHttps));

        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.Encrypted], line.Stretches);
        Assert.Equal("Quad9", line.Stops[1].Label);
        Assert.Equal("Readable as far as your router. Encrypted from there to Quad9.", strip.Sentence);
    }

    [Fact]
    public void WithQuad9SetOnThisPc_TheRouterIsDrawnPassingLookupsOn_AndNothingNeedsTheTest()
    {
        LookupPathStrip strip = Describe([EthernetWithQuad9], testReport: null);

        // The same shape as every row of a connection of the person's own: the
        // connection, the first stop on the network, the DNS service (owner,
        // 2026-12-13). Windows' setting covers the whole way, so both stretches carry
        // its mark.
        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal([PathStretchMark.Encrypted, PathStretchMark.Encrypted], line.Stretches);
        Assert.Equal([new PathStop("Your router", PathStopKind.OnTheWay), new PathStop("Quad9", PathStopKind.DnsService)], WithoutHoverText(line.Stops));
        Assert.Equal(PathStopPlace.Router, line.Stops[0].Place);
        Assert.Equal(PathEndMark.Encrypted, line.EndMark);
        // The sentence would only repeat the header, "Lookups go to Quad9, encrypted."
        // (request 17, part D). It is kept for a window too narrow for the drawing.
        Assert.Empty(strip.Explainer);
        Assert.Equal(["Encrypted from this PC all the way to Quad9."], strip.ExplainerInPlaceOfTheDrawing);
        Assert.Equal("Ethernet 2: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9.", strip.SpokenSentence);
    }

    [Fact]
    public void WithFallbackAllowed_TheStretchCarriesThePartlySecuredLock()
    {
        LookupPathStrip strip = Describe([CreateEthernetWithQuad9(allowsFallback: true)], testReport: null);

        Assert.Equal([PathStretchMark.EncryptedWithFallback, PathStretchMark.EncryptedWithFallback], strip.Lines[0].Stretches);
        Assert.Equal("passes these lookups on and cannot read them, unless Windows falls back to unencrypted DNS", strip.Lines[0].Stops[0].WhatItDoes);
        Assert.Equal(PathEndMark.EncryptedWithFallback, strip.Lines[0].EndMark);
        Assert.Equal("Encrypted from this PC to Quad9, unless Windows falls back to unencrypted DNS.", strip.Sentence);
    }

    [Theory]
    [InlineData(Quad9TestOutcome.AnsweredOverPlainDns, PathStretchMark.Readable, "Quad9", "Readable as far as your router. Readable from there to Quad9.")]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverTls, PathStretchMark.Encrypted, "Quad9", "Readable as far as your router. Encrypted from there to Quad9.")]
    [InlineData(Quad9TestOutcome.AnsweredNotRecognized, PathStretchMark.NotKnown, "Quad9", "Readable as far as your router. Quad9 answers beyond it; how lookups reach it is not known.")]
    [InlineData(Quad9TestOutcome.AnotherServiceAnswered, PathStretchMark.NotKnown, "Not known", "Readable as far as your router. How lookups travel after that is not known.")]
    [InlineData(Quad9TestOutcome.NoResult, PathStretchMark.NotKnown, "Not known", "Readable as far as your router. How lookups travel after that is not known.")]
    public void BeyondTheRouter_TheMarkAndTheServiceComeFromTheTest(Quad9TestOutcome outcome, PathStretchMark expectedMark, string expectedService, string expectedSentence)
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(outcome));

        Assert.Equal(expectedMark, strip.Lines[0].Stretches[1]);
        Assert.Equal(expectedService, strip.Lines[0].Stops[1].Label);
        Assert.Equal(expectedSentence, strip.Sentence);
    }

    [Fact]
    public void WhenTheDnsServiceNamesItself_ThatNameStandsAtTheEnd_AndTheSentenceStaysShort()
    {
        Quad9TestReport named = Test(Quad9TestOutcome.AnotherServiceAnswered) with { NameTheDnsServiceGivesItself = "dns.google", ProviderOfThatName = "Google Public DNS" };
        Quad9TestReport unlisted = Test(Quad9TestOutcome.AnotherServiceAnswered) with { NameTheDnsServiceGivesItself = "resolver.example.net" };

        LookupPathStrip strip = Describe([EthernetOnRouter], named);
        Assert.Equal(new PathStop("Google Public DNS", PathStopKind.DnsService), strip.Lines[0].Stops[1] with { HoverText = null });
        Assert.Equal(PathStretchMark.NotKnown, strip.Lines[0].Stretches[1]);
        Assert.Equal("Readable as far as your router. How lookups travel after that is not known.", strip.Sentence);

        Assert.Equal("resolver.example.net", Describe([EthernetOnRouter], unlisted).Lines[0].Stops[1].Label);
    }

    [Fact]
    public void WhileATestIsStillToAnswer_TheStretchItWillFillAndTheEndAreShownAsBeingChecked_NotAsNotKnown()
    {
        // Running, or still to be made: either way there is no answer yet, and "not
        // known" would be a finding the app has not made (owner decision 145).
        LookupPathStrip strip = Describe([EthernetOnRouter], testReport: null, isTestPending: true);

        Assert.Equal([PathStretchMark.Readable, PathStretchMark.BeingChecked], strip.Lines[0].Stretches);
        Assert.Equal(new PathStop("Asking Quad9…", PathStopKind.BeingChecked), strip.Lines[0].Stops[1] with { HoverText = null, SpokenLabel = null });
        Assert.Equal(PathEndMark.BeingChecked, strip.Lines[0].EndMark);

        // What Windows' settings say of the first stretch is known at once and stays.
        Assert.Equal("Readable as far as your router. Asking Quad9 where lookups go from there.", strip.Sentence);
        Assert.Equal(
            "Ethernet 2: readable by others to your router, which answers these lookups and passes them on, then on to a DNS service that is being checked. Asking Quad9…",
            strip.SpokenSentence);
    }

    [Fact]
    public void WhileATestIsStillToAnswer_ARowThatDoesNotDependOnIt_IsDrawnAndSaidAsWithoutOne()
    {
        // DNS servers of a provider, set on this PC: Windows' settings say all there
        // is to draw, and the test adds nothing on Home.
        LookupPathStrip pending = Describe([EthernetWithQuad9], testReport: null, isTestPending: true);
        LookupPathStrip settled = Describe([EthernetWithQuad9], testReport: null);

        Assert.Equal(settled.Lines[0].Stretches, pending.Lines[0].Stretches);
        Assert.Equal(settled.Lines[0].Stops.Select(stop => stop.Label), pending.Lines[0].Stops.Select(stop => stop.Label));
        Assert.Equal(settled.Explainer, pending.Explainer);
        Assert.Equal(settled.SpokenSentence, pending.SpokenSentence);
        Assert.DoesNotContain("Asking Quad9", pending.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutInternetAccess_NothingIsClaimed()
    {
        LookupPathStrip strip = Describe([EthernetWithQuad9], testReport: null, connectivityLevel: WindowsConnectivityLevel.None);

        Assert.All(strip.Lines, line => Assert.All(line.Stretches, mark => Assert.Equal(PathStretchMark.NotKnown, mark)));
        Assert.Equal("Not checked without Internet access.", strip.Sentence);
    }

    [Fact]
    public void WithoutInternetAccessAndWithoutAConnection_ThereIsNoPathAndNoSentence()
    {
        // Every adapter off. Home shows its card Details where the path would be.
        LookupPathStrip strip = Describe([], testReport: null, connectivityLevel: WindowsConnectivityLevel.None);

        Assert.Empty(strip.Lines);
        Assert.Empty(strip.Explainer);
        Assert.Equal(string.Empty, strip.SpokenSentence);
    }

    // ---- Several paths: numbered rows (request 16) -----------------------------------------

    [Fact]
    public void WithAVpnAskedFirst_TheVpnIsRow1_YourConnectionRow2_AndAVpnAskedForSomeNamesHasNoRow()
    {
        LookupPathStrip strip = Describe(
            [EthernetWithQuad9, Tunnel, Tailscale],
            Test(Quad9TestOutcome.AnsweredOverPlainDns),
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        Assert.Equal(2, strip.Lines.Count);

        // The VPN is named as Windows names the device, not by the adapter's own name,
        // which here is a provider's.
        Assert.Equal("WireGuard Tunnel", strip.Lines[0].StartLabel);
        Assert.Equal(AdapterCategory.Virtual, strip.Lines[0].StartCategory);
        Assert.Equal(1, strip.Lines[0].OrderNumber);
        Assert.Equal([PathStretchMark.InsideVpn], strip.Lines[0].Stretches);
        Assert.Equal("Quad9", strip.Lines[0].Stops[0].Label);
        Assert.Equal(PathEndMark.NotSeenInto, strip.Lines[0].EndMark);

        Assert.Equal("Ethernet 2", strip.Lines[1].StartLabel);
        Assert.Equal(AdapterCategory.PhysicalEthernet, strip.Lines[1].StartCategory);
        Assert.Equal(2, strip.Lines[1].OrderNumber);
        // The person's own connection keeps its three parts beside a VPN; the VPN's
        // row has no middle stop.
        Assert.Equal([PathStretchMark.Encrypted, PathStretchMark.Encrypted], strip.Lines[1].Stretches);
        Assert.Equal(["Your router", "Quad9"], strip.Lines[1].Stops.Select(stop => stop.Label));
        Assert.Single(strip.Lines[0].Stops);
        Assert.Equal(PathEndMark.Encrypted, strip.Lines[1].EndMark);

        Assert.Equal(
            ["Windows uses 1's answer if it has one, and may ask 2 at the same time.", "DNS Guardian cannot see inside this VPN.", "Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at 11:17 AM."],
            strip.Explainer);
        Assert.DoesNotContain(strip.Lines, line => line.StartLabel.Contains("Tailscale", StringComparison.Ordinal));
        Assert.Equal(0, strip.LinesNotShown);
    }

    [Fact]
    public void ForAScreenReader_TheRowsCarryNoOrderWords_AndTheSentenceNamesThem()
    {
        LookupPathStrip strip = Describe([EthernetWithQuad9, Tunnel], testReport: null);

        // The rows carry no order words: Windows was measured to ask both connections
        // at the same moment (owner, 2026-12-27). The sentence under the drawing is
        // read once, with the rows' names in place of 1 and 2.
        Assert.Equal(
            "WireGuard Tunnel: inside the VPN to its own DNS. Ethernet 2: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9. "
            + "Windows uses WireGuard Tunnel's answer if it has one, and may ask Ethernet 2 at the same time. DNS Guardian cannot see inside this VPN.",
            strip.SpokenSentence);

        // What is drawn still carries the numbers and their sentence.
        Assert.Equal("Windows uses 1's answer if it has one, and may ask 2 at the same time.", strip.Explainer[0]);
    }

    [Fact]
    public void ForAScreenReader_ATunnelThatAlwaysEncryptsIsSaidToEncryptOnce()
    {
        NetworkAdapterDnsConfiguration wireGuardTunnel = Tunnel with { IsMadeByWireGuardDriver = true };

        // The row's sentence says "encrypted inside the VPN"; "WireGuard encrypts what
        // goes through it" after it said the same again.
        Assert.Equal(
            "WireGuard Tunnel: encrypted inside the VPN to its own DNS. Ethernet 2: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9. "
            + "Windows uses WireGuard Tunnel's answer if it has one, and may ask Ethernet 2 at the same time. Beyond the VPN, DNS Guardian cannot see.",
            Describe([EthernetWithQuad9, wireGuardTunnel], testReport: null).SpokenSentence);
        Assert.Equal(
            "WireGuard Tunnel: encrypted inside the VPN to Quad9. Ethernet 2: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Quad9. "
            + "Windows uses WireGuard Tunnel's answer if it has one, and may ask Ethernet 2 at the same time. Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at 11:17 AM.",
            Describe([EthernetWithQuad9, wireGuardTunnel], Test(Quad9TestOutcome.AnsweredOverPlainDns)).SpokenSentence);

        // A VPN the app cannot vouch for keeps its sentence: the row does not say it.
        Assert.EndsWith(
            " DNS Guardian cannot see inside this VPN. Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at 11:17 AM.",
            Describe([EthernetWithQuad9, Tunnel], Test(Quad9TestOutcome.AnsweredOverPlainDns)).SpokenSentence,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AVpnThatQuad9DidNotAnswerThrough_EndsAtItsOwnDns_AndTheTestSaysNothingAboutYourOwnRow()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter, Tunnel], Test(Quad9TestOutcome.AnotherServiceAnswered));

        Assert.Equal("Its own DNS", strip.Lines[0].Stops[0].Label);

        // The test's lookup went through the VPN: beyond the router nothing is known.
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], strip.Lines[1].Stretches);
        Assert.Equal(PathEndMark.NotKnown, strip.Lines[1].EndMark);
        Assert.Equal(["Windows uses 1's answer if it has one, and may ask 2 at the same time.", "DNS Guardian cannot see inside this VPN."], strip.Explainer);
    }

    [Fact]
    public void BesideARuleForEveryName_TheRuleIsRow1_AndYourConnectionCarriesNoNumber()
    {
        LookupPathStrip strip = Describe(
            [EthernetWithQuad9],
            testReport: null,
            rules: [new NameResolutionRule(["."], [IPAddress.Parse("127.0.0.1")], null)]);

        Assert.Equal(2, strip.Lines.Count);
        Assert.Equal("Rule for every name", strip.Lines[0].StartLabel);
        Assert.Null(strip.Lines[0].StartCategory);
        Assert.Equal(1, strip.Lines[0].OrderNumber);
        Assert.Equal([PathStretchMark.ByRule], strip.Lines[0].Stretches);
        Assert.Equal("A program on this PC (127.0.0.1)", strip.Lines[0].Stops[0].Label);
        Assert.Equal(PathEndMark.NotSeenInto, strip.Lines[0].EndMark);

        // A rule was measured to send the names it covers to its own servers alone
        // (owner, 2026-12-27): your own connection gets no number.
        Assert.Null(strip.Lines[1].OrderNumber);
        Assert.Equal(["1 is asked instead of your connections' own DNS servers."], strip.Explainer);
        Assert.EndsWith("The rule for every name is asked instead of your connections' own DNS servers.", strip.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void AVpnThatARuleSendsEveryNameTo_IsRow1_AndYourConnectionCarriesNoNumber()
    {
        LookupPathStrip strip = Describe(
            [EthernetWithQuad9, Tunnel],
            testReport: null,
            rules: [new NameResolutionRule(["."], [IPAddress.Parse("10.2.0.1")], Tunnel.AdapterId)]);

        Assert.Equal(2, strip.Lines.Count);
        Assert.Equal("WireGuard Tunnel", strip.Lines[0].StartLabel);
        Assert.Equal(1, strip.Lines[0].OrderNumber);

        // The owner's choice (2026-12-27): row 2 loses its number, as beside a rule,
        // and nothing is said of Windows asking your own connection.
        Assert.Null(strip.Lines[1].OrderNumber);
        Assert.Equal(["A rule sends every name to 1.", "DNS Guardian cannot see inside this VPN."], strip.Explainer);
        Assert.EndsWith("A rule sends every name to WireGuard Tunnel. DNS Guardian cannot see inside this VPN.", strip.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void WithOnlyAVpnAskedForSomeNamesBeside_HomeShowsOneRow_AsOnTheOwnersPc()
    {
        // Ethernet 2 and Tailscale, which rules send some names to: Tailscale carries
        // no ordinary lookups and has no row on Home (owner, 2026-12-10).
        LookupPathStrip strip = Describe(
            [EthernetOnRouter, Tailscale],
            Test(Quad9TestOutcome.AnsweredOverDnsOverHttps),
            rules: [new NameResolutionRule([".ts.net"], [IPAddress.Parse("100.100.100.100")], Tailscale.AdapterId)]);

        LookupPathLine row = Assert.Single(strip.Lines);
        Assert.Equal("Ethernet 2", row.StartLabel);
        Assert.Null(row.OrderNumber);
        Assert.False(strip.HasOrderNumbers);
        Assert.Equal(
            ["Readable as far as your router. Encrypted from there to Quad9."],
            strip.Explainer);
    }

    [Fact]
    public void ATunnelMadeByWireGuardsOwnDriver_IsDrawnEncrypted_AndStillEndsInThePlate()
    {
        NetworkAdapterDnsConfiguration wireGuardTunnel = Tunnel with { IsMadeByWireGuardDriver = true };

        LookupPathStrip strip = Describe([EthernetWithQuad9, wireGuardTunnel], testReport: null);

        Assert.Equal([PathStretchMark.InsideEncryptingVpn], strip.Lines[0].Stretches);

        // Encrypted through the tunnel says nothing about what happens beyond it.
        Assert.Equal(PathEndMark.NotSeenInto, strip.Lines[0].EndMark);
        Assert.Equal(
            ["Windows uses 1's answer if it has one, and may ask 2 at the same time.", "WireGuard encrypts what goes through it. Beyond it, DNS Guardian cannot see."],
            strip.Explainer);
        Assert.StartsWith("WireGuard Tunnel: encrypted inside the VPN to its own DNS.", strip.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void WhileATestIsStillToAnswer_TheEndOfAVpnThatIsAskedFirstIsBeingChecked_AndItsStretchKeepsItsPill()
    {
        // The test's lookup goes through the VPN, and its answer can put Quad9 at the
        // end of the VPN's row: until then "Its own DNS" and "Beyond it, DNS Guardian
        // cannot see" would be findings not yet made (owner, 2026-12-14).
        NetworkAdapterDnsConfiguration wireGuardTunnel = Tunnel with { IsMadeByWireGuardDriver = true };

        LookupPathStrip strip = Describe([EthernetWithQuad9, wireGuardTunnel], testReport: null, isTestPending: true);
        Assert.Equal([PathStretchMark.InsideEncryptingVpn], strip.Lines[0].Stretches);
        Assert.Equal(new PathStop("Asking Quad9…", PathStopKind.BeingChecked), strip.Lines[0].Stops[0] with { HoverText = null, SpokenLabel = null });
        Assert.Equal(PathEndMark.BeingChecked, strip.Lines[0].EndMark);
        Assert.Equal(
            ["Windows uses 1's answer if it has one, and may ask 2 at the same time.", "WireGuard encrypts what goes through it.", "Asking Quad9 what lies beyond it."],
            strip.Explainer);
        Assert.StartsWith("WireGuard Tunnel: encrypted inside the VPN to a DNS service that is being checked.", strip.SpokenSentence, StringComparison.Ordinal);
        Assert.EndsWith(" Asking Quad9…", strip.SpokenSentence, StringComparison.Ordinal);

        // The person's own connection, row 2, is not the way the test took: it is
        // drawn from Windows' settings and does not wait.
        Assert.Equal(Describe([EthernetWithQuad9, wireGuardTunnel], testReport: null).Lines[1].Stretches, strip.Lines[1].Stretches);

        // A VPN the app cannot see into keeps saying so, which is true whatever Quad9 answers.
        Assert.Equal(
            ["Windows uses 1's answer if it has one, and may ask 2 at the same time.", "DNS Guardian cannot see inside this VPN.", "Asking Quad9 what lies beyond it."],
            Describe([EthernetWithQuad9, Tunnel], testReport: null, isTestPending: true).Explainer);

        // Once it has answered, the row is as before.
        Assert.Equal("Its own DNS", Describe([EthernetWithQuad9, wireGuardTunnel], Test(Quad9TestOutcome.AnotherServiceAnswered)).Lines[0].Stops[0].Label);
    }

    [Fact]
    public void WhenQuad9AnsweredWithPlainDnsThroughTheVpn_TheExplainerSaysWhatWentOnBeyondTheTunnel()
    {
        NetworkAdapterDnsConfiguration wireGuardTunnel = Tunnel with { IsMadeByWireGuardDriver = true };
        Quad9TestReport plain = Test(Quad9TestOutcome.AnsweredOverPlainDns);

        Assert.Equal(
            [
                "Windows uses 1's answer if it has one, and may ask 2 at the same time.",
                "WireGuard encrypts what goes through it.",
                "Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at 11:17 AM.",
            ],
            Describe([EthernetWithQuad9, wireGuardTunnel], plain).Explainer);
        Assert.Equal(
            [
                "Windows uses 1's answer if it has one, and may ask 2 at the same time.",
                "DNS Guardian cannot see inside this VPN.",
                "Beyond the tunnel the lookup was plain DNS, and Quad9 answered it at 11:17 AM.",
            ],
            Describe([EthernetWithQuad9, Tunnel], plain).Explainer);

        // In that case only: any other answer, or none, leaves the sentences about the
        // tunnel as they were.
        Assert.Equal(
            ["Windows uses 1's answer if it has one, and may ask 2 at the same time.", "WireGuard encrypts what goes through it. Beyond it, DNS Guardian cannot see."],
            Describe([EthernetWithQuad9, wireGuardTunnel], Test(Quad9TestOutcome.AnotherServiceAnswered)).Explainer);
        Assert.DoesNotContain("Beyond the tunnel", Describe([EthernetWithQuad9, Tunnel], Test(Quad9TestOutcome.AnsweredOverDnsOverHttps)).Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void AnyOtherVpn_StaysNeutral_WhateverItIsCalled()
    {
        // Named and described like WireGuard, but Windows does not report WireGuard's
        // driver: nothing is decided by a name.
        NetworkAdapterDnsConfiguration lookalike = Tunnel with { AdapterDisplayName = "WireGuard", AdapterDescription = "WireGuard Tunnel" };

        LookupPathStrip strip = Describe([EthernetWithQuad9, lookalike], testReport: null);

        Assert.Equal([PathStretchMark.InsideVpn], strip.Lines[0].Stretches);
        Assert.Contains(LookupPathDescriber.CannotSeeInsideThisVpn, strip.Explainer);
    }

    [Fact]
    public void ASinglePath_HasNoNumber_AlsoWhenItIsAVpnOrARule()
    {
        Assert.Null(Assert.Single(Describe([Tunnel], testReport: null).Lines).OrderNumber);
        Assert.Equal(["Inside the VPN, which DNS Guardian cannot see into."], Describe([Tunnel], testReport: null).Explainer);
    }

    [Fact]
    public void TwoTunnelsOfOneProduct_AreToldApartByTheAdaptersNameInQuotationMarks()
    {
        NetworkAdapterDnsConfiguration secondTunnel = TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Office",
            ipv4DnsServers: [IPAddress.Parse("10.3.0.1")]) with { Ipv4InterfaceMetric = 50, AdapterDescription = "WireGuard Tunnel" };

        HomeSummary summary = Summarize([EthernetWithQuad9, Tunnel, secondTunnel]);
        LookupPathStrip strip = LookupPathDescriber.Describe(summary, null, "11:17 AM", isTestPending: false);

        Assert.Equal(
            ["WireGuard Tunnel \"Quad9\"", "Ethernet 2", "WireGuard Tunnel \"Office\""],
            strip.Lines.Select(line => line.StartLabel));
        // A third connection with its own DNS servers is numbered by its metric (50) too.
        Assert.Equal([1, 2, 3], strip.Lines.Select(line => line.OrderNumber));
    }

    [Fact]
    public void AVpnThatWindowsDoesNotIdentify_IsNamedByItsAdapter()
    {
        NetworkAdapterDnsConfiguration unidentified = Tunnel with { AdapterDescription = string.Empty };

        Assert.Equal("Quad9", Describe([EthernetWithQuad9, unidentified], testReport: null).Lines[0].StartLabel);
    }

    [Theory]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverHttps, PathEndMark.Encrypted)]
    [InlineData(Quad9TestOutcome.AnsweredOverPlainDns, PathEndMark.PlainDns)]
    [InlineData(Quad9TestOutcome.AnsweredNotRecognized, PathEndMark.NotKnown)]
    [InlineData(Quad9TestOutcome.AnotherServiceAnswered, PathEndMark.NotKnown)]
    public void TheMarkAtTheEndOfARow_IsEarnedByHowTheLookupArrives_NotByTheProvider(Quad9TestOutcome outcome, PathEndMark expectedEndMark)
    {
        // Quad9 only on the router: the row can end in the closed lock while the state
        // at the top is DNS Not Secured, because the first stretch is readable.
        Assert.Equal(expectedEndMark, Describe([EthernetOnRouter], Test(outcome)).Lines[0].EndMark);
    }

    [Fact]
    public void SetOnThisPc_TheEndMarkFollowsWindowsSettings()
    {
        Assert.Equal(PathEndMark.Encrypted, Describe([EthernetWithQuad9], testReport: null).Lines[0].EndMark);
        Assert.Equal(PathEndMark.EncryptedWithFallback, Describe([CreateEthernetWithQuad9(allowsFallback: true)], testReport: null).Lines[0].EndMark);
        Assert.Equal(PathEndMark.NotKnown, Describe([EthernetOnRouter], testReport: null).Lines[0].EndMark);
    }

    // ---- The mark at the end says how the lookup got there, never who answered it -------
    // (owner, 2026-12-10; docs/ux-brief.md, section 6, decision 56)

    [Fact]
    public void ArrivingEncrypted_EarnsTheClosedLock_ForAnyProvider()
    {
        IPAddress cloudflare = IPAddress.Parse("1.1.1.1");
        NetworkAdapterDnsConfiguration ethernetWithCloudflare = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet 2",
            ipv4DnsServers: [cloudflare],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(cloudflare, "https://cloudflare-dns.com/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        LookupPathLine toCloudflare = Describe([ethernetWithCloudflare], testReport: null).Lines[0];
        LookupPathLine toQuad9 = Describe([EthernetWithQuad9], testReport: null).Lines[0];
        LookupPathLine throughTheRouterToQuad9 = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverDnsOverTls)).Lines[0];

        Assert.Equal("Cloudflare", toCloudflare.Stops[^1].Label);
        Assert.Equal(PathEndMark.Encrypted, toCloudflare.EndMark);
        Assert.Equal(PathEndMark.Encrypted, toQuad9.EndMark);
        Assert.Equal(PathEndMark.Encrypted, throughTheRouterToQuad9.EndMark);
    }

    [Fact]
    public void TravellingAsPlainDns_EarnsTheOpenLock_AlsoWhenQuad9Answers()
    {
        // Being answered by Quad9 is not the same as being protected on the way.
        // A router that forwards plain DNS to Quad9, and no VPN asked first:
        LookupPathLine throughTheRouter = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverPlainDns)).Lines[0];
        Assert.Equal("Quad9", throughTheRouter.Stops[^1].Label);
        Assert.Equal(PathEndMark.PlainDns, throughTheRouter.EndMark);

        // Quad9's address set on this PC without encryption:
        NetworkAdapterDnsConfiguration ethernetWithPlainQuad9 = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet 2",
            ipv4DnsServers: [Quad9Address],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);
        LookupPathLine plainFromThisPc = Describe([ethernetWithPlainQuad9], testReport: null).Lines[0];
        Assert.Equal("Quad9", plainFromThisPc.Stops[^1].Label);
        Assert.Equal(PathEndMark.PlainDns, plainFromThisPc.EndMark);
    }

    [Fact]
    public void InsideAVpn_ThePlateStands_WhateverTheTestAnswered_AndWhateverTheTunnel()
    {
        // The request was plain DNS, but a tunnel carried it and the app cannot see
        // where the tunnel ends: neither lock is earned, also when Quad9 answered and
        // also when the tunnel itself always encrypts.
        NetworkAdapterDnsConfiguration wireGuardTunnel = Tunnel with { IsMadeByWireGuardDriver = true };
        foreach (Quad9TestOutcome outcome in (Quad9TestOutcome[])[Quad9TestOutcome.AnsweredOverPlainDns, Quad9TestOutcome.AnsweredOverDnsOverHttps, Quad9TestOutcome.AnotherServiceAnswered])
        {
            Assert.Equal(PathEndMark.NotSeenInto, Describe([EthernetWithQuad9, Tunnel], Test(outcome)).Lines[0].EndMark);
            Assert.Equal(PathEndMark.NotSeenInto, Describe([EthernetWithQuad9, wireGuardTunnel], Test(outcome)).Lines[0].EndMark);
        }

        Assert.Equal("Quad9", Describe([EthernetWithQuad9, Tunnel], Test(Quad9TestOutcome.AnsweredOverPlainDns)).Lines[0].Stops[^1].Label);
    }

    [Fact]
    public void TheMarkNeverChangesBecauseOfWhoTheProviderIs()
    {
        // The same way of arriving gives the same mark for every stop's label.
        foreach (PathStretchMark lastStretch in Enum.GetValues<PathStretchMark>())
        {
            PathEndMark[] marks = LabelsOfDifferentProviders
                .Select(label => new LookupPathLine("Ethernet 2", AdapterCategory.PhysicalEthernet, null, [lastStretch], [new PathStop(label, PathStopKind.DnsService)]).EndMark)
                .Distinct()
                .ToArray();
            Assert.Single(marks);
        }
    }

    [Fact]
    public void AtMostFourRowsAreDrawn_AndTheRestAreCounted()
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
        Assert.Contains("2 more on Details.", strip.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsConveyedByTheDrawingAlone()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverDnsOverHttps));

        // The row's sentence says it all. The sentence under the drawing ("Readable
        // as far as your router. Encrypted from there to Quad9.") was read after it
        // and said the same again (acceptance run on build 0.1.1168.0).
        Assert.Equal(
            "Ethernet 2: readable by others to your router, which answers these lookups and passes them on, then encrypted to Quad9.",
            strip.SpokenSentence);
        Assert.Equal("Readable as far as your router. Encrypted from there to Quad9.", strip.Sentence);
    }

    [Fact]
    public void ForAScreenReader_TheSentenceUnderTheDrawingIsReadOnlyWhereItAddsSomething()
    {
        // While Quad9 is being asked, and without Internet access, it says what the
        // row cannot.
        Assert.EndsWith(" Asking Quad9…", Describe([EthernetOnRouter], testReport: null, isTestPending: true).SpokenSentence, StringComparison.Ordinal);
        Assert.Equal(
            "Ethernet 2: how lookups travel is not known. Not checked without Internet access.",
            Describe([EthernetOnRouter], testReport: null, connectivityLevel: WindowsConnectivityLevel.None).SpokenSentence);
    }

    // ---- Use Quad9 when Quad9 already answers through the router -------------------------

    [Fact]
    public void WhenQuad9AlreadyAnswersThroughTheRouter_UseQuad9StaysOffered_WithItsOwnReason()
    {
        HomeSummary onRouter = Summarize([EthernetOnRouter]);

        Assert.Equal(
            "Sets Quad9 on this PC, so lookups are encrypted as they leave it, even if the router changes. Windows asks you first, and you can undo it.",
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
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };
    }

    // ---- Hover text on the strip's pictures (owner, 2026-12-10) ---------------------------
    // Each repeats facts that Details shows and adds none.

    [Fact]
    public void BehindARouter_TheStartSaysTheConnection_TheRouterItsAddress_AndTheEndThatItIsNotKnown()
    {
        LookupPathLine line = Assert.Single(Describe([EthernetOnRouter], testReport: null).Lines);

        Assert.Equal(Lines("Ethernet 2", "Test adapter description", "DNS servers: Provided by the network."), line.StartHoverText);
        Assert.Equal(Lines("IPv4: 192.168.10.1", "Provided by the network.", "Answers these lookups and passes them on."), line.Stops[0].HoverText);
        Assert.Equal("Which DNS service answers behind this stop is not known from this PC.", line.Stops[1].HoverText);
    }

    [Fact]
    public void BehindARouter_AnEndKnownFromTheTest_SaysSo_AndGivesNoAddress()
    {
        PathStop quad9 = Describe([EthernetOnRouter], Test(Quad9TestOutcome.AnsweredOverPlainDns)).Lines[0].Stops[1];
        Assert.Equal("Quad9 answered a test lookup at 11:17 AM. Its addresses are not known from this PC.", quad9.HoverText);

        Quad9TestReport named = Test(Quad9TestOutcome.AnotherServiceAnswered) with { NameTheDnsServiceGivesItself = "dns.google", ProviderOfThatName = "Google Public DNS" };
        PathStop google = Describe([EthernetOnRouter], named).Lines[0].Stops[1];
        Assert.Equal("The DNS service named itself dns.google (Google Public DNS) when asked at 11:17 AM. Its addresses are not known from this PC.", google.HoverText);

        Assert.All((PathStop[])[quad9, google], stop => Assert.DoesNotContain("9.9.9.9", stop.HoverText!, StringComparison.Ordinal));
        Assert.All((PathStop[])[quad9, google], stop => Assert.DoesNotContain("8.8.8.8", stop.HoverText!, StringComparison.Ordinal));
    }

    [Fact]
    public void SetOnThisPc_TheEndSaysTheProviderAndTheAddressesWindowsHolds_ByKind()
    {
        LookupPathLine line = Assert.Single(Describe([EthernetWithQuad9], testReport: null).Lines);

        Assert.Equal(Lines("IPv4 default gateway: 192.168.10.1", "Passes these lookups on and cannot read them."), line.Stops[0].HoverText);
        Assert.Equal(Lines("Quad9", "IPv4: 9.9.9.9"), line.Stops[1].HoverText);
        Assert.Equal(Lines("Ethernet 2", "Test adapter description", "DNS servers: Set manually on this PC."), line.StartHoverText);
    }

    [Fact]
    public void AVpn_SaysItsDeviceItsNameAndTheTunnelsDnsServers_AtTheStart_AndAtTheEndWhatIsKnown()
    {
        LookupPathStrip withoutAnAnswer = Describe([EthernetWithQuad9, Tunnel], Test(Quad9TestOutcome.NoResult));
        LookupPathLine vpnRow = withoutAnAnswer.Lines[0];

        Assert.Equal(Lines("WireGuard Tunnel", "Named \"Quad9\" in Windows", "IPv4: 10.2.0.1"), vpnRow.StartHoverText);
        Assert.Equal(Lines("Its own DNS", "IPv4: 10.2.0.1"), vpnRow.Stops[0].HoverText);

        // When Quad9 answered the test through the tunnel, the end says that and no address.
        LookupPathLine answered = Describe([EthernetWithQuad9, Tunnel], Test(Quad9TestOutcome.AnsweredOverPlainDns)).Lines[0];
        Assert.Equal("Quad9 answered a test lookup at 11:17 AM. Its addresses are not known from this PC.", answered.Stops[0].HoverText);
    }

    [Fact]
    public void ARuleForEveryName_HasNoHoverText_ItsOneAddressAlreadyStandsUnderTheMark()
    {
        LookupPathStrip strip = Describe(
            [EthernetWithQuad9],
            testReport: null,
            rules: [new NameResolutionRule(["."], [IPAddress.Parse("9.9.9.10")], AdapterIdThatReachesItsServers: null)]);

        LookupPathLine ruleRow = strip.Lines[0];
        Assert.Null(ruleRow.StartHoverText);
        Assert.Null(ruleRow.Stops[0].HoverText);
    }

    [Fact]
    public void TheHoverTexts_AreNotPartOfWhatAScreenReaderHears()
    {
        LookupPathStrip strip = Describe([EthernetOnRouter], testReport: null);

        Assert.DoesNotContain("192.168.10.1", strip.SpokenSentence, StringComparison.Ordinal);
        Assert.DoesNotContain("Test adapter description", strip.SpokenSentence, StringComparison.Ordinal);
    }

    private static string Lines(params string[] lines)
    {
        return string.Join((char)10, lines);
    }

    private static List<PathStop> WithoutHoverText(IReadOnlyList<PathStop> stops)
    {
        return stops.Select(stop => stop with { HoverText = null, Place = null, WhatItDoes = null, SpokenLabel = null }).ToList();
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
        bool isTestPending = false,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null)
    {
        return LookupPathDescriber.Describe(Summarize(adapters, connectivityLevel, rules), testReport, "11:17 AM", isTestPending);
    }
}
