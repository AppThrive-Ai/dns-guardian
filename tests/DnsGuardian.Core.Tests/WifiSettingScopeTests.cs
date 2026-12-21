using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// "Use Quad9 on Wi-Fi" applies to the Wi-Fi network in use (the task's ask). A PC that
/// already has Quad9 for every Wi-Fi network keeps it until the person changes it, so the
/// DNS options page has to tell the two apart and offer the move as one change.
/// </summary>
public sealed class WifiSettingScopeTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 6, 10, 30, 15, TimeSpan.Zero);

    private static readonly NetworkAdapterHardwareFacts HardwareWifi =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static NetworkAdapterDnsConfiguration CreateQuad9Adapter(NetworkAdapterHardwareFacts hardwareFacts, ManualSettingScope scope)
    {
        List<DnsOverHttpsServerSetting> dnsOverHttpsSettings = DnsProfile.Quad9Secure.AllResolvers
            .Select(address => new DnsOverHttpsServerSetting(address, DnsProfile.Quad9Secure.DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false))
            .ToList();

        return TestAdapters.Create(
            isOperational: true,
            hardwareFacts,
            ipv4DnsServers: DnsProfile.Quad9Secure.Ipv4Resolvers,
            ipv6DnsServers: DnsProfile.Quad9Secure.Ipv6Resolvers,
            dnsOverHttpsServerSettings: dnsOverHttpsSettings,
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured,
            ipv6DnsServerSource: DnsServerSource.ManuallyConfigured) with
        {
            Ipv4ManualSettingScope = scope,
            Ipv6ManualSettingScope = scope,
        };
    }

    private static DnsObservation Observe(params NetworkAdapterDnsConfiguration[] adapters)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);
    }

    [Fact]
    public void Quad9ForEveryWifiNetwork_IsTakenForQuad9InUse_AndKeptUntilThePersonChangesIt()
    {
        DnsObservation observation = Observe(CreateQuad9Adapter(HardwareWifi, ManualSettingScope.AllNetworks));

        Assert.True(DnsChangeOffers.IsProfileInUse(observation, DnsProfile.Quad9Secure));
        Assert.Equal(WifiSettingScope.EveryNetwork, DnsChangeOffers.FindWifiSettingScope(observation));
    }

    [Fact]
    public void Quad9ForTheConnectedWifiNetworkOnly_IsTheNewDefault()
    {
        DnsObservation observation = Observe(CreateQuad9Adapter(HardwareWifi, ManualSettingScope.ConnectedNetworkOnly));

        Assert.True(DnsChangeOffers.IsProfileInUse(observation, DnsProfile.Quad9Secure));
        Assert.Equal(WifiSettingScope.ConnectedNetworkOnly, DnsChangeOffers.FindWifiSettingScope(observation));
    }

    [Fact]
    public void AnAdapterThatHoldsServersForEveryNetwork_WinsOverAnotherThatHoldsThemForItsNetworkOnly()
    {
        DnsObservation observation = Observe(
            CreateQuad9Adapter(HardwareWifi, ManualSettingScope.ConnectedNetworkOnly),
            CreateQuad9Adapter(HardwareWifi, ManualSettingScope.AllNetworks));

        Assert.Equal(WifiSettingScope.EveryNetwork, DnsChangeOffers.FindWifiSettingScope(observation));
    }

    [Fact]
    public void WiredServersSetOnTheAdapter_AreNotAWifiSetting()
    {
        DnsObservation observation = Observe(CreateQuad9Adapter(TestAdapters.HardwareEthernet, ManualSettingScope.AllNetworks));

        Assert.Equal(WifiSettingScope.NotSet, DnsChangeOffers.FindWifiSettingScope(observation));
    }

    [Fact]
    public void WithNoServersSetByHand_NoScopeIsReported()
    {
        DnsObservation observation = Observe(TestAdapters.Create(isOperational: true, HardwareWifi));

        Assert.Equal(WifiSettingScope.NotSet, DnsChangeOffers.FindWifiSettingScope(observation));
    }

    [Theory]
    [InlineData(DnsSettingKind.Quad9)]
    [InlineData(DnsSettingKind.Quad9WithoutMalwareBlocking)]
    public void CardForQuad9HeldForEveryWifiNetwork_OffersUseQuad9AndSaysWhatTheMoveDoes(DnsSettingKind settingInUse)
    {
        Quad9Card card = Quad9CardDescriber.Describe(settingInUse, WifiSettingScope.EveryNetwork);

        Assert.False(card.IsInUse);
        Assert.Null(card.MalwareBlocking);
        Assert.Equal(Quad9CardDescriber.SentenceWhenHeldForEveryWifiNetwork, card.Sentence);
        Assert.Contains("malware blocking on", card.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void CardForQuad9OnTheConnectedWifiNetworkOnly_StaysInUseAndSaysSo()
    {
        Quad9Card card = Quad9CardDescriber.Describe(DnsSettingKind.Quad9, WifiSettingScope.ConnectedNetworkOnly);

        Assert.True(card.IsInUse);
        Assert.EndsWith("other Wi-Fi networks use their own DNS unless you chose Quad9 on them too.", card.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void CardForAnythingButQuad9_IgnoresTheWifiScope()
    {
        Quad9Card card = Quad9CardDescriber.Describe(DnsSettingKind.ServersSetInWindows, WifiSettingScope.EveryNetwork);

        Assert.False(card.IsInUse);
        Assert.Equal(Quad9CardDescriber.SentenceWhenOffered, card.Sentence);
    }
}
