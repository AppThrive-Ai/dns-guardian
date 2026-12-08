using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Home's words for each state and cause (docs/ux-brief.md, sections 3 and 6). Every
/// evaluation is made by the real evaluator, so these tests cannot drift from it.
/// </summary>
public sealed class HomeDescriberTests
{
    private const string Quad9Template = "https://dns.quad9.net/dns-query";
    private const string CloudflareTemplate = "https://cloudflare-dns.com/dns-query";

    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 7, 14, 31, 0, TimeSpan.Zero);
    private static readonly IPAddress Quad9Ipv4 = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress Quad9SecondIpv4 = IPAddress.Parse("149.112.112.112");
    private static readonly IPAddress Quad9Ipv6 = IPAddress.Parse("2620:fe::fe");
    private static readonly IPAddress CloudflareIpv4 = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress GoogleIpv4 = IPAddress.Parse("8.8.8.8");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");
    private static readonly IPAddress UnrecognizedAddress = IPAddress.Parse("203.0.113.5");

    [Fact]
    public void BeforeTheFirstRead_NoStateIsClaimed_AndNoChangeIsOffered()
    {
        HomeSummary summary = HomeSummary.Checking;

        Assert.Null(summary.State);
        Assert.Equal("Checking", summary.StateTitle);
        Assert.Equal("Reading the DNS settings Windows holds.", summary.ProviderLine);
        Assert.Empty(summary.EvidenceRows);
        Assert.False(summary.OffersUseQuad9);
        Assert.False(summary.OffersUseAutomaticDns);
    }

    [Fact]
    public void SecuredByQuad9_NamesQuad9_ListsEveryAddressIpv4First_AndOffersNoChange()
    {
        HomeSummary summary = Describe(CreateWifi(
            [Quad9Ipv4, Quad9SecondIpv4],
            [Quad9Ipv6],
            Encrypted(Quad9Ipv4, Quad9Template), Encrypted(Quad9SecondIpv4, Quad9Template), Encrypted(Quad9Ipv6, Quad9Template)));

        Assert.Equal(DnsProtectionState.DnsSecured, summary.State);
        Assert.Equal("DNS Secured", summary.StateTitle);
        Assert.Equal("by Quad9", summary.ProviderLine);
        Assert.Equal("Every DNS server in use is set up for encrypted lookups, with no unencrypted fallback.", summary.WhySentence);
        Assert.False(summary.OffersUseQuad9);
        Assert.Empty(summary.UseQuad9Note);
        Assert.Empty(summary.SecondaryLine);

        HomeEvidenceRow row = Assert.Single(summary.EvidenceRows);
        Assert.Equal("Quad9", row.ProviderLabel);
        Assert.Equal("Wi-Fi, encryption required", row.SettingSentence);
        Assert.Equal("9.9.9.9, 149.112.112.112 and 2620:fe::fe", row.AddressLine);
        Assert.Equal(EvidenceLineKind.EncryptionRequired, row.LineKind);
        Assert.Equal("This PC to Quad9, Wi-Fi, encryption required. 9.9.9.9, 149.112.112.112 and 2620:fe::fe.", row.SpokenSentence);
    }

    [Fact]
    public void SecuredByAnotherProvider_SaysDnsGuardianDidNotSetIt_AndStillOffersNoChange()
    {
        HomeSummary summary = Describe(CreateWifi([CloudflareIpv4], [], Encrypted(CloudflareIpv4, CloudflareTemplate)));

        Assert.Equal("by Cloudflare", summary.ProviderLine);
        Assert.Equal("Cloudflare was not set by DNS Guardian, which sets only Quad9.", summary.SecondaryLine);
        Assert.False(summary.OffersUseQuad9);
    }

    [Fact]
    public void PartlySecuredByAnotherProvider_LeadsWithNotFullyPrivate_AndSaysWhatUseQuad9Replaces()
    {
        HomeSummary summary = Describe(CreateWifi([CloudflareIpv4], [], WithFallback(CloudflareIpv4, CloudflareTemplate)));

        Assert.Equal(DnsProtectionState.DnsPartlySecured, summary.State);
        Assert.Equal("by Cloudflare", summary.ProviderLine);
        Assert.Equal("Not fully private. Lookups are set up to be encrypted, but Windows may fall back to unencrypted DNS.", summary.WhySentence);
        Assert.True(summary.OffersUseQuad9);
        Assert.Equal("Replaces Cloudflare with Quad9, with encryption required. Windows asks for your approval first.", summary.UseQuad9Note);
        Assert.Equal("To keep Cloudflare, turn off fallback in Windows Settings: Network & internet, Wi-Fi, DNS server assignment.", summary.SecondaryLine);

        HomeEvidenceRow row = Assert.Single(summary.EvidenceRows);
        Assert.Equal("Wi-Fi, encryption preferred, fallback allowed", row.SettingSentence);
        Assert.Equal(EvidenceLineKind.FallbackAllowed, row.LineKind);
    }

    [Fact]
    public void PartlySecuredByQuad9Itself_DoesNotSpeakOfReplacingAnything()
    {
        HomeSummary summary = Describe(CreateWifi([Quad9Ipv4], [], WithFallback(Quad9Ipv4, Quad9Template)));

        Assert.Equal("Sets Quad9 with encryption required. Windows asks for your approval first.", summary.UseQuad9Note);
        Assert.Empty(summary.SecondaryLine);
    }

    [Fact]
    public void NotSecured_DnsFromTheRouter_SaysSoAndThatItIsCommon()
    {
        HomeSummary summary = Describe(CreateWifi([RouterAddress], []));

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal("Lookups go to your router", summary.ProviderLine);
        Assert.Equal("Your router usually passes lookups to your internet provider without encryption. This is how most home networks are set up.", summary.WhySentence);
        Assert.True(summary.OffersUseQuad9);
        Assert.Equal(
            "Sets Quad9 with encryption required. Windows asks for your approval first. Your current settings are saved, and put back if the connection stops working.",
            summary.UseQuad9Note);
        Assert.Empty(summary.SecondaryLine);

        HomeEvidenceRow row = Assert.Single(summary.EvidenceRows);
        Assert.Equal("Your router", row.ProviderLabel);
        Assert.Equal("Wi-Fi, not encrypted", row.SettingSentence);
        Assert.Equal("192.168.1.1", row.AddressLine);
        Assert.Equal(EvidenceLineKind.NotEncrypted, row.LineKind);
    }

    [Fact]
    public void NotSecured_PrivateAddressOnAPcAnOrganizationLikelyRuns_IsNotCalledARouter()
    {
        HomeSummary summary = Describe(CreateWifi([IPAddress.Parse("10.20.0.5")], []), isOrganizationLikely: true);

        Assert.Equal("Lookups go to a server on your network", summary.ProviderLine);
        Assert.Equal("Some DNS lookups are not set up to be encrypted.", summary.WhySentence);
        Assert.Equal("A server on your network", Assert.Single(summary.EvidenceRows).ProviderLabel);
        Assert.DoesNotContain("home networks", summary.WhySentence, StringComparison.Ordinal);
    }

    [Fact]
    public void NotSecured_KnownProviderWithoutEncryption_NamesIt_AndSaysHowToKeepIt()
    {
        HomeSummary summary = Describe(CreateWifi([GoogleIpv4], [], ipv4Source: DnsServerSource.ManuallyConfigured));

        Assert.Equal("Lookups go to Google Public DNS", summary.ProviderLine);
        Assert.Equal("Google Public DNS is set on this PC without encryption.", summary.WhySentence);
        Assert.StartsWith("Replaces Google Public DNS with Quad9, with encryption required. Windows asks", summary.UseQuad9Note, StringComparison.Ordinal);
        Assert.Equal("To keep Google Public DNS, turn on encryption in Windows Settings: Network & internet, Wi-Fi, DNS server assignment.", summary.SecondaryLine);
        Assert.Equal("Google Public DNS", Assert.Single(summary.EvidenceRows).ProviderLabel);
    }

    [Fact]
    public void NotSecured_UnrecognizedServer_IsNotCalledUnsafe()
    {
        HomeSummary summary = Describe(CreateWifi([UnrecognizedAddress], [], ipv4Source: DnsServerSource.ManuallyConfigured));

        Assert.Equal("Lookups go to a server DNS Guardian does not recognize", summary.ProviderLine);
        Assert.Equal(
            "The DNS server 203.0.113.5 is set without encryption. That does not mean it is unsafe: DNS Guardian only knows a few providers by name.",
            summary.WhySentence);
        Assert.StartsWith("Replaces it with Quad9, with encryption required.", summary.UseQuad9Note, StringComparison.Ordinal);
        Assert.Equal("Not recognized", Assert.Single(summary.EvidenceRows).ProviderLabel);
    }

    [Fact]
    public void NotSecured_ConnectionWithoutAnyDnsServer_SaysTheSettingsCouldNotBeConfirmed()
    {
        HomeSummary summary = Describe(CreateWifi([], []));

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal("DNS Guardian could not confirm how lookups are set up", summary.ProviderLine);
        Assert.False(string.IsNullOrWhiteSpace(summary.WhySentence));

        HomeEvidenceRow row = Assert.Single(summary.EvidenceRows);
        Assert.Equal("Not confirmed", row.ProviderLabel);
        Assert.Equal("Wi-Fi, settings not reported", row.SettingSentence);
        Assert.Equal("No DNS server reported", row.AddressLine);
        Assert.Equal(EvidenceLineKind.NotConfirmed, row.LineKind);
    }

    [Fact]
    public void ConnectionWhoseServersDiffer_ShowsTheWeakestSetting_AndNamesEachServer()
    {
        HomeSummary summary = Describe(CreateWifi([Quad9Ipv4, RouterAddress], [], Encrypted(Quad9Ipv4, Quad9Template)));

        HomeEvidenceRow row = Assert.Single(summary.EvidenceRows);
        Assert.Equal(EvidenceLineKind.NotEncrypted, row.LineKind);
        Assert.Equal("Wi-Fi: 9.9.9.9 encryption required; 192.168.1.1 not encrypted", row.SettingSentence);
        Assert.Equal("Quad9 and Your router", row.ProviderLabel);
    }

    [Fact]
    public void TwoActiveConnections_GetOneRowEach()
    {
        HomeSummary summary = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateConnection("Ethernet", [RouterAddress], [], DnsServerSource.AutomaticFromNetwork));

        Assert.Equal(["Wi-Fi", "Ethernet"], summary.EvidenceRows.Select(row => row.ConnectionName));
        Assert.Equal(["Quad9", "Your router"], summary.EvidenceRows.Select(row => row.ProviderLabel));
    }

    [Fact]
    public void NoInternet_JudgesNothing_AndOffersAutomaticDnsOnlyWhenServersAreSetByHand()
    {
        HomeSummary withManualServers = Describe(
            WindowsConnectivityLevel.ConstrainedInternetAccess,
            isOrganizationLikely: false,
            CreateWifi([Quad9Ipv4], [], ipv4Source: DnsServerSource.ManuallyConfigured, settings: Encrypted(Quad9Ipv4, Quad9Template)));

        Assert.Equal(DnsProtectionState.NoInternet, withManualServers.State);
        Assert.Equal("DNS is not judged without a connection", withManualServers.ProviderLine);
        Assert.False(withManualServers.OffersUseQuad9);
        Assert.True(withManualServers.OffersUseAutomaticDns);
        Assert.Equal(
            "If the sign-in page will not open, Use automatic DNS takes DNS servers from this network. Windows asks for your approval first.",
            withManualServers.SecondaryLine);

        HomeEvidenceRow row = Assert.Single(withManualServers.EvidenceRows);
        Assert.Equal("Not reached", row.ProviderLabel);
        Assert.Equal("Quad9 is set: 9.9.9.9", row.AddressLine);
        Assert.Equal(EvidenceLineKind.NotReached, row.LineKind);

        HomeSummary withNetworkServers = Describe(
            WindowsConnectivityLevel.ConstrainedInternetAccess,
            isOrganizationLikely: false,
            CreateWifi([RouterAddress], []));

        Assert.False(withNetworkServers.OffersUseAutomaticDns);
        Assert.Empty(withNetworkServers.SecondaryLine);
    }

    [Fact]
    public void NoTextOnHome_UsesAlarmWords()
    {
        HomeSummary[] summaries =
        [
            Describe(CreateWifi([RouterAddress], [])),
            Describe(CreateWifi([UnrecognizedAddress], [])),
            Describe(CreateWifi([CloudflareIpv4], [], WithFallback(CloudflareIpv4, CloudflareTemplate))),
            Describe(CreateWifi([], [])),
        ];

        foreach (HomeSummary summary in summaries)
        {
            string everything = string.Join(" ", summary.ProviderLine, summary.WhySentence, summary.UseQuad9Note, summary.SecondaryLine);
            foreach (string alarmWord in new[] { "at risk", "exposed", "threat", "danger", "attack", "!" })
            {
                Assert.DoesNotContain(alarmWord, everything, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    // ---- Helpers ----------------------------------------------------------------------

    private static HomeSummary Describe(params NetworkAdapterDnsConfiguration[] connections)
    {
        return Describe(WindowsConnectivityLevel.InternetAccess, isOrganizationLikely: false, connections);
    }

    private static HomeSummary Describe(NetworkAdapterDnsConfiguration connection, bool isOrganizationLikely)
    {
        return Describe(WindowsConnectivityLevel.InternetAccess, isOrganizationLikely, connection);
    }

    private static HomeSummary Describe(
        WindowsConnectivityLevel connectivityLevel,
        bool isOrganizationLikely,
        params NetworkAdapterDnsConfiguration[] connections)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            connections.Select(connection => new ObservedNetworkAdapter(connection, AdapterPolicy.Assess(connection))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured);

        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely);
    }

    private static NetworkAdapterDnsConfiguration CreateWifi(
        IPAddress[] ipv4Servers,
        IPAddress[] ipv6Servers,
        params DnsOverHttpsServerSetting[] settings)
    {
        return CreateConnection("Wi-Fi", ipv4Servers, ipv6Servers, DnsServerSource.AutomaticFromNetwork, settings);
    }

    private static NetworkAdapterDnsConfiguration CreateWifi(
        IPAddress[] ipv4Servers,
        IPAddress[] ipv6Servers,
        DnsServerSource ipv4Source,
        params DnsOverHttpsServerSetting[] settings)
    {
        return CreateConnection("Wi-Fi", ipv4Servers, ipv6Servers, ipv4Source, settings);
    }

    private static NetworkAdapterDnsConfiguration CreateConnection(
        string displayName,
        IPAddress[] ipv4Servers,
        IPAddress[] ipv6Servers,
        DnsServerSource ipv4Source,
        params DnsOverHttpsServerSetting[] settings)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName,
            ipv4Servers,
            ipv6Servers,
            settings,
            ipv4Source);
    }

    private static DnsOverHttpsServerSetting Encrypted(IPAddress serverAddress, string template)
    {
        return new DnsOverHttpsServerSetting(serverAddress, template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false);
    }

    private static DnsOverHttpsServerSetting WithFallback(IPAddress serverAddress, string template)
    {
        return new DnsOverHttpsServerSetting(serverAddress, template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true);
    }
}
