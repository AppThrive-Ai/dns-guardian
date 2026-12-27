using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Home numbers every connection that has DNS servers 1, 2, 3 by its interface metric,
/// shows no metric, and Details gives each card a Preference row (owner's choice,
/// 2026-12-27: "Number every connection by metric on Home; show the metric on Details
/// only"). Equal metrics get no number, and a rule for every name keeps 1 with the rows
/// beside it unnumbered. Windows was measured to use the answer of the connection with
/// the lower metric, so lower comes first.
/// </summary>
public sealed class InterfaceMetricNumberingTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 27, 11, 17, 0, TimeSpan.Zero);

    private static readonly NetworkAdapterHardwareFacts WifiHardware =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static NetworkAdapterDnsConfiguration Ethernet(uint metric) => TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet",
        ipv4DnsServers: [IPAddress.Parse("192.168.10.1")]) with { Ipv4InterfaceMetric = metric, Ipv4DefaultGateways = [IPAddress.Parse("192.168.10.1")] };

    private static NetworkAdapterDnsConfiguration Wifi(uint metric) => TestAdapters.Create(
        isOperational: true,
        WifiHardware,
        displayName: "Wi-Fi",
        ipv4DnsServers: [IPAddress.Parse("192.168.20.1")]) with { Ipv4InterfaceMetric = metric, Ipv4DefaultGateways = [IPAddress.Parse("192.168.20.1")], AdapterDescription = "Intel(R) Wi-Fi 6E AX211" };

    private static NetworkAdapterDnsConfiguration WireGuard(uint metric) => TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "WireGuard Tunnel",
        ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = metric, AdapterDescription = "WireGuard Tunnel" };

    [Fact]
    public void ThreeConnections_AreNumbered1To3ByMetric_AndTheSentenceGrowsWithTheRows()
    {
        LookupPathStrip strip = Describe(WireGuard(5), Ethernet(25), Wifi(35));

        Assert.Equal(["WireGuard Tunnel", "Ethernet", "Wi-Fi"], strip.Lines.Select(line => line.StartLabel));
        Assert.Equal([1, 2, 3], strip.Lines.Select(line => line.OrderNumber));
        Assert.Equal([AdapterCategory.Virtual, AdapterCategory.PhysicalEthernet, AdapterCategory.PhysicalWifi], strip.Lines.Select(line => line.StartCategory));
        Assert.Contains("Windows uses 1's answer if it has one, and may ask 2 and 3 at the same time.", strip.Explainer);
        Assert.Contains("Windows uses WireGuard Tunnel's answer if it has one, and may ask Ethernet and Wi-Fi at the same time.", strip.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void TheConnectionWithTheLowestMetric_IsRow1_WhateverOrderWindowsListedThemIn()
    {
        // Wi-Fi is listed first and has the higher metric: Windows prefers Ethernet.
        LookupPathStrip strip = Describe(Wifi(40), Ethernet(25));

        Assert.Equal(["Ethernet", "Wi-Fi"], strip.Lines.Select(line => line.StartLabel));
        Assert.Equal([1, 2], strip.Lines.Select(line => line.OrderNumber));
        Assert.Contains("Windows uses 1's answer if it has one, and may ask 2 at the same time.", strip.Explainer);
    }

    [Fact]
    public void Home_ShowsNoMetricFigure_NotInTheRowsTheSentenceOrWhatAScreenReaderHears()
    {
        LookupPathStrip strip = Describe(WireGuard(5), Ethernet(25), Wifi(35));

        string everythingHomeSays = string.Join(" ", strip.Lines.Select(line => $"{line.StartLabel} {line.StartHoverText} {line.SpokenSentence}")) + " " + strip.Sentence + " " + strip.SpokenSentence;
        Assert.DoesNotContain("metric", everythingHomeSays, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ConnectionsWithEqualMetrics_GetNoNumber_AndNothingBehindThemIsNumbered()
    {
        LookupPathStrip tied = Describe(Ethernet(25), Wifi(25));
        Assert.All(tied.Lines, line => Assert.Null(line.OrderNumber));
        Assert.DoesNotContain("Windows uses 1's answer", tied.Sentence, StringComparison.Ordinal);

        // A VPN with the lowest metric is still 1; the two that share a metric are not numbered.
        LookupPathStrip tiedBehindAVpn = Describe(WireGuard(5), Ethernet(25), Wifi(25));
        Assert.Equal([1, null, null], tiedBehindAVpn.Lines.Select(line => line.OrderNumber));
        Assert.Contains("Windows uses 1's answer if it has one, and may ask the others at the same time.", tiedBehindAVpn.Explainer);
    }

    [Fact]
    public void ARuleForEveryName_KeepsRow1_AndTheRowsBesideItAreNotNumberedWhateverTheirMetrics()
    {
        LookupPathStrip strip = Describe(
            [Ethernet(25), Wifi(35)],
            [new NameResolutionRule(["."], [IPAddress.Parse("127.0.0.1")], null)]);

        Assert.Equal("Rule for every name", strip.Lines[0].StartLabel);
        Assert.Equal([1, null, null], strip.Lines.Select(line => line.OrderNumber));
        Assert.Equal(["1 is asked instead of your connections' own DNS servers."], strip.Explainer);
    }

    [Fact]
    public void Details_SaysEachCardsPlace_ItsMetric_AndTheOneBeforeIt()
    {
        HomeSummary summary = Summarize([WireGuard(5), Ethernet(25), Wifi(35)], []);

        Assert.Equal("1st. Interface metric 5, the lowest. Windows prefers the lowest.", PreferenceOf(summary, "WireGuard Tunnel"));
        Assert.Equal("2nd. Interface metric 25, after WireGuard Tunnel's 5. Windows prefers the lowest.", PreferenceOf(summary, "Ethernet"));
        Assert.Equal("3rd. Interface metric 35, after Ethernet's 25. Windows prefers the lowest.", PreferenceOf(summary, "Wi-Fi"));
    }

    [Fact]
    public void Details_SaysWhyAnUnnumberedCardHasNoNumber()
    {
        HomeSummary tied = Summarize([Ethernet(25), Wifi(25)], []);
        Assert.Equal("Not numbered. Interface metric 25, the same as Wi-Fi's. DNS Guardian cannot say which Windows prefers.", PreferenceOf(tied, "Ethernet"));

        HomeSummary byRule = Summarize([Ethernet(25), Wifi(35)], [new NameResolutionRule(["."], [IPAddress.Parse("127.0.0.1")], null)]);
        Assert.Equal("Not numbered. Interface metric 25. A rule for every name decides, not the metric.", PreferenceOf(byRule, "Ethernet"));
    }

    [Fact]
    public void ScreenReaders_HearTheSamePreferenceFactsOnEachCard()
    {
        HomeSummary summary = Summarize([WireGuard(5), Ethernet(25)], []);

        HomeEvidenceRow ethernet = summary.EvidenceRows.Single(row => row.ConnectionName == "Ethernet");
        Assert.Contains($"Preference: {PreferenceOf(summary, "Ethernet")}", ethernet.SpokenSentence, StringComparison.Ordinal);
    }

    private static string PreferenceOf(HomeSummary summary, string connectionName) =>
        summary.EvidenceRows.Single(row => row.ConnectionName == connectionName).Facts.Single(fact => fact.Label == "Preference").Value;

    private static LookupPathStrip Describe(params NetworkAdapterDnsConfiguration[] adapters) =>
        Describe(adapters, []);

    private static LookupPathStrip Describe(NetworkAdapterDnsConfiguration[] adapters, NameResolutionRule[] rules) =>
        LookupPathDescriber.Describe(Summarize(adapters, rules), testReport: null, "11:17 AM", isTestPending: false);

    private static HomeSummary Summarize(NetworkAdapterDnsConfiguration[] adapters, NameResolutionRule[] rules)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules,
        };
        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely: false);
    }
}
