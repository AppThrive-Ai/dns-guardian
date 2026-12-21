using System.Net;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Windows.DnsConfiguration;
using DnsGuardian.Windows.Interop;
using Xunit;

namespace DnsGuardian.Windows.Tests;

public sealed class NetworkAdapterDnsReaderTests(ITestOutputHelper testOutput)
{
    [Fact]
    public void ReadingAllAdapters_ReturnsEveryAdapterWithAStableIdentity()
    {
        IReadOnlyList<NetworkAdapterDnsConfiguration> adapters = NetworkAdapterDnsReader.ReadAllAdapters();

        foreach (NetworkAdapterDnsConfiguration adapter in adapters)
        {
            testOutput.WriteLine(
                $"{adapter.AdapterTypeName} up={adapter.IsOperational} " +
                $"ipv4Count={adapter.EffectiveIpv4DnsServers.Count} ({adapter.Ipv4DnsServerSource}) " +
                $"ipv6Count={adapter.EffectiveIpv6DnsServers.Count} ({adapter.Ipv6DnsServerSource}) " +
                $"dohSettings={adapter.DnsOverHttpsServerSettings.Count}");
        }

        Assert.NotEmpty(adapters);
        Assert.All(adapters, adapter => Assert.NotEqual(Guid.Empty, adapter.AdapterId));
        Assert.Equal(adapters.Count, adapters.Select(adapter => adapter.AdapterId).Distinct().Count());
    }

    [Fact]
    public void ReadingAllAdapters_ReportsTheInterfaceMetricOfConnectedAdapters()
    {
        IReadOnlyList<NetworkAdapterDnsConfiguration> adapters = NetworkAdapterDnsReader.ReadAllAdapters();

        foreach (NetworkAdapterDnsConfiguration adapter in adapters.Where(adapter => adapter.IsOperational))
        {
            testOutput.WriteLine($"{adapter.AdapterTypeName} ipv4Metric={adapter.Ipv4InterfaceMetric} ipv6Metric={adapter.Ipv6InterfaceMetric}");
        }

        // Proves GetIpInterfaceEntry answers on this Windows build: the order of DNS
        // servers is read from it. A connected adapter with IPv4 DNS servers has an
        // IPv4 side, and so a metric.
        Assert.All(
            adapters.Where(adapter => adapter.IsOperational && adapter.EffectiveIpv4DnsServers.Count > 0),
            adapter => Assert.NotNull(adapter.Ipv4InterfaceMetric));
        Assert.Contains(adapters, adapter => adapter.Ipv4InterfaceMetric is not null || adapter.Ipv6InterfaceMetric is not null);
    }

