using DnsGuardian.Core.Adapters;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Where a VPN or virtual network comes from is said only from what Windows reports
/// about that adapter (request 9, part D). Every step is covered with made-up facts,
/// including the case where Windows gives nothing.
/// </summary>
public sealed class AdapterSourceDescriberTests
{
    [Fact]
    public void AVpnConnectionSetUpInWindows_IsNamedAsSuch()
    {
        string source = AdapterSourceDescriber.Describe(new AdapterSourceFacts("Work", null, "WAN Miniport (IKEv2)", "Microsoft"));

        Assert.Equal("Windows VPN connection \"Work\"", source);
    }

    [Fact]
    public void AVpnConnectionWithAPlugInApp_NamesTheAppAsWell()
    {
        string source = AdapterSourceDescriber.Describe(new AdapterSourceFacts("Work", "Contoso VPN", null, null));

        Assert.Equal("Windows VPN connection \"Work\", Contoso VPN", source);
    }

    [Theory]
    [InlineData("WireGuard Tunnel", null, "WireGuard Tunnel")]
    [InlineData("WireGuard Tunnel", "WireGuard LLC", "WireGuard Tunnel")]
    [InlineData("Hyper-V Virtual Ethernet Adapter", "", "Hyper-V Virtual Ethernet Adapter")]
    [InlineData("Tailscale Tunnel", "WireGuard LLC", "Tailscale Tunnel, from WireGuard LLC")]
    [InlineData("Example Adapter", "LLC", "Example Adapter")]
    [InlineData("  TAP-Windows Adapter V9  ", " OpenVPN Inc. ", "TAP-Windows Adapter V9, from OpenVPN Inc.")]
    public void WithoutAWindowsVpnConnection_TheDeviceIsNamed_AndItsDriversProviderOnlyWhenThatAddsSomething(
        string deviceDescription,
        string? driverProvider,
        string expectedSource)
    {
        string source = AdapterSourceDescriber.Describe(new AdapterSourceFacts(null, null, deviceDescription, driverProvider));

        Assert.Equal(expectedSource, source);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "WireGuard LLC")]
    [InlineData("   ", null)]
    public void WhenWindowsGivesNothingThatIdentifiesTheAdapter_TheSourceIsNotIdentified(string? deviceDescription, string? driverProvider)
    {
        // A provider alone does not say what the adapter is.
        string source = AdapterSourceDescriber.Describe(new AdapterSourceFacts(null, null, deviceDescription, driverProvider));

        Assert.Equal("Not identified", source);
    }

    [Fact]
    public void FromAnObservedAdapter_OnlyItsDeviceDescriptionIsUsed_NeverItsName()
    {
        // The adapter is named like a provider. Its name is not evidence of anything.
        string source = AdapterSourceDescriber.Describe(
            TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Quad9"));

        Assert.Equal("Test adapter description", source);
    }
}
