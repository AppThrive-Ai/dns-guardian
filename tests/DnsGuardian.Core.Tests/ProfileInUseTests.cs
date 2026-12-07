using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Before a provider is removed, the app asks whether Windows is set to it. The rule
/// protected here: one of its servers on one active connection is enough, encrypted or
/// not, so that a provider is never removed from under a connection that points at it.
/// </summary>
public sealed class ProfileInUseTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero);

    private static DnsObservation CreateObservation(params string[] ipv4DnsServers)
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: ipv4DnsServers.Select(IPAddress.Parse).ToList(),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            [new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))],
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    [Fact]
    public void ConnectionSetToTheProfilesServers_IsInUse_EvenWithoutEncryption()
    {
        DnsObservation observation = CreateObservation("9.9.9.9", "149.112.112.112");

        Assert.True(DnsChangeCoordinator.IsAnyConnectionSetToProfile(observation, DnsProfile.Quad9Secure));
    }

    [Fact]
    public void OneServerOfTheProfileAmongOthers_IsInUse()
    {
        DnsObservation observation = CreateObservation("192.168.1.1", "9.9.9.9");

        Assert.True(DnsChangeCoordinator.IsAnyConnectionSetToProfile(observation, DnsProfile.Quad9Secure));
    }

    [Fact]
    public void ConnectionSetToOtherServers_IsNotInUse()
    {
        DnsObservation observation = CreateObservation("192.168.1.1");

        Assert.False(DnsChangeCoordinator.IsAnyConnectionSetToProfile(observation, DnsProfile.Quad9Secure));
        Assert.False(DnsChangeCoordinator.IsAnyConnectionSetToProfile(CreateObservation("9.9.9.10"), DnsProfile.Quad9Secure));
    }
}
