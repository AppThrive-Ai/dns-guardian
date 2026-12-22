using System.Net;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The panel the eye on a readable stretch opens (lesson A of the Mac app, taken as part of
/// decision 178). One test per case, on a home router with a wired and a Wi-Fi connection.
/// </summary>
public sealed class ReadableStretchHelpTests
{
    private static readonly string[] TheThreeSteps =
    [
        "Press Secure my DNS to switch this PC to Quad9's encrypted DNS.",
        "Windows asks for your approval.",
        "DNS Guardian checks that the Internet still works, for less than a minute. If it stops, your previous settings are put back.",
    ];

    private static ReadableStretchHelp? HelpFor(
        NetworkAdapterDnsConfiguration[] adapters,
        string startLabel,
        ReadableStretchSituation situation,
        Quad9TestOutcome? test = null,
        NameResolutionRule[]? rules = null)
    {
        HomeSummary summary = TeachingTestData.Summarize(adapters, rules: rules);
        LookupPathStrip strip = TeachingTestData.Describe(summary, test);
        LookupPathLine line = strip.Lines.Single(candidate => candidate.StartLabel == startLabel);
        return ReadableStretchHelp.Make(line, summary, situation);
    }

    [Fact]
    public void AReadableStretchWhereHomeOffersUseQuad9_GivesThreeStepsThatEndInTheAppsOwnCheck()
    {
        ReadableStretchHelp help = HelpFor([TeachingTestData.EthernetOnRouter], "Ethernet 2", ReadableStretchSituation.Ordinary)!;

        Assert.Equal(ReadableStretchCase.UseQuad9Steps, help.Kind);
        Assert.Equal("Not encrypted between Ethernet 2 and your router", help.Title);
        Assert.Equal("Someone on this network can read and record each name this PC looks up here, such as example.com.", help.Sentence);
        Assert.Equal("To encrypt it on this PC", help.Heading);
        Assert.Equal(TheThreeSteps, help.Steps);
        Assert.True(help.ShowsUseQuad9);
        Assert.True(help.IsUseQuad9Accent);
        Assert.Null(help.UseQuad9Caption);
        Assert.Empty(help.Caution);
        Assert.False(help.ShowsCheckAgainAndDetails);
        Assert.Null(help.FarEndSentence);
    }

    [Fact]
    public void WhereHomeDrawsUseQuad9AsAnOrdinaryButton_ThePanelDoesNotMakeItTheAccent()
    {
        ReadableStretchHelp help = HelpFor([TeachingTestData.EthernetOnRouter], "Ethernet 2", new ReadableStretchSituation(true, false, [], null))!;

        Assert.True(help.ShowsUseQuad9);
        Assert.False(help.IsUseQuad9Accent);
    }

    [Fact]
    public void ASecondConnectionBehindTheSameRouter_NamesItsOwnConnectionInTheTitle()
    {
        ReadableStretchHelp help = HelpFor([TeachingTestData.WifiOnRouter], "Wi-Fi", ReadableStretchSituation.Ordinary)!;

        Assert.StartsWith("Not encrypted between Wi-Fi and ", help.Title, StringComparison.Ordinal);
    }

    [Fact]
    public void SignsOfAnOrganization_AreNamedAndTheButtonStaysPlainAndAsksFirst()
    {
        string[] signs = ["This PC is joined to an organization's domain.", "A policy on this PC sets DNS servers."];

        ReadableStretchHelp help = HelpFor([TeachingTestData.EthernetOnRouter], "Ethernet 2", new ReadableStretchSituation(true, false, signs, null))!;

        Assert.Equal(ReadableStretchCase.OrganizationOrVpn, help.Kind);
        Assert.Equal(
            [
                "This PC is joined to an organization's domain.",
                "A policy on this PC sets DNS servers.",
                "An organization or a VPN may manage DNS on this PC, so check before you change it.",
            ],
            help.Caution);
        Assert.Equal(
            [
                TheThreeSteps[0],
                "DNS Guardian asks you to confirm, then Windows asks for your approval.",
                TheThreeSteps[2],
            ],
            help.Steps);
        Assert.True(help.ShowsUseQuad9);
        Assert.False(help.IsUseQuad9Accent);
        Assert.Equal("DNS Guardian asks first.", help.UseQuad9Caption);
    }

    [Fact]
    public void AVpnAskedFirst_IsACautionBeforeTheSteps()
    {
        NetworkAdapterDnsConfiguration[] adapters = [TeachingTestData.EthernetOnRouter, TeachingTestData.Tunnel];
        string vpn = TeachingTestData.Summarize(adapters).NameOfVpnAskedFirst!;

        ReadableStretchHelp help = HelpFor(adapters, "Ethernet 2", new ReadableStretchSituation(true, false, [], null))!;

        Assert.Equal(ReadableStretchCase.OrganizationOrVpn, help.Kind);
        Assert.Equal([$"A VPN is asked first: {vpn}.", ReadableStretchHelp.CheckFirst], help.Caution);
    }

    [Fact]
    public void ARuleForEveryName_IsACautionBeforeTheSteps()
    {
        NameResolutionRule rule = new(["."], [IPAddress.Parse("127.0.0.1")], null);

        ReadableStretchHelp help = HelpFor([TeachingTestData.EthernetOnRouter], "Ethernet 2", new ReadableStretchSituation(true, false, [], null), rules: [rule])!;

        Assert.Equal(ReadableStretchCase.OrganizationOrVpn, help.Kind);
        Assert.Equal(
            ["A rule for every name sends lookups to a program on this PC (127.0.0.1) first.", ReadableStretchHelp.CheckFirst],
            help.Caution);
    }

    [Fact]
    public void Quad9SetOnAnotherConnection_WhileThisOneUsesItsOwnSetting_SaysSoAndKeepsTheSteps()
    {
        ReadableStretchHelp help = HelpFor(
            [TeachingTestData.EthernetWithQuad9, TeachingTestData.WifiOnRouter],
            "Wi-Fi",
            ReadableStretchSituation.Ordinary)!;

        Assert.Equal(ReadableStretchCase.Quad9SetOnAnotherConnection, help.Kind);
        Assert.Equal(
            "Quad9 is set on Ethernet 2. Wi-Fi still uses its own DNS setting, so its lookups are not encrypted.",
            help.Paragraph);
        Assert.Equal(TheThreeSteps, help.Steps);
        Assert.True(help.ShowsUseQuad9);
        Assert.True(help.ShowsCheckAgainAndDetails);
    }

    [Fact]
    public void AChangeThatIsRunning_ShowsItsOwnMessageAndNoButton()
    {
        const string message = "Waiting for your approval. Nothing changes until you approve.";
        ReadableStretchSituation running = new(false, false, [], message);

        ReadableStretchHelp help = HelpFor([TeachingTestData.EthernetOnRouter], "Ethernet 2", running)!;

        Assert.Equal(ReadableStretchCase.ChangeRunning, help.Kind);
        Assert.Equal(message, help.PhaseMessage);
        Assert.False(help.ShowsUseQuad9);
        Assert.Empty(help.Steps);
    }

    [Fact]
    public void WhereHomeOffersNoUseQuad9_ThePanelSaysSoAndOffersNoStepsOrButton()
    {
        ReadableStretchHelp help = HelpFor([TeachingTestData.EthernetOnRouter], "Ethernet 2", new ReadableStretchSituation(false, false, [], null))!;

        Assert.Equal(ReadableStretchCase.NothingToPress, help.Kind);
        Assert.Equal("Home does not offer Secure my DNS now, so there is nothing to press here. Details says what Windows holds for each connection.", help.Paragraph);
        Assert.Empty(help.Steps);
        Assert.False(help.ShowsUseQuad9);
        Assert.True(help.ShowsCheckAgainAndDetails);
    }

    [Fact]
    public void WhereQuad9sTestArrivedEncryptedBeyondTheFirstStop_ThatIsSaidBeforeTheSteps()
    {
        ReadableStretchHelp help = HelpFor(
            [TeachingTestData.EthernetOnRouter],
            "Ethernet 2",
            ReadableStretchSituation.Ordinary,
            Quad9TestOutcome.AnsweredOverDnsOverHttps)!;

        Assert.Equal("Quad9's test lookup arrived encrypted, so a device on the way encrypted it after it left this PC.", help.FarEndSentence);
        Assert.Equal(TheThreeSteps, help.Steps);
    }

    [Fact]
    public void WhereTheFirstStretchIsNotReadable_ThereIsNoPanel()
    {
        HomeSummary summary = TeachingTestData.Summarize([TeachingTestData.EthernetWithQuad9]);
        LookupPathStrip strip = TeachingTestData.Describe(summary);

        Assert.Null(ReadableStretchHelp.Make(strip.Lines[0], summary, ReadableStretchSituation.Ordinary));
    }

    [Fact]
    public void TheEyesHoverTextAndNameAreTheApprovedWords()
    {
        Assert.Equal("Not encrypted on this stretch: someone here can read each name looked up, such as example.com. Press to see how to encrypt it on this PC.", ReadableStretchHelp.HoverText);
        Assert.Equal("How to encrypt this stretch", ReadableStretchHelp.AccessibilityName);
    }
}
