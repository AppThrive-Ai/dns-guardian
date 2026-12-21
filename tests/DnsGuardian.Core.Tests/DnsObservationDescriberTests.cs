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
    public void OnlyCheckAgain_IsDescribedAsCheckAgain()
    {
        // Draft 21 of the run on 0.1.1153.0: the readings the app makes for a DNS
        // change, and the one made when the window is opened again, said "requested
        // with Check again" although Check again had not been chosen.
        foreach (ObservationTrigger trigger in Enum.GetValues<ObservationTrigger>())
        {
            bool saysCheckAgain = DnsObservationDescriber.DescribeTrigger(trigger).Contains("Check again", StringComparison.Ordinal);

            Assert.Equal(trigger == ObservationTrigger.UserRequested, saysCheckAgain);
        }
    }

    [Fact]
    public void EveryTrigger_HasADescriptionOfItsOwn()
    {
        string[] descriptions = [.. Enum.GetValues<ObservationTrigger>().Select(DnsObservationDescriber.DescribeTrigger)];

        Assert.Equal(descriptions.Length, descriptions.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(ObservationTrigger.OwnDnsChange, "made for a DNS change you chose in DNS Guardian")]
    [InlineData(ObservationTrigger.WindowShownAgain, "made when the window was opened again")]
    public void ReadingsTheAppMakesAfterSomethingThePersonDid_AreNamedForWhatWasDone(ObservationTrigger trigger, string expectedDescription)
    {
        Assert.Equal(expectedDescription, DnsObservationDescriber.DescribeTrigger(trigger));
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
            "Ethernet: 9.9.9.9 (DNS over HTTPS required), 192.168.1.1 (no encryption). Provided by the network.",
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
            DnsObservationDescriber.DescribeAllAdapters(observation));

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
    public void AnActiveVpnOrVirtualNetwork_HasAFromLine_AndAHardwareAdapterHasNone()
    {
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [IPAddress.Parse("192.168.1.1")]),
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Work VPN", ipv4DnsServers: [IPAddress.Parse("10.0.0.1")]),
            TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: "Idle VPN"));

        IReadOnlyList<AdapterFacts> adapters = DnsObservationDescriber.DescribeAdapterFacts(observation);

        Assert.DoesNotContain(adapters.Single(adapter => adapter.AdapterName == "Ethernet").Facts, fact => fact.Label == "From");
        Assert.DoesNotContain(adapters.Single(adapter => adapter.AdapterName == "Idle VPN").Facts, fact => fact.Label == "From");
        Assert.Equal(
            "Test adapter description",
            adapters.Single(adapter => adapter.AdapterName == "Work VPN").Facts.Single(fact => fact.Label == "From").Value);
        Assert.Contains("  From: Test adapter description", DnsObservationDescriber.DescribeAllAdapters(observation), StringComparison.Ordinal);
    }

    [Fact]
    public void VpnIndication_IsWordedAsAPossibility()
    {
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Work VPN", ipv4DnsServers: [IPAddress.Parse("10.0.0.1")]));

        string description = DnsObservationDescriber.DescribeVpnIndication(observation);

        // The adapter's name is introduced by its kind and set in quotation marks: an
        // adapter can be named like a provider.
        Assert.StartsWith("Possibly in use: the VPN or virtual network \"Work VPN\".", description, StringComparison.Ordinal);
    }

    [Fact]
    public void AdapterFacts_GiveEachAdapterItsFactsAsLabelsAndValues_InTheOrderOfTheText()
    {
        DnsObservation observation = CreateObservation(
            TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: "Sleeping layer"),
            TestAdapters.Create(isOperational: true, TestAdapters.HardwareEthernet, displayName: "Ethernet", ipv4DnsServers: [Quad9Primary]));

        IReadOnlyList<AdapterFacts> adapters = DnsObservationDescriber.DescribeAdapterFacts(observation);

        Assert.Equal(["Ethernet", "Sleeping layer"], adapters.Select(adapter => adapter.AdapterName));
        Assert.Equal(["Kind", "Included", "Device", "Adapter ID", "IPv4 DNS", "IPv6 DNS", "DDR"], adapters[0].Facts.Select(fact => fact.Label));
        Assert.Equal("Ethernet, active", adapters[0].Facts[0].Value);
        Assert.Equal("an active hardware Ethernet adapter.", adapters[0].Facts[1].Value);
        Assert.Equal("none", adapters[0].Facts[5].Value);
        Assert.Equal("Not reported by this version of Windows.", adapters[0].Facts[6].Value);

        // An adapter that is not active gets its kind and its device only.
        Assert.Equal(["Kind", "Device"], adapters[1].Facts.Select(fact => fact.Label));
        Assert.EndsWith(", not active", adapters[1].Facts[0].Value, StringComparison.Ordinal);

        // Every value is in the text that Copy copies.
        string text = DnsObservationDescriber.DescribeAllAdapters(observation);
        Assert.All(adapters.SelectMany(adapter => adapter.Facts).Where(fact => fact.Label != "Kind"), fact => Assert.Contains(fact.Value, text, StringComparison.Ordinal));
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
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
    }
}
