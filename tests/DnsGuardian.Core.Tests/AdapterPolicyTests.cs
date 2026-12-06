using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.DnsConfiguration;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class AdapterPolicyTests
{
    [Theory]
    [InlineData(AdapterInterfaceKind.Ethernet, AdapterCategory.PhysicalEthernet)]
    [InlineData(AdapterInterfaceKind.Wifi, AdapterCategory.PhysicalWifi)]
    public void ActiveHardwareWifiOrEthernet_IsAManagementCandidate(AdapterInterfaceKind interfaceKind, AdapterCategory expectedCategory)
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(interfaceKind, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false));

        AdapterManagementAssessment assessment = AdapterPolicy.Assess(adapter);

        Assert.True(assessment.IsManagementCandidate);
        Assert.Equal(expectedCategory, assessment.Category);
        Assert.StartsWith("Included", assessment.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void DisconnectedHardwareAdapter_IsNotACandidate()
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: false,
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.Ethernet, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false));

        AdapterManagementAssessment assessment = AdapterPolicy.Assess(adapter);

        Assert.False(assessment.IsManagementCandidate);
        Assert.Equal(AdapterCategory.PhysicalEthernet, assessment.Category);
    }

    [Theory]
    // Hyper-V, WSL and VPN clients present software adapters as Ethernet.
    [InlineData(AdapterInterfaceKind.Ethernet, false, false, false, AdapterCategory.Virtual)]
    [InlineData(AdapterInterfaceKind.Ethernet, true, false, false, AdapterCategory.Virtual)]
    [InlineData(AdapterInterfaceKind.Other, false, false, false, AdapterCategory.Virtual)]
    // A Bluetooth network adapter also presents itself as hardware Ethernet.
    [InlineData(AdapterInterfaceKind.Ethernet, true, true, true, AdapterCategory.Bluetooth)]
    [InlineData(AdapterInterfaceKind.Tunnel, false, false, false, AdapterCategory.VpnOrTunnel)]
    [InlineData(AdapterInterfaceKind.PointToPoint, false, false, false, AdapterCategory.VpnOrTunnel)]
    [InlineData(AdapterInterfaceKind.Loopback, false, false, false, AdapterCategory.Loopback)]
    [InlineData(AdapterInterfaceKind.MobileBroadband, true, true, false, AdapterCategory.MobileBroadband)]
    [InlineData(AdapterInterfaceKind.Other, true, true, false, AdapterCategory.Unknown)]
    public void AnythingElse_IsLeftAlone_EvenWhenActive(
        AdapterInterfaceKind interfaceKind,
        bool isHardwareInterface,
        bool hasPhysicalConnector,
        bool usesBluetoothMedium,
        AdapterCategory expectedCategory)
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(interfaceKind, isHardwareInterface, hasPhysicalConnector, usesBluetoothMedium));

        AdapterManagementAssessment assessment = AdapterPolicy.Assess(adapter);

        Assert.False(assessment.IsManagementCandidate);
        Assert.Equal(expectedCategory, assessment.Category);
        Assert.NotEmpty(assessment.Reason);
    }

    [Fact]
    public void AdapterWindowsCouldNotDescribe_IsLeftAlone()
    {
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(isOperational: true, hardwareFacts: null);

        AdapterManagementAssessment assessment = AdapterPolicy.Assess(adapter);

        Assert.False(assessment.IsManagementCandidate);
        Assert.Equal(AdapterCategory.Unknown, assessment.Category);
    }

    [Fact]
    public void DisplayNameAloneNeverMakesAnAdapterACandidate()
    {
        // A software adapter that a program has named "Ethernet" is still software.
        NetworkAdapterDnsConfiguration adapter = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.Ethernet, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false),
            displayName: "Ethernet");

        Assert.False(AdapterPolicy.Assess(adapter).IsManagementCandidate);
    }
}
