using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class DnsObservationMonitorTests : IDisposable
{
    private static readonly IPAddress Quad9Primary = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");

    private readonly FakeTimeProvider fakeTime = new();
    private readonly FakeSources sources = new();
    private readonly DnsObservationMonitor monitor;
    private readonly List<DnsObservation> observationsMade = [];
    private readonly List<DnsObservation> earlyObservationsMade = [];

    public DnsObservationMonitorTests()
    {
        monitor = new DnsObservationMonitor(
            sources,
            sources,
            sources,
            sources,
            fakeTime,
            DnsObservationMonitor.DefaultSettleInterval,
            DnsObservationMonitor.DefaultMaximumDelay);
        monitor.ObservationMade += (_, observation) => observationsMade.Add(observation);
        monitor.EarlyObservationMade += (_, observation) => earlyObservationsMade.Add(observation);
    }

    public void Dispose() => monitor.Dispose();

    [Fact]
    public void ObserveNow_ReportsWhatWindowsReports_AndAssessesEachAdapter()
    {
        sources.ConnectivityLevel = WindowsConnectivityLevel.ConstrainedInternetAccess;
        sources.Adapters =
        [
            TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet),
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet),
        ];

        DnsObservation observation = monitor.ObserveNow(ObservationTrigger.UserRequested);

        Assert.Equal(WindowsConnectivityLevel.ConstrainedInternetAccess, observation.WindowsConnectivityState.ConnectivityLevel);
        Assert.Equal(ObservationTrigger.UserRequested, observation.Trigger);
        Assert.Equal(fakeTime.GetUtcNow(), observation.ObservedAtUtc);
        Assert.Single(observation.ManagementCandidates);
        Assert.Same(observation, Assert.Single(observationsMade));
    }

    [Fact]
    public void ConnectivityIsReadBeforeDnsConfiguration()
    {
        monitor.ObserveNow(ObservationTrigger.Startup);

        Assert.Equal(["connectivity", "adapters"], sources.ReadOrder);
    }

    [Fact]
    public void ABurstOfChangeSignals_CausesOneObservation_NamedAfterTheFirstSignal()
    {
        sources.RaiseDnsConfigurationMayHaveChanged();
        sources.RaiseWindowsNetworkStatusChanged();
        sources.RaiseWindowsNetworkStatusChanged();

        Assert.Empty(observationsMade);

        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);

        DnsObservation observation = Assert.Single(observationsMade);
        Assert.Equal(ObservationTrigger.DnsConfigurationChangeSignal, observation.Trigger);
        Assert.Equal(2, monitor.WindowsNetworkStatusChangeCount);
        Assert.Equal(1, monitor.DnsConfigurationChangeSignalCount);
    }

    [Fact]
    public void ARequestToObserveAfterSettling_CausesOneObservationWithItsTrigger_AfterTheSettleInterval()
    {
        monitor.ObserveAfterSettling(ObservationTrigger.SystemResumed);

        Assert.Empty(observationsMade);

        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);

        Assert.Equal(ObservationTrigger.SystemResumed, Assert.Single(observationsMade).Trigger);

        // Read twice, early and settled, each time connectivity first.
        Assert.Equal(["connectivity", "adapters", "connectivity", "adapters"], sources.ReadOrder);
    }

    [Fact]
    public void TheFirstSignalOfABurst_IsFollowedAtOnceByAnEarlyObservation_WhichIsNotTheOneToRelyOn()
    {
        sources.RaiseDnsConfigurationMayHaveChanged();
        fakeTime.Advance(TimeSpan.Zero);

        // Shown at once, but Windows may still be writing: nothing is compared, recorded
        // or notified about until the settled observation.
        Assert.Equal(ObservationTrigger.DnsConfigurationChangeSignal, Assert.Single(earlyObservationsMade).Trigger);
        Assert.Empty(observationsMade);

        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);

        Assert.Single(earlyObservationsMade);
        Assert.Single(observationsMade);
    }

    [Fact]
    public void LaterSignalsOfTheSameBurst_CauseNoFurtherEarlyObservation()
    {
        sources.RaiseDnsConfigurationMayHaveChanged();
        fakeTime.Advance(TimeSpan.Zero);
        sources.RaiseWindowsNetworkStatusChanged();
        sources.RaiseDnsConfigurationMayHaveChanged();
        fakeTime.Advance(TimeSpan.Zero);

        Assert.Single(earlyObservationsMade);
    }

    [Fact]
    public void AfterABurstHasSettled_TheNextSignalGetsAnEarlyObservationAgain()
    {
        sources.RaiseDnsConfigurationMayHaveChanged();
        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);
        sources.RaiseWindowsNetworkStatusChanged();
        fakeTime.Advance(TimeSpan.Zero);

        Assert.Equal(2, earlyObservationsMade.Count);
        Assert.Equal(ObservationTrigger.WindowsNetworkStatusChanged, earlyObservationsMade[1].Trigger);
    }

    [Fact]
    public void AnEarlyObservation_SeesWhatWindowsHoldsAtThatMoment_AndTheSettledOneSeesTheEnd()
    {
        // Windows writes the servers first and the encryption settings after: an early
        // read can land in between.
        sources.Adapters = [TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, ipv4DnsServers: [Quad9Primary])];
        sources.RaiseDnsConfigurationMayHaveChanged();
        fakeTime.Advance(TimeSpan.Zero);

        sources.Adapters = [TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, ipv4DnsServers: [RouterAddress])];
        sources.RaiseDnsConfigurationMayHaveChanged();
        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);

        Assert.Equal(Quad9Primary, Assert.Single(earlyObservationsMade).Adapters[0].Configuration.EffectiveIpv4DnsServers[0]);
        Assert.Equal(RouterAddress, Assert.Single(observationsMade).Adapters[0].Configuration.EffectiveIpv4DnsServers[0]);
    }

    [Fact]
    public void AContinuousStreamOfSignals_StillLeadsToASettledObservationWithinTheMaximumDelay()
    {
        TimeSpan step = TimeSpan.FromMilliseconds(500);
        for (TimeSpan waited = TimeSpan.Zero; waited < DnsObservationMonitor.DefaultMaximumDelay; waited += step)
        {
            sources.RaiseWindowsNetworkStatusChanged();
            fakeTime.Advance(step);
        }

        Assert.Single(observationsMade);
    }

    [Fact]
    public void AChangeSignal_OnlyCausesReads()
    {
        // The sources offer nothing but reads, so this documents the rule rather than
        // guarding a code path: a change signal can only ever lead to an observation.
        sources.RaiseWindowsNetworkStatusChanged();
        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);

        Assert.Equal(["connectivity", "adapters", "connectivity", "adapters"], sources.ReadOrder);
    }

    [Fact]
    public void AfterDispose_ChangeSignalsAreIgnored()
    {
        monitor.Dispose();

        sources.RaiseWindowsNetworkStatusChanged();
        fakeTime.Advance(TimeSpan.FromMinutes(1));

        Assert.Empty(observationsMade);
    }

    [Fact]
    public void EachDnsServerIsPairedWithItsConfiguredEncryption()
    {
        IPAddress fallbackServer = IPAddress.Parse("149.112.112.112");
        ObservedNetworkAdapter adapter = new(
            TestAdapters.Create(
                isOperational: true,
                TestAdapters.HardwareEthernet,
                ipv4DnsServers: [Quad9Primary, fallbackServer, RouterAddress],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(Quad9Primary, "https://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
                    new DnsOverHttpsServerSetting(fallbackServer, null, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: true),
                ]),
            new AdapterManagementAssessment(AdapterCategory.PhysicalEthernet, true, "Included"));

        IReadOnlyList<ObservedDnsServer> ipv4Servers = adapter.GetDnsServers(AddressFamily.InterNetwork);

        Assert.Equal(
            [
                new ObservedDnsServer(Quad9Primary, DnsServerEncryptionConfiguration.DnsOverHttpsRequired),
                new ObservedDnsServer(fallbackServer, DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback),
                new ObservedDnsServer(RouterAddress, DnsServerEncryptionConfiguration.NotConfigured),
            ],
            ipv4Servers);
        Assert.Empty(adapter.GetDnsServers(AddressFamily.InterNetworkV6));
    }

    [Fact]
    public void ActiveVirtualAdapterWithItsOwnDns_IsReportedAsAVpnIndication()
    {
        sources.Adapters =
        [
            TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, ipv4DnsServers: [RouterAddress]),
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "With DNS", ipv4DnsServers: [IPAddress.Parse("100.100.100.100")]),
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Without DNS"),
            TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: "Down", ipv4DnsServers: [RouterAddress]),
        ];

        DnsObservation observation = monitor.ObserveNow(ObservationTrigger.UserRequested);

        ObservedNetworkAdapter indicated = Assert.Single(observation.ActiveVpnOrVirtualAdaptersWithDns);
        Assert.Equal("With DNS", indicated.Configuration.AdapterDisplayName);
    }

    [Fact]
    public void WindowsPlaceholderIpv6Addresses_AreNotAVpnIndication()
    {
        // Windows lists these three addresses on adapters that were given no IPv6 DNS server.
        sources.Adapters =
        [
            TestAdapters.Create(
                isOperational: true,
                TestAdapters.SoftwareEthernet,
                ipv6DnsServers: [IPAddress.Parse("fec0:0:0:ffff::1"), IPAddress.Parse("fec0:0:0:ffff::2"), IPAddress.Parse("fec0:0:0:ffff::3")]),
        ];

        DnsObservation observation = monitor.ObserveNow(ObservationTrigger.UserRequested);

        Assert.Empty(observation.ActiveVpnOrVirtualAdaptersWithDns);
    }

    /// <summary>Stands in for Windows: reports whatever the test sets, and records the order of reads.</summary>
    [Fact]
    public void EachAdapterCarriesWhatWindowsReportsForItsOwnConnection_AndNothingIsGuessedForTheRest()
    {
        NetworkAdapterDnsConfiguration ethernet = TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [RouterAddress]);
        NetworkAdapterDnsConfiguration tunnel = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Tunnel", ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]);
        NetworkAdapterDnsConfiguration guestWifi = TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Guest", ipv4DnsServers: [RouterAddress]);
        NetworkAdapterDnsConfiguration notReported = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Not reported", ipv4DnsServers: [RouterAddress]);
        sources.Adapters = [ethernet, tunnel, guestWifi, notReported];
        sources.AdapterConnectivity =
        [
            new AdapterConnectivityReport(ethernet.AdapterId, WindowsConnectivityLevel.InternetAccess, IsPreferredForInternet: true),
            new AdapterConnectivityReport(tunnel.AdapterId, WindowsConnectivityLevel.LocalAccess, IsPreferredForInternet: false),
            new AdapterConnectivityReport(guestWifi.AdapterId, WindowsConnectivityLevel.ConstrainedInternetAccess, IsPreferredForInternet: false),
        ];

        DnsObservation observation = monitor.ObserveNow(ObservationTrigger.UserRequested);

        Assert.Equal(
            [AdapterInternetAccess.InternetAccess, AdapterInternetAccess.NoInternetAccess, AdapterInternetAccess.LimitedInternetAccess, AdapterInternetAccess.NotReported],
            observation.Adapters.Select(adapter => adapter.InternetAccess));
        Assert.Equal([true, false, false, false], observation.Adapters.Select(adapter => adapter.IsPreferredByWindows));
    }

    private sealed class FakeSources : IWindowsConnectivityMonitor, INetworkAdapterDnsReader, ISystemDnsPolicyReader, IDnsConfigurationChangeNotifier
    {
        public DnsOverHttpsSystemPolicy ReadDnsOverHttpsSystemPolicy() => DnsOverHttpsSystemPolicy.NotConfigured;

        public event EventHandler? WindowsNetworkStatusChanged;

        public event EventHandler? DnsConfigurationMayHaveChanged;

        public WindowsConnectivityLevel ConnectivityLevel { get; set; } = WindowsConnectivityLevel.InternetAccess;

        public IReadOnlyList<NetworkAdapterDnsConfiguration> Adapters { get; set; } = [];

        public List<string> ReadOrder { get; } = [];

        public IReadOnlyList<AdapterConnectivityReport> AdapterConnectivity { get; set; } = [];

        public IReadOnlyList<AdapterConnectivityReport> ReadAdapterConnectivity() => AdapterConnectivity;

        public WindowsConnectivityState ReadCurrentConnectivityState()
        {
            ReadOrder.Add("connectivity");
            return new WindowsConnectivityState(ConnectivityLevel, DateTimeOffset.UnixEpoch);
        }

        public IReadOnlyList<NetworkAdapterDnsConfiguration> ReadAllAdapters()
        {
            ReadOrder.Add("adapters");
            return Adapters;
        }

        public void RaiseWindowsNetworkStatusChanged() => WindowsNetworkStatusChanged?.Invoke(this, EventArgs.Empty);

        public void RaiseDnsConfigurationMayHaveChanged() => DnsConfigurationMayHaveChanged?.Invoke(this, EventArgs.Empty);
    }
}
