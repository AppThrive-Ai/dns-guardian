using System.Net.NetworkInformation;
using DnsGuardian.Windows.Interop;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The one piece of evidence Home accepts for drawing a tunnel's stretch as encrypted
/// (request 16): Windows reports WireGuard's own kernel driver. These tests protect
/// that nothing else passes, in particular not Wintun, the general tunnel driver of
/// the same publisher, which encrypts nothing itself.
/// </summary>
public sealed class WireGuardDriverReaderTests
{
    [Theory]
    [InlineData("WireGuard", true)]
    [InlineData("wireguard", true)]
    [InlineData("wintun", false)]
    [InlineData("Wintun", false)]
    [InlineData("WireGuardLike", false)]
    [InlineData("tap0901", false)]
    [InlineData("", false)]
    public void OnlyTheServiceOfWireGuardsOwnDriverIsAccepted(string serviceName, bool expected)
    {
        Assert.Equal(expected, WireGuardDriverReader.IsWireGuardDriverService(serviceName));
    }

    [Fact]
    public void AnAdapterThatDoesNotExist_IsNotMadeByWireGuardsDriver()
    {
        Assert.False(WireGuardDriverReader.IsMadeByWireGuardDriver(Guid.Parse("00000000-1111-2222-3333-444444444444")));
    }

    [Fact]
    public void HardwareAdaptersOfThisPc_AreNeverReportedAsWireGuard()
    {
        // Read-only. Whatever this PC has, an Ethernet or Wi-Fi card is no tunnel.
        foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
        {
            bool isHardwareKind = networkInterface.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Loopback;
            if (isHardwareKind && Guid.TryParse(networkInterface.Id, out Guid adapterId))
            {
                Assert.False(WireGuardDriverReader.IsMadeByWireGuardDriver(adapterId));
            }
        }
    }
}
