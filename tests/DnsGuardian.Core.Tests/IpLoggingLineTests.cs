using System.Net;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The line that says what the named provider's own policy states about logging IP
/// addresses, and "Not known" where no provider can be named (who-records lesson,
/// decision 177, which replaces decision 58's silence).
/// </summary>
public sealed class IpLoggingLineTests
{
    private static IpLoggingLine? DetailsLine(NetworkAdapterDnsConfiguration[] adapters, Quad9TestOutcome? test = null)
    {
        HomeSummary summary = TeachingTestData.Summarize(adapters);
        return IpLoggingLine.ForConnection(TeachingTestData.Describe(summary, test), summary.EvidenceRows.Single());
    }

    private static IpLoggingLine? LineFor(NetworkAdapterDnsConfiguration[] adapters, Quad9TestOutcome? test = null, bool isTestPending = false, NameResolutionRule[]? rules = null)
    {
        return IpLoggingLine.Make(TeachingTestData.Describe(TeachingTestData.Summarize(adapters, rules: rules), test, isTestPending));
    }

    [Fact]
    public void Quad9Set_SaysWhatQuad9StatesAndOffersItsQuote()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetWithQuad9])!;

        Assert.Equal("Quad9 states it does not log your IP address.", line.Sentence);
        Assert.Contains("nor does it collect or hold any proxy for", line.Statement!.Quote, StringComparison.Ordinal);
        Assert.Equal("https://quad9.net/privacy/policy/", line.Statement.PrivacyPage.AbsoluteUri);
        Assert.Equal(string.Empty, line.Why);
    }

    [Fact]
    public void CloudflareAddressesWithoutEncryption_StillNameCloudflaresStatement()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetWithPlainCloudflare])!;

        Assert.Equal("Cloudflare states it logs a shortened IP address for up to 25 hours.", line.Sentence);
    }

    [Fact]
    public void ARouterThatPassesLookupsOn_IsNotKnownAndSaysWhy()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetOnRouter])!;

        Assert.Null(line.Statement);
        Assert.Equal("Logging of your IP address: Not known.", line.Sentence);
        Assert.Equal("DNS Guardian cannot see which service answers after your router. On most home networks it is your Internet provider.", line.Why);
    }

    [Fact]
    public void AServerOnTheNetworkThatIsNotTheRouter_IsNotKnownAndSaysWhy()
    {
        NetworkAdapterDnsConfiguration onAServer = TeachingTestData.EthernetOnRouter with { EffectiveIpv4DnsServers = [IPAddress.Parse("192.168.10.53")] };

        IpLoggingLine line = LineFor([onAServer])!;

        Assert.Null(line.Statement);
        Assert.Equal("DNS Guardian cannot see which service answers after the DNS server it reaches first.", line.Why);
    }

    [Fact]
    public void AServerTheAppDoesNotRecognize_IsNotKnownAndSaysWhy()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetWithUnrecognizedServer])!;

        Assert.Null(line.Statement);
        Assert.Equal("DNS Guardian does not recognize the DNS service these lookups go to.", line.Why);
    }

    [Fact]
    public void BehindARouter_WhereQuad9sTestWasAnsweredByAnotherService_TheLineStaysNotKnown()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetOnRouter], Quad9TestOutcome.AnotherServiceAnswered)!;

        Assert.Null(line.Statement);
    }

    [Fact]
    public void BehindARouter_WhereQuad9AnsweredItsTest_TheLineNamesQuad9()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetOnRouter], Quad9TestOutcome.AnsweredOverPlainDns)!;

        Assert.Equal("Quad9 states it does not log your IP address.", line.Sentence);
    }

    [Fact]
    public void WhileQuad9sTestIsPending_TheLineSaysItIsAsking()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetOnRouter], isTestPending: true)!;

        Assert.Null(line.Statement);
        Assert.Equal("DNS Guardian is asking Quad9 which service answers beyond your router.", line.Why);
    }

    [Fact]
    public void WithAVpnAskedFirst_TheFirstRowIsInsideTheVpn_AndNoProviderIsNamed()
    {
        IpLoggingLine line = LineFor([TeachingTestData.EthernetWithQuad9, TeachingTestData.Tunnel])!;

        Assert.Null(line.Statement);
        Assert.Equal("DNS Guardian cannot see inside this VPN.", line.Why);
    }

    [Fact]
    public void WithARuleForEveryName_TheRuleIsNamedAndNoProviderIsClaimed()
    {
        NameResolutionRule rule = new(["."], [IPAddress.Parse("127.0.0.1")], null);

        IpLoggingLine line = LineFor([TeachingTestData.EthernetWithQuad9], rules: [rule])!;

        Assert.Null(line.Statement);
        Assert.StartsWith("A rule sends lookups to ", line.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutAnyConnection_ThereIsNoLine()
    {
        Assert.Null(IpLoggingLine.Make(TeachingTestData.Describe([], connectivityLevel: DnsGuardian.Core.Connectivity.WindowsConnectivityLevel.None)));
    }

    [Fact]
    public void OnDetails_AConnectionSetToCloudflareNamesCloudflare_AndOneBehindARouterIsNotKnown()
    {
        Assert.Equal("Cloudflare states it logs a shortened IP address for up to 25 hours.", DetailsLine([TeachingTestData.EthernetWithCloudflare])!.Sentence);
        Assert.Equal(IpLoggingLine.RouterPassesLookupsOn, DetailsLine([TeachingTestData.EthernetOnRouter])!.Why);
    }

    [Fact]
    public void OnDetails_AVpnsCardHasNoLine()
    {
        HomeSummary summary = TeachingTestData.Summarize([TeachingTestData.EthernetOnRouter, TeachingTestData.Tunnel]);

        HomeEvidenceRow vpnRow = summary.EvidenceRows.Single(row => row.Group != HomeConnectionGroup.WifiAndEthernet);

        Assert.Null(IpLoggingLine.ForConnection(TeachingTestData.Describe(summary), vpnRow));
    }

    [Fact]
    public void OnDetails_ARouterThatQuad9sTestFoundQuad9Behind_SaysWhatHomeSays()
    {
        NetworkAdapterDnsConfiguration[] adapters = [TeachingTestData.EthernetOnRouter];

        Assert.Equal(LineFor(adapters, Quad9TestOutcome.AnsweredOverPlainDns), DetailsLine(adapters, Quad9TestOutcome.AnsweredOverPlainDns));
        Assert.Equal("Quad9 states it does not log your IP address.", DetailsLine(adapters, Quad9TestOutcome.AnsweredOverPlainDns)!.Sentence);
    }

    [Fact]
    public void OnDetails_AConnectionWithoutInternetAccess_HasNoLineWhereItsStatementIsEmptyToo()
    {
        HomeSummary summary = TeachingTestData.Summarize([TeachingTestData.EthernetWithQuad9], DnsGuardian.Core.Connectivity.WindowsConnectivityLevel.None);
        HomeEvidenceRow row = summary.EvidenceRows.Single();

        Assert.Equal(string.Empty, ConnectionDnsStatement.Describe(summary, row));
        Assert.Null(IpLoggingLine.ForConnection(TeachingTestData.Describe(summary), row));
    }

    [Fact]
    public void ServersOfTwoRecognizedServices_AreNotKnownAndSayWhy_NeverNotRecognized()
    {
        NetworkAdapterDnsConfiguration cloudflareAndGoogle = TeachingTestData.EthernetWithPlainCloudflare with
        {
            EffectiveIpv4DnsServers = [IPAddress.Parse("1.1.1.1"), IPAddress.Parse("8.8.8.8")],
        };

        IpLoggingLine home = LineFor([cloudflareAndGoogle])!;

        Assert.Null(home.Statement);
        Assert.Equal(IpLoggingLine.MoreThanOneService, home.Why);
        Assert.Equal(home, DetailsLine([cloudflareAndGoogle]));
    }

    [Fact]
    public void BehindARouter_WhereAnUnrecognizedServiceNamedItself_TheLineIsNotRecognizedNotTheRouterReason()
    {
        HomeSummary summary = TeachingTestData.Summarize([TeachingTestData.EthernetOnRouter]);
        Quad9TestReport report = new(Quad9TestOutcome.AnotherServiceAnswered, "Quad9 did not answer.", [])
        {
            NameTheDnsServiceGivesItself = "resolver.example.net",
        };

        IpLoggingLine line = IpLoggingLine.Make(TeachingTestData.Describe(summary, report))!;

        Assert.Null(line.Statement);
        Assert.Equal(IpLoggingLine.ServiceNotRecognized, line.Why);
    }

    [Fact]
    public void BesideAReadablePath_HomeSaysWhoCanRecordEachName()
    {
        Assert.Equal(
            "Anyone on this network can record each name.",
            TeachingTestData.Describe([TeachingTestData.EthernetOnRouter]).WhoCanRecordEachName);
        Assert.Equal(string.Empty, TeachingTestData.Describe([TeachingTestData.EthernetWithQuad9]).WhoCanRecordEachName);
    }
}
