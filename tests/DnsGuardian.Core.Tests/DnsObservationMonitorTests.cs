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
        Assert.Equal(["connectivity", "adapters"], sources.ReadOrder);
    }

    [Fact]
    public void AChangeSignal_OnlyCausesReads()
    {
        // The sources offer nothing but reads, so this documents the rule rather than
        // guarding a code path: a change signal can only ever lead to an observation.
        sources.RaiseWindowsNetworkStatusChanged();
        fakeTime.Advance(DnsObservationMonitor.DefaultSettleInterval);

        Assert.Equal(["connectivity", "adapters"], sources.ReadOrder);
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
    private sealed class FakeSources : IWindowsConnectivityMonitor, INetworkAdapterDnsReader, ISystemDnsPolicyReader, IDnsConfigurationChangeNotifier
    {
        public DnsOverHttpsSystemPolicy ReadDnsOverHttpsSystemPolicy() => DnsOverHttpsSystemPolicy.NotConfigured;

        public event EventHandler? WindowsNetworkStatusChanged;

        public event EventHandler? DnsConfigurationMayHaveChanged;

        public WindowsConnectivityLevel ConnectivityLevel { get; set; } = WindowsConnectivityLevel.InternetAccess;

        public IReadOnlyList<NetworkAdapterDnsConfiguration> Adapters { get; set; } = [];

        public List<string> ReadOrder { get; } = [];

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
