using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.Interop;
using Windows.Win32;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The unelevated reading of Windows' DDR setting (<c>GetInterfaceDnsSettings</c> with
/// structure version 4). Source: the approved plan for DNG-110 piece 3, "reader tests built
/// from real readings". The readings are of the PC the tests run on; the build numbers are
/// Windows' own release builds.
/// </summary>
public sealed class DesignatedResolverDiscoveryReaderTests(ITestOutputHelper testOutput)
{
    [Fact]
    public void TheProductsFlagValues_AreTheOnesWindowsDefines()
    {
        // Core cannot see Windows' constants, so the values it holds are compared here.
        Assert.Equal(PInvoke.DNS_DDR_ADAPTER_ENABLE, DesignatedResolverDiscoverySetting.EnabledFlag);
        Assert.Equal(PInvoke.DNS_DDR_ADAPTER_ENABLE_UDP_FALLBACK, DesignatedResolverDiscoverySetting.AllowsFallbackToPlaintextFlag);
        Assert.Equal(PInvoke.DNS_DDR_ADAPTER_MAKE_DDR_NON_BLOCKING, DesignatedResolverDiscoverySetting.NonBlockingFlag);
    }

    [Theory]
    [InlineData(19045, false)] // Windows 10 22H2
    [InlineData(22000, false)] // Windows 11 21H2
    [InlineData(22621, true)]  // Windows 11 22H2
    [InlineData(22631, true)]  // Windows 11 23H2
    [InlineData(26100, true)]  // Windows 11 24H2
    [InlineData(26320, true)]  // the build this reading was made on
    public void DdrIsTreatedAsAvailableFromWindows11Version22H2(int windowsBuild, bool isAvailable)
    {
        Assert.Equal(isAvailable, DesignatedResolverDiscoveryAvailability.IsAvailableOnBuild(windowsBuild));
    }

    [Fact]
    public void EveryAdapterOfThisPc_ReportsADdrSettingThisBuildCanPutBack_OrNoneOnAnOlderWindows()
    {
        IReadOnlyList<NetworkAdapterDnsConfiguration> adapters = NetworkAdapterDnsReader.ReadAllAdapters();

        foreach (NetworkAdapterDnsConfiguration adapter in adapters)
        {
            testOutput.WriteLine($"{adapter.AdapterTypeName} up={adapter.IsOperational} ddrFlags={(adapter.DesignatedResolverDiscovery?.Flags)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not reported"}");
        }

        if (!DesignatedResolverDiscoveryAvailability.IsAvailableOnThisWindows)
        {
            Assert.All(adapters, adapter => Assert.Null(adapter.DesignatedResolverDiscovery));
            return;
        }

        // A connected adapter always answers on a Windows that has DDR, and no value
        // Windows reports on it is one DNS Guardian would refuse to restore.
        Assert.All(adapters.Where(adapter => adapter.IsOperational), adapter => Assert.NotNull(adapter.DesignatedResolverDiscovery));
        Assert.All(
            adapters.Where(adapter => adapter.DesignatedResolverDiscovery is not null),
            adapter => Assert.False(adapter.DesignatedResolverDiscovery!.HasUnrecognizedFlags));
    }
}
