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
        Assert.Empty(InterfaceDnsSettingsReader.ParseServerList(serverListText));
    }

    [Theory]
    [InlineData("9.9.9.9,149.112.112.112")]
    [InlineData("9.9.9.9 149.112.112.112")]
    [InlineData(" 9.9.9.9 , 149.112.112.112 ")]
    public void ServerListSeparatedByCommasOrSpaces_IsParsedInOrder(string serverListText)
    {
        IReadOnlyList<IPAddress> servers = InterfaceDnsSettingsReader.ParseServerList(serverListText);

        Assert.Equal([IPAddress.Parse("9.9.9.9"), IPAddress.Parse("149.112.112.112")], servers);
    }

    [Fact]
    public void TextThatIsNotAnAddress_IsIgnoredRatherThanGuessed()
    {
        IReadOnlyList<IPAddress> servers = InterfaceDnsSettingsReader.ParseServerList("2620:fe::fe,not-an-address");

        Assert.Equal([IPAddress.Parse("2620:fe::fe")], servers);
    }

    [Theory]
    [InlineData(0x2UL, false, false)] // explicit template, encryption required
    [InlineData(0x1UL, true, false)]  // Windows known-server template, encryption required
    [InlineData(0x6UL, false, true)]  // explicit template, plaintext fallback allowed
    [InlineData(0x5UL, true, true)]   // known-server template, plaintext fallback allowed
    public void DnsOverHttpsFlags_ReportTemplateSourceAndPlaintextFallback(
        ulong nativeFlags,
        bool expectedUsesWindowsKnownServerTemplate,
        bool expectedAllowsFallbackToPlaintext)
    {
        (bool usesWindowsKnownServerTemplate, bool allowsFallbackToPlaintext) =
            InterfaceDnsSettingsReader.InterpretDnsOverHttpsFlags(nativeFlags);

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
}
