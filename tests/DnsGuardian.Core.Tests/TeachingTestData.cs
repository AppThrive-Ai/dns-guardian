using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The connections and readings the tests of the three lessons share (decision 178): a
/// wired connection and a Wi-Fi connection behind one home router, and a tunnel, built the
/// way <c>LookupPathTests</c> builds them.
/// </summary>
internal static class TeachingTestData
{
    internal static readonly DateTimeOffset ObservationTime = new(2026, 12, 21, 11, 17, 0, TimeSpan.Zero);
    internal static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.10.1");
    internal static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");
    internal static readonly IPAddress CloudflareAddress = IPAddress.Parse("1.1.1.1");

    internal static readonly NetworkAdapterHardwareFacts HardwareWifi =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    /// <summary>Wired, and handed the router as its DNS server: the ordinary home network.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetOnRouter { get; } = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [RouterAddress]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };

    /// <summary>Wi-Fi, behind the same router.</summary>
    internal static NetworkAdapterDnsConfiguration WifiOnRouter { get; } = TestAdapters.Create(
        isOperational: true,
        HardwareWifi,
        displayName: "Wi-Fi",
        ipv4DnsServers: [RouterAddress]) with { Ipv4InterfaceMetric = 40, Ipv4DefaultGateways = [RouterAddress] };

    /// <summary>Wired, with Quad9 set by hand and encryption required.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithQuad9 { get; } = WithProvider("Ethernet 2", Quad9Address, "https://dns.quad9.net/dns-query", allowsFallback: false);

    /// <summary>Wi-Fi, with Quad9 set by hand and encryption required, for the connected network only (decision 177).</summary>
    internal static NetworkAdapterDnsConfiguration WifiWithQuad9ForThisNetworkOnly { get; } = WifiWithQuad9(ManualSettingScope.ConnectedNetworkOnly);

    /// <summary>Wi-Fi, with Quad9 set by hand and encryption required, for every Wi-Fi network.</summary>
    internal static NetworkAdapterDnsConfiguration WifiWithQuad9ForEveryNetwork { get; } = WifiWithQuad9(ManualSettingScope.AllNetworks);

    /// <summary>Wi-Fi with Quad9 for every network over IPv4 and for this network only over IPv6; every network wins, as in the DNS options card.</summary>
    internal static NetworkAdapterDnsConfiguration WifiWithQuad9ForEveryNetworkOverIpv4AndThisOneOverIpv6 { get; } =
        WifiWithQuad9(ManualSettingScope.AllNetworks) with { Ipv6ManualSettingScope = ManualSettingScope.ConnectedNetworkOnly };

    /// <summary>Wired, with Quad9 set by hand and plain DNS allowed as a fallback.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithQuad9AndFallback { get; } = WithProvider("Ethernet 2", Quad9Address, "https://dns.quad9.net/dns-query", allowsFallback: true);

    /// <summary>Wired, with Cloudflare set by hand and encryption required.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithCloudflare { get; } = WithProvider("Ethernet 2", CloudflareAddress, "https://cloudflare-dns.com/dns-query", allowsFallback: false);

    /// <summary>Wired, with Cloudflare's address set by hand and no encryption.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithPlainCloudflare { get; } = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [CloudflareAddress],
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };

    /// <summary>Wired, with a public server the app does not recognize, set by hand and without encryption.</summary>
    internal static NetworkAdapterDnsConfiguration EthernetWithUnrecognizedServer { get; } = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet 2",
        ipv4DnsServers: [IPAddress.Parse("203.0.113.7")],
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };

    /// <summary>A WireGuard tunnel with its own DNS, asked before the connections because its interface metric is lower.</summary>
    internal static NetworkAdapterDnsConfiguration Tunnel { get; } = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Work VPN",
        ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = 5, AdapterDescription = "WireGuard Tunnel" };

    internal static NetworkAdapterDnsConfiguration WithProvider(string displayName, IPAddress address, string template, bool allowsFallback)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: displayName,
            ipv4DnsServers: [address],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(address, template, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: allowsFallback)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [RouterAddress] };
    }

    private static NetworkAdapterDnsConfiguration WifiWithQuad9(ManualSettingScope scope)
    {
        return TestAdapters.Create(
            isOperational: true,
            HardwareWifi,
            displayName: "Wi-Fi",
            ipv4DnsServers: [Quad9Address],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Address, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 40, Ipv4DefaultGateways = [RouterAddress], Ipv4ManualSettingScope = scope };
    }

    internal static DnsObservation Observe(
        NetworkAdapterDnsConfiguration[] adapters,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules ?? [],
        };
    }

    internal static HomeSummary Summarize(
        NetworkAdapterDnsConfiguration[] adapters,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null,
        bool isOrganizationLikely = false)
    {
        DnsObservation observation = Observe(adapters, connectivityLevel, rules);
        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely);
    }

    internal static LookupPathStrip Describe(
        HomeSummary summary,
        Quad9TestOutcome? testOutcome = null,
        bool isTestPending = false)
    {
        Quad9TestReport? report = testOutcome is Quad9TestOutcome outcome
            ? new Quad9TestReport(outcome, Quad9ProtocolTest.DescribeOutcome(outcome, null), [Quad9ProtocolTest.CaptionUnderEveryResult, Quad9ProtocolTest.CaptionAboutForgedAnswers])
            : null;
        return LookupPathDescriber.Describe(summary, report, "11:17 AM", isTestPending);
    }

    internal static LookupPathStrip Describe(HomeSummary summary, Quad9TestReport report)
    {
        return LookupPathDescriber.Describe(summary, report, "11:17 AM", false);
    }

    internal static LookupPathStrip Describe(
        NetworkAdapterDnsConfiguration[] adapters,
        Quad9TestOutcome? testOutcome = null,
        bool isTestPending = false,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null)
    {
        return Describe(Summarize(adapters, connectivityLevel, rules), testOutcome, isTestPending);
    }
}
