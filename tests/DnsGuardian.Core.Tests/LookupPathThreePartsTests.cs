using System.Net;
using System.Reflection;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Preferences;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The path in Home's strip has the same three parts on every row of the person's own
/// connections: the connection, the first stop on the network, the DNS service (owner,
/// 2026-12-13). What the first stop is called follows from the connection's DNS servers
/// and its default gateway, which is read for this and never stored.
/// </summary>
public sealed class LookupPathThreePartsTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress Router = IPAddress.Parse("192.168.10.1");
    private static readonly IPAddress DnsServerOnTheNetwork = IPAddress.Parse("192.168.10.53");
    private static readonly IPAddress Quad9 = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress Cloudflare = IPAddress.Parse("1.1.1.1");

    // ---- What the first stop is --------------------------------------------------------

    [Fact]
    public void ADnsServerThatIsTheDefaultGateway_IsYourRouter_AndAnswers()
    {
        LookupPathLine line = DescribeOneRow(Ethernet([Router], gateways: [Router]));

        Assert.Equal("Your router", line.Stops[0].Label);
        Assert.Equal(PathStopPlace.Router, line.Stops[0].Place);
        Assert.Equal(PathStopKind.LocalNetwork, line.Stops[0].Kind);
        Assert.Equal("answers these lookups and passes them on", line.Stops[0].WhatItDoes);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], line.Stretches);
    }

    [Fact]
    public void ADnsServerOnTheNetworkThatIsNotTheGateway_IsNotCalledTheRouter()
    {
        // A DNS server the person or the network runs on another device. It was called
        // "Your router" before the gateway was read; that was wrong.
        LookupPathStrip strip = Describe([Ethernet([DnsServerOnTheNetwork], gateways: [Router])], testReport: null);

        LookupPathLine line = Assert.Single(strip.Lines);
        Assert.Equal("A DNS server on your network", line.Stops[0].Label);
        Assert.Equal(PathStopPlace.DnsServerOnTheNetwork, line.Stops[0].Place);
        Assert.Equal("answers these lookups and passes them on", line.Stops[0].WhatItDoes);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], line.Stretches);
        Assert.Equal("Not known", line.Stops[1].Label);
        Assert.Equal("Readable as far as the DNS server on your network. How lookups travel after that is not known.", strip.Sentence);
        Assert.Equal(
            "Ethernet: readable by others to a DNS server on your network, which answers these lookups and passes them on, then on to a DNS service that is not known.",
            strip.SpokenSentence);
    }

    [Fact]
    public void ADnsServerOnTheNetwork_WithNoGatewayAtAll_IsNotCalledTheRouterEither()
    {
        Assert.Equal("A DNS server on your network", DescribeOneRow(Ethernet([Router], gateways: [])).Stops[0].Label);
    }

    [Theory]
    [InlineData("192.168.10.1", "Your router")]
    [InlineData("10.0.0.1", "Your router")]
    [InlineData("172.16.0.1", "Your router")]
    [InlineData("169.254.1.1", "Your router")]
    [InlineData("fe80::1", "Your router")]
    [InlineData("100.64.0.1", "This network")]
    [InlineData("203.0.113.1", "This network")]
    [InlineData("2001:db8::1", "This network")]
    public void WithNoDnsServerOnTheNetwork_TheStopIsStillDrawn_NamedByWhereTheGatewayIs(string gateway, string expectedLabel)
    {
        LookupPathLine line = DescribeOneRow(EthernetWithQuad9Required(gateways: [IPAddress.Parse(gateway)]));

        Assert.Equal(expectedLabel, line.Stops[0].Label);
        Assert.Equal(PathStopKind.OnTheWay, line.Stops[0].Kind);
        Assert.Equal("Quad9", line.Stops[1].Label);
    }

    [Fact]
    public void WithNoGateway_TheStopIsThisNetwork()
    {
        LookupPathLine line = DescribeOneRow(EthernetWithQuad9Required(gateways: []));

        Assert.Equal("This network", line.Stops[0].Label);
        Assert.Equal(PathStopPlace.ThisNetwork, line.Stops[0].Place);
        // No address to show: the hover text says only what the stop does.
        Assert.Equal("Passes these lookups on and cannot read them.", line.Stops[0].HoverText);
    }

    [Fact]
    public void TheIpv4GatewayDecides_BecauseEveryIpv6GatewayIsAtALinkLocalAddress()
    {
        // A provider's own network: the IPv4 gateway is in 100.64.0.0/10, the IPv6
        // gateway link-local as on every network. Not "Your router".
        NetworkAdapterDnsConfiguration onAProvidersNetwork = EthernetWithQuad9Required(gateways: [IPAddress.Parse("100.64.0.1"), IPAddress.Parse("fe80::1")]);

        Assert.Equal("This network", DescribeOneRow(onAProvidersNetwork).Stops[0].Label);
    }

    [Fact]
    public void WhereAnOrganizationLikelyRunsThePc_NothingIsCalledYourRouter()
    {
        LookupPathLine answering = Assert.Single(Describe([Ethernet([Router], gateways: [Router])], testReport: null, isOrganizationLikely: true).Lines);
        LookupPathLine passingOn = Assert.Single(Describe([EthernetWithQuad9Required(gateways: [Router])], testReport: null, isOrganizationLikely: true).Lines);

        Assert.Equal("A DNS server on your network", answering.Stops[0].Label);
        Assert.Equal("This network", passingOn.Stops[0].Label);
    }

    // ---- The two stretches ---------------------------------------------------------------

    [Fact]
    public void StraightToAProvider_BothStretchesCarryWindowsSetting_AndTheStopIsSaidToPassLookupsOn()
    {
        LookupPathStrip unencrypted = Describe([Ethernet([Cloudflare], gateways: [Router], source: DnsServerSource.ManuallyConfigured)], testReport: null);

        LookupPathLine line = Assert.Single(unencrypted.Lines);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.Readable], line.Stretches);
        Assert.Equal(["Your router", "Cloudflare"], line.Stops.Select(stop => stop.Label));
        Assert.Equal("passes these lookups on and can read them", line.Stops[0].WhatItDoes);
        Assert.Equal(Lines("IPv4 default gateway: 192.168.10.1", "Passes these lookups on and can read them."), line.Stops[0].HoverText);
        Assert.Equal(PathEndMark.PlainDns, line.EndMark);

        // The sentence under the strip still reads true with the stop drawn.
        Assert.Equal("Readable from this PC all the way to Cloudflare.", unencrypted.Sentence);
        Assert.Equal(
            "Ethernet: readable by others to your router, which passes these lookups on and can read them, then readable by others to Cloudflare.",
            unencrypted.SpokenSentence);
    }

    [Fact]
    public void StraightToAProvider_TheTestChangesNothingOnTheRow()
    {
        // Windows' setting covers the whole way; what a test lookup found says nothing
        // more about either stretch.
        LookupPathLine withATest = Assert.Single(Describe([EthernetWithQuad9Required(gateways: [Router])], new Quad9TestReport(Quad9TestOutcome.AnsweredOverPlainDns, "A test sentence.", [])).Lines);

        Assert.Equal([PathStretchMark.Encrypted, PathStretchMark.Encrypted], withATest.Stretches);
        Assert.Equal("Quad9", withATest.Stops[1].Label);
    }

    [Fact]
    public void AConnectionWithBothALocalDnsServerAndAProviders_StopsAtTheLocalServer_AndTheEndIsNotTakenFromTheSettings()
    {
        // Windows may ask either server. The row follows the weaker way, as the state
        // does: the router answers, and where its lookups go is not known from the
        // settings, though Quad9 is one of the servers. Before, the stop was labeled
        // "Quad9 and your router".
        NetworkAdapterDnsConfiguration both = Ethernet([Quad9, Router], gateways: [Router], source: DnsServerSource.ManuallyConfigured);

        LookupPathLine line = DescribeOneRow(both);

        Assert.Equal("Your router", line.Stops[0].Label);
        Assert.Equal(PathStopKind.LocalNetwork, line.Stops[0].Kind);
        Assert.Equal([PathStretchMark.Readable, PathStretchMark.NotKnown], line.Stretches);
        Assert.Equal("Not known", line.Stops[1].Label);
        Assert.Contains("9.9.9.9", line.Stops[0].HoverText!, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutInternetAccess_TheThreePartsStand_AndNothingIsClaimedOfTheStop()
    {
        LookupPathLine line = Assert.Single(Describe([Ethernet([Router], gateways: [Router])], testReport: null, connectivityLevel: WindowsConnectivityLevel.None).Lines);

        Assert.Equal(2, line.Stops.Count);
        Assert.Equal("Your router", line.Stops[0].Label);
        Assert.All(line.Stretches, mark => Assert.Equal(PathStretchMark.NotKnown, mark));
        Assert.Null(line.Stops[0].WhatItDoes);
    }

    // ---- The row in words, for a screen reader (owner, 2026-12-13: "the ideal wording
    // that makes things clear to the average user") ------------------------------------------

    [Fact]
    public void WithFallbackAllowed_TheSpokenRowSaysTheFallbackOnce_AtTheEnd()
    {
        NetworkAdapterDnsConfiguration withFallback = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [Cloudflare],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Cloudflare, "https://cloudflare-dns.com/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: true)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4DefaultGateways = [Router] };

        LookupPathLine line = DescribeOneRow(withFallback);

        // It was "encrypted, with fallback allowed to Your router, …", which read as
        // if the fallback were to the router.
        Assert.Equal(
            "Ethernet: encrypted to your router, which passes these lookups on and cannot read them, then encrypted to Cloudflare, unless Windows falls back to unencrypted DNS.",
            line.SpokenSentence);

        // And once in all that the card says: the sentence under the drawing, which
        // says it too, was read after the row (acceptance run on build 0.1.1168.0).
        LookupPathStrip strip = Describe([withFallback], testReport: null);
        Assert.Equal(line.SpokenSentence, strip.SpokenSentence);
        Assert.Equal("Encrypted from this PC to Cloudflare, unless Windows falls back to unencrypted DNS.", strip.Sentence);
    }

    [Fact]
    public void WhereNothingIsKnownOfAnyStretch_TheSpokenRowSaysSoOnce()
    {
        LookupPathLine line = Assert.Single(Describe([Ethernet([Router], gateways: [Router])], testReport: null, connectivityLevel: WindowsConnectivityLevel.None).Lines);

        // It was "not known how to Your router, then not known how to Not reached."
        Assert.Equal("Ethernet: how lookups travel is not known.", line.SpokenSentence);
    }

    [Fact]
    public void BeyondAStopThatAnswers_TheSpokenRowNamesTheServiceWhenItIsKnown_AndSaysWhatIsNot()
    {
        NetworkAdapterDnsConfiguration onRouter = Ethernet([Router], gateways: [Router]);
        Quad9TestReport quad9NotRecognized = new(Quad9TestOutcome.AnsweredNotRecognized, "A test sentence.", []);

        Assert.Equal(
            "Ethernet: readable by others to your router, which answers these lookups and passes them on, then on to a DNS service that is not known.",
            DescribeOneRow(onRouter).SpokenSentence);
        Assert.Equal(
            "Ethernet: readable by others to your router, which answers these lookups and passes them on, then on to Quad9, though how is not known.",
            Assert.Single(Describe([onRouter], quad9NotRecognized).Lines).SpokenSentence);
    }

    [Fact]
    public void AServerThatIsNotRecognized_IsSaidInWords()
    {
        NetworkAdapterDnsConfiguration unrecognized = Ethernet([IPAddress.Parse("203.0.113.5")], gateways: [Router], source: DnsServerSource.ManuallyConfigured);

        Assert.Equal(
            "Ethernet: readable by others to your router, which passes these lookups on and can read them, then readable by others to a DNS server that is not recognized.",
            DescribeOneRow(unrecognized).SpokenSentence);
    }

    [Fact]
    public void TheReasonForUseQuad9_NamesTheRouterOnlyWhereTheDnsServerIsTheGateway()
    {
        Quad9TestReport quad9Answered = new(Quad9TestOutcome.AnsweredOverDnsOverHttps, "A test sentence.", []);

        Assert.Equal(
            LookupPathDescriber.UseQuad9WhenQuad9AlreadyAnswers,
            LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(Summarize([Ethernet([Router], gateways: [Router])]), quad9Answered));
        Assert.Equal(
            "Quad9 already answers through a DNS server on your network. Set here too, it stays if that server changes, and lookups leave this PC encrypted.",
            LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(Summarize([Ethernet([DnsServerOnTheNetwork], gateways: [Router])]), quad9Answered));
    }

    // ---- Details: the gateway as data ---------------------------------------------------

    [Fact]
    public void Details_ListsTheDefaultGatewayByKind_AfterTheDnsServers()
    {
        NetworkAdapterDnsConfiguration adapter = Ethernet([Router], gateways: [Router, IPAddress.Parse("fe80::1")]);

        HomeEvidenceRow row = Assert.Single(Summarize([adapter]).EvidenceRows);

        List<string> labels = row.Facts.Select(fact => fact.Label).ToList();
        Assert.Equal("192.168.10.1.", row.Facts.Single(fact => fact.Label == "IPv4 default gateway").Value);
        Assert.Equal("fe80::1.", row.Facts.Single(fact => fact.Label == "IPv6 default gateway").Value);
        Assert.True(labels.IndexOf("IPv4 DNS servers") < labels.IndexOf("IPv4 default gateway"));
        Assert.True(labels.IndexOf("IPv6 default gateway") < labels.IndexOf("Encryption"));
        Assert.Contains("IPv4 default gateway: 192.168.10.1.", row.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void Details_HasNoGatewayRow_WhereWindowsHoldsNone()
    {
        HomeEvidenceRow row = Assert.Single(Summarize([Ethernet([Router], gateways: [])]).EvidenceRows);

        Assert.DoesNotContain(row.Facts, fact => fact.Label.Contains("gateway", StringComparison.OrdinalIgnoreCase));
    }

    // ---- The gateway is read and never stored ---------------------------------------------

    [Fact]
    public void NothingTheAppWritesToAFile_HasAPlaceForAGateway()
    {
        // The types of the three files the app keeps: the monitoring state with
        // History, the saved settings of a change, and the preferences.
        Type[] storedTypes = [typeof(DnsMonitoringState), typeof(DnsSettingsSnapshot), typeof(AppPreferences)];

        HashSet<Type> seen = [];
        List<string> gatewayMembers = [];
        foreach (Type storedType in storedTypes)
        {
            CollectMembersNamedGateway(storedType, seen, gatewayMembers);
        }

        Assert.Empty(gatewayMembers);
        Assert.Contains(typeof(RecordedAdapterDnsConfiguration), seen);
    }

    [Fact]
    public void AnObservationWithAGateway_LeavesNoTraceOfItInTheMonitoringState()
    {
        // The gateway is at an address that is no DNS server of the connection.
        IPAddress gateway = IPAddress.Parse("192.168.77.254");
        NetworkAdapterDnsConfiguration adapter = EthernetWithQuad9Required(gateways: [gateway]);
        DnsObservation observation = Observe([adapter], WindowsConnectivityLevel.InternetAccess);

        DnsMonitoringStep step = DnsProtectionWatch.Advance(
            DnsMonitoringState.Empty,
            observation,
            DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn),
            wasChangeMadeByDnsGuardian: false,
            isResultOfUsersOwnChange: false);

        string directoryPath = Path.Combine(Path.GetTempPath(), "DnsGuardianTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directoryPath);
        try
        {
            string filePath = Path.Combine(directoryPath, "monitoring.json");
            Assert.True(new DnsMonitoringStateStore(filePath).TrySave(step.NewState));
            string stored = File.ReadAllText(filePath);

            Assert.Contains("9.9.9.9", stored, StringComparison.Ordinal);
            Assert.DoesNotContain("192.168.77.254", stored, StringComparison.Ordinal);
            Assert.DoesNotContain("ateway", stored, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    private static void CollectMembersNamedGateway(Type type, HashSet<Type> seen, List<string> gatewayMembers)
    {
        Type elementType = type.IsArray ? type.GetElementType()! : type;
        if (elementType.IsGenericType)
        {
            foreach (Type argument in elementType.GetGenericArguments())
            {
                CollectMembersNamedGateway(argument, seen, gatewayMembers);
            }
        }

        if (elementType.Assembly != typeof(DnsMonitoringState).Assembly || !seen.Add(elementType))
        {
            return;
        }

        foreach (PropertyInfo property in elementType.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (property.Name.Contains("Gateway", StringComparison.OrdinalIgnoreCase))
            {
                gatewayMembers.Add($"{elementType.Name}.{property.Name}");
            }

            CollectMembersNamedGateway(property.PropertyType, seen, gatewayMembers);
        }
    }

    // ---- Helpers ------------------------------------------------------------------------------

    private static NetworkAdapterDnsConfiguration Ethernet(IPAddress[] dnsServers, IPAddress[] gateways, DnsServerSource source = DnsServerSource.AutomaticFromNetwork)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: dnsServers.Where(server => server.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToArray(),
            ipv4DnsServerSource: source) with
        {
            Ipv4InterfaceMetric = 25,
            Ipv4DefaultGateways = gateways.Where(gateway => gateway.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToList(),
            Ipv6DefaultGateways = gateways.Where(gateway => gateway.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6).ToList(),
        };
    }

    private static NetworkAdapterDnsConfiguration EthernetWithQuad9Required(IPAddress[] gateways)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [Quad9],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with
        {
            Ipv4InterfaceMetric = 25,
            Ipv4DefaultGateways = gateways.Where(gateway => gateway.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToList(),
            Ipv6DefaultGateways = gateways.Where(gateway => gateway.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6).ToList(),
        };
    }

    private static string Lines(params string[] lines)
    {
        return string.Join((char)10, lines);
    }

    private static DnsObservation Observe(NetworkAdapterDnsConfiguration[] adapters, WindowsConnectivityLevel connectivityLevel)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    private static HomeSummary Summarize(
        NetworkAdapterDnsConfiguration[] adapters,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        bool isOrganizationLikely = false)
    {
        DnsObservation observation = Observe(adapters, connectivityLevel);
        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely);
    }

    private static LookupPathStrip Describe(
        NetworkAdapterDnsConfiguration[] adapters,
        Quad9TestReport? testReport,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        bool isOrganizationLikely = false)
    {
        return LookupPathDescriber.Describe(Summarize(adapters, connectivityLevel, isOrganizationLikely), testReport, "9:00 AM", isTestRunning: false);
    }

    private static LookupPathLine DescribeOneRow(NetworkAdapterDnsConfiguration adapter)
    {
        return Assert.Single(Describe([adapter], testReport: null).Lines);
    }
}