    [Fact]
    public void ReadingAllAdapters_DeterminesTheDnsSourceOfAtLeastOneAdapter()
    {
        IReadOnlyList<NetworkAdapterDnsConfiguration> adapters = NetworkAdapterDnsReader.ReadAllAdapters();

        // Proves GetInterfaceDnsSettings answers on this Windows build. If it never answered,
        // every adapter would report an Unknown source.
        Assert.Contains(adapters, adapter => adapter.Ipv4DnsServerSource != DnsServerSource.Unknown);
        Assert.Contains(adapters, adapter => adapter.Ipv6DnsServerSource != DnsServerSource.Unknown);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyServerList_MeansNoManualServers(string? serverListText)
    {
        IReadOnlyList<IPAddress>? servers = InterfaceDnsSettingsReader.ParseServerList(serverListText);

        Assert.NotNull(servers);
        Assert.Empty(servers);
    }

    [Theory]
    [InlineData("9.9.9.9,149.112.112.112")]
    [InlineData("9.9.9.9 149.112.112.112")]
    [InlineData(" 9.9.9.9 , 149.112.112.112 ")]
    public void ServerListSeparatedByCommasOrSpaces_IsParsedInOrder(string serverListText)
    {
        IReadOnlyList<IPAddress>? servers = InterfaceDnsSettingsReader.ParseServerList(serverListText);

        Assert.Equal([IPAddress.Parse("9.9.9.9"), IPAddress.Parse("149.112.112.112")], servers);
    }

    [Fact]
    public void ServerListContainingTextThatIsNotAnAddress_IsRejectedAsAWhole()
    {
        // Dropping one entry would shift the positions DoH settings refer to.
        Assert.Null(InterfaceDnsSettingsReader.ParseServerList("not-an-address,2620:fe::fe"));
    }

    [Theory]
    [InlineData(0x2UL, true, false, false)]  // explicit template, encryption required
    [InlineData(0x1UL, true, true, false)]   // Windows known-server template, encryption required
    [InlineData(0x6UL, true, false, true)]   // explicit template, plaintext fallback allowed
    [InlineData(0x5UL, true, true, true)]    // known-server template, plaintext fallback allowed
    [InlineData(0x0UL, false, false, false)] // property present but DoH not enabled
    [InlineData(0x10UL, false, false, false)] // resolver discovery only: not DoH configured
    [InlineData(0x4UL, false, false, true)]  // fallback flag alone does not enable DoH
    public void DnsOverHttpsFlags_ReportWhetherDohIsEnabledItsTemplateSourceAndPlaintextFallback(
        ulong nativeFlags,
        bool expectedIsDnsOverHttpsEnabled,
        bool expectedUsesWindowsKnownServerTemplate,
        bool expectedAllowsFallbackToPlaintext)
    {
        (bool isDnsOverHttpsEnabled, bool usesWindowsKnownServerTemplate, bool allowsFallbackToPlaintext) =
            InterfaceDnsSettingsReader.InterpretDnsOverHttpsFlags(nativeFlags);

        Assert.Equal(expectedIsDnsOverHttpsEnabled, isDnsOverHttpsEnabled);
        Assert.Equal(expectedUsesWindowsKnownServerTemplate, usesWindowsKnownServerTemplate);
        Assert.Equal(expectedAllowsFallbackToPlaintext, allowsFallbackToPlaintext);
    }

    [Fact]
    public void AdapterWithoutManualServers_UsesNetworkProvidedDns()
    {
        InterfaceDnsSettings settings = new([], []);

        Assert.Equal(DnsServerSource.AutomaticFromNetwork, NetworkAdapterDnsReader.DetermineDnsServerSource(settings));
    }

    [Fact]
    public void AdapterWithManualServers_IsManuallyConfigured()
    {
        InterfaceDnsSettings settings = new([IPAddress.Parse("9.9.9.9")], []);

        Assert.Equal(DnsServerSource.ManuallyConfigured, NetworkAdapterDnsReader.DetermineDnsServerSource(settings));
    }

    [Fact]
    public void AdapterWhoseSettingsWindowsCouldNotReport_HasUnknownSource()
    {
        Assert.Equal(DnsServerSource.Unknown, NetworkAdapterDnsReader.DetermineDnsServerSource(null));
    }

    // ---- Which of the two settings Windows uses ----

    private static InterfaceDnsSettings Servers(string address) => new([IPAddress.Parse(address)], []);

    [Fact]
    public void WhenTheAdapterHasItsOwnList_ItIsTheSettingInUseForEveryNetwork()
    {
        InterfaceDnsSettings settings = Servers("1.1.1.1") with { NetworkProfile = Servers("9.9.9.9") };

        InterfaceDnsSettings? inUse = NetworkAdapterDnsReader.SelectSettingInUse(settings, out ManualSettingScope scope);

        Assert.Equal(ManualSettingScope.AllNetworks, scope);
        Assert.Equal(IPAddress.Parse("1.1.1.1"), Assert.Single(inUse!.ManuallyConfiguredDnsServers));
    }

    [Fact]
    public void WhenOnlyTheConnectedNetworkHasAList_ItIsTheSettingInUse_AndCountsAsSetByHand()
    {
        InterfaceDnsSettings settings = new([], []) { NetworkProfile = Servers("9.9.9.9") };

        InterfaceDnsSettings? inUse = NetworkAdapterDnsReader.SelectSettingInUse(settings, out ManualSettingScope scope);

        Assert.Equal(ManualSettingScope.ConnectedNetworkOnly, scope);
        Assert.Equal(IPAddress.Parse("9.9.9.9"), Assert.Single(inUse!.ManuallyConfiguredDnsServers));
        Assert.Equal(DnsServerSource.ManuallyConfigured, NetworkAdapterDnsReader.DetermineDnsServerSource(inUse));
    }

    [Fact]
    public void WhenNeitherListHasServers_NoSettingIsSetByHand()
    {
        InterfaceDnsSettings settings = new([], []) { NetworkProfile = new InterfaceDnsSettings([], []) };

        InterfaceDnsSettings? inUse = NetworkAdapterDnsReader.SelectSettingInUse(settings, out ManualSettingScope scope);

        Assert.Equal(ManualSettingScope.NotSet, scope);
        Assert.Equal(DnsServerSource.AutomaticFromNetwork, NetworkAdapterDnsReader.DetermineDnsServerSource(inUse));
    }

    [Fact]
    public void WhenWindowsCouldNotReportTheSettings_NothingIsSelectedAndTheSourceIsUnknown()
    {
        InterfaceDnsSettings? inUse = NetworkAdapterDnsReader.SelectSettingInUse(null, out ManualSettingScope scope);

        Assert.Null(inUse);
        Assert.Equal(ManualSettingScope.NotSet, scope);
        Assert.Equal(DnsServerSource.Unknown, NetworkAdapterDnsReader.DetermineDnsServerSource(inUse));
    }
}
