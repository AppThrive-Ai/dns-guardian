using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class DnsObservationDescriberTests
{
    private static readonly IPAddress Quad9Primary = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");

    [Theory]
    [InlineData(WindowsConnectivityLevel.InternetAccess, "Connected")]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess, "Limited")]
    [InlineData(WindowsConnectivityLevel.LocalAccess, "No Internet")]
    [InlineData(WindowsConnectivityLevel.None, "No Internet")]
    public void Connectivity_IsDescribedAsWindowsReportsIt(WindowsConnectivityLevel connectivityLevel, string expectedStart)
    {
        string description = DnsObservationDescriber.DescribeConnectivity(new WindowsConnectivityState(connectivityLevel, DateTimeOffset.UnixEpoch));

        Assert.StartsWith(expectedStart, description, StringComparison.Ordinal);
        Assert.Contains("Windows reports", description, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTrigger_HasAPlainLanguageDescription()
    {
        foreach (ObservationTrigger trigger in Enum.GetValues<ObservationTrigger>())
        {
            Assert.DoesNotContain("unknown", DnsObservationDescriber.DescribeTrigger(trigger), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ConstrainedNetwork_IsNotCalledACaptivePortal()
    {
        // Windows only says access is constrained. Claiming a portal would overstate it.
        string description = DnsObservationDescriber.DescribeConnectivity(
            new WindowsConnectivityState(WindowsConnectivityLevel.ConstrainedInternetAccess, DateTimeOffset.UnixEpoch));

        Assert.Contains("may require", description, StringComparison.Ordinal);
        Assert.DoesNotContain("portal", description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DnsServers_AreListedWithConfiguredEncryptionAndSource()
    {
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(
                isOperational: true,
                TestAdapters.HardwareEthernet,
                displayName: "Ethernet",
                ipv4DnsServers: [Quad9Primary, RouterAddress],
                dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Primary, null, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)]));

        string ipv4Description = DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetwork);
        string ipv6Description = DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetworkV6);

        Assert.Equal(
            "Ethernet: 9.9.9.9 (DNS over HTTPS required), 192.168.1.1 (no encryption configured). Provided by the network.",
            ipv4Description);
        Assert.Equal("Ethernet: none", ipv6Description);
    }

    [Fact]
    public void WordingNeverClaimsQueriesAreEncrypted()
    {
        // Windows reports configuration only. "Secured", "protected" and bare "encrypted"
        // would claim something DNS Guardian has not verified.
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(
                isOperational: true,
                TestAdapters.HardwareEthernet,
                ipv4DnsServers: [Quad9Primary],
                dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(Quad9Primary, null, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false)]));

        string everythingShown = string.Join(
            ' ',
            DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetwork),
            DnsObservationDescriber.DescribeAllAdapters(observation),
            DnsObservationDescriber.DescribeForTooltip(observation));

        Assert.DoesNotContain("secured", everythingShown, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("protected", everythingShown, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("is encrypted", everythingShown, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WithoutAnActiveWifiOrEthernetConnection_ThatIsSaid()
    {
        DnsObservation observation = CreateObservation(TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet));

        Assert.Equal("No active Wi-Fi or Ethernet connection.", DnsObservationDescriber.DescribeActiveConnections(observation));
        Assert.Equal("No active Wi-Fi or Ethernet connection.", DnsObservationDescriber.DescribeDnsServers(observation, AddressFamily.InterNetwork));
    }

    [Fact]
    public void VpnIndication_IsWordedAsAPossibility()
    {
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Work VPN", ipv4DnsServers: [IPAddress.Parse("10.0.0.1")]));

        string description = DnsObservationDescriber.DescribeVpnIndication(observation);

        Assert.StartsWith("Possibly in use: Work VPN.", description, StringComparison.Ordinal);
    }

    [Fact]
    public void Diagnostics_ListEveryAdapterWithTheReasonForItsTreatment()
    {
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Virtual switch"),
            TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet"));

        string description = DnsObservationDescriber.DescribeAllAdapters(observation);

        Assert.Contains("Included: an active hardware Ethernet adapter.", description, StringComparison.Ordinal);
        Assert.Contains("Left alone: Windows does not report this as a hardware adapter", description, StringComparison.Ordinal);
        Assert.True(
            description.IndexOf("Ethernet  [", StringComparison.Ordinal) < description.IndexOf("Virtual switch", StringComparison.Ordinal),
            "The managed connection is listed first.");
    }

    private static DnsObservation CreateObservation(params NetworkAdapterDnsConfiguration[] adapters)
    {
        return new DnsObservation(
            DateTimeOffset.UnixEpoch,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, DateTimeOffset.UnixEpoch),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList());
    }
}
