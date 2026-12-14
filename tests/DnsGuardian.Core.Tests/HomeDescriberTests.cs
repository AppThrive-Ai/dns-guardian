using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Monitoring;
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
        Assert.Equal("This PC to Quad9, Wi-Fi, encryption required. IPv4 DNS servers: 9.9.9.9 and 149.112.112.112 (Quad9). Provided by the network. IPv6 DNS servers: 2620:fe::fe (Quad9). Provided by the network. Internet access not reported.", row.SpokenSentence);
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
        Assert.Equal("Lookups are set up to be encrypted, but Windows may fall back to unencrypted DNS.", summary.WhySentence);
        Assert.True(summary.OffersUseQuad9);
        Assert.Equal("Replaces Cloudflare with Quad9, with encryption required.", summary.UseQuad9Note);
        Assert.Equal("To keep Cloudflare, turn off fallback in Windows Settings: Network & internet, Wi-Fi, DNS server assignment.", summary.SecondaryLine);

        HomeEvidenceRow row = Assert.Single(summary.EvidenceRows);
        Assert.Equal("Wi-Fi, encryption preferred, unencrypted fallback allowed", row.SettingSentence);
        Assert.Equal(EvidenceLineKind.FallbackAllowed, row.LineKind);
    }

    [Fact]
    public void PartlySecuredByQuad9Itself_DoesNotSpeakOfReplacingAnything()
    {
        HomeSummary summary = Describe(CreateWifi([Quad9Ipv4], [], WithFallback(Quad9Ipv4, Quad9Template)));

        Assert.Equal("Sets Quad9 again with encryption required, which turns the unencrypted fallback off.", summary.UseQuad9Note);
        Assert.Empty(summary.SecondaryLine);
    }

    [Fact]
    public void NotSecured_DnsFromTheRouter_SaysSoAndThatItIsCommon()
    {
        HomeSummary summary = Describe(CreateWifi([RouterAddress], []));

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal("Lookups go to your router", summary.ProviderLine);
        Assert.Equal("Your router usually passes lookups to your Internet provider without encryption. This is how most home networks are set up.", summary.WhySentence);
        Assert.True(summary.OffersUseQuad9);
        Assert.Equal("Sets encrypted DNS from Quad9, a non-profit.", summary.UseQuad9Note);
        Assert.Equal("Windows asks you first, and you can undo it.", HomeDescriber.UseQuad9SecondLine);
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
        Assert.Equal("Replaces Google Public DNS with Quad9, with encryption required.", summary.UseQuad9Note);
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
        Assert.Equal("Quad9 and your router", row.ProviderLabel);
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
    public void NoInternet_OffersAutomaticDns_ForAConnectedAdapterWithServersSetByHand_NotForAnUnpluggedOne()
    {
        // Connected to a network that gives no Internet access at all: the case the
        // button is for, as on a network whose sign-in page will not open.
        HomeSummary connectedWithoutInternet = Describe(
            WindowsConnectivityLevel.None,
            isOrganizationLikely: false,
            CreateWifi([Quad9Ipv4], [], ipv4Source: DnsServerSource.ManuallyConfigured, settings: Encrypted(Quad9Ipv4, Quad9Template)));

        Assert.Equal(DnsProtectionState.NoInternet, connectedWithoutInternet.State);
        Assert.True(connectedWithoutInternet.OffersUseAutomaticDns);

        // The cable pulled: Windows no longer reports the adapter as a connection, so
        // there is none whose DNS could be changed, and the helper would change nothing.
        HomeSummary unplugged = Describe(
            WindowsConnectivityLevel.None,
            isOrganizationLikely: false,
            TestAdapters.Create(
                isOperational: false,
                TestAdapters.HardwareEthernet,
                displayName: "Ethernet",
                ipv4DnsServers: [Quad9Ipv4],
                ipv4DnsServerSource: DnsServerSource.ManuallyConfigured));

        Assert.Equal(DnsProtectionState.NoInternet, unplugged.State);
        Assert.False(unplugged.OffersUseAutomaticDns);
    }

    [Fact]
    public void NoInternet_JudgesNothing_AndOffersAutomaticDnsOnlyWhenServersAreSetByHand()
    {
        HomeSummary withManualServers = Describe(
            WindowsConnectivityLevel.ConstrainedInternetAccess,
            isOrganizationLikely: false,
            CreateWifi([Quad9Ipv4], [], ipv4Source: DnsServerSource.ManuallyConfigured, settings: Encrypted(Quad9Ipv4, Quad9Template)));

        Assert.Equal(DnsProtectionState.NoInternet, withManualServers.State);
        Assert.Equal("DNS Guardian waits for Internet access, then checks again by itself", withManualServers.ProviderLine);
        Assert.False(withManualServers.OffersUseQuad9);
        Assert.True(withManualServers.OffersUseAutomaticDns);
        Assert.Equal(
            "If the sign-in page will not open, Use Windows Defaults takes DNS servers from this network. Windows asks for your approval first.",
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

    // ---- Causes Use Quad9 would not fix (owner decision, 2026-12-07) -------------------

    [Fact]
    public void AVirtualAdapterWithItsOwnDns_DoesNotLowerTheStateAtTheTop_AndHasItsOwnCardInTheSecondGroup()
    {
        // Owner's decision of 2026-12-09 (request 9, part F2).
        HomeSummary summary = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1")));

        Assert.Equal(DnsProtectionState.DnsSecured, summary.State);
        Assert.Equal("by Quad9", summary.ProviderLine);
        Assert.False(summary.OffersUseQuad9);
        Assert.False(summary.LinksToDetails);
        Assert.True(summary.HasVpnOrVirtualNetwork);
        Assert.Equal("Lookups go to Quad9, encrypted. A VPN or virtual network also uses its own DNS.", summary.StateSentence);

        Assert.Equal(2, summary.EvidenceRows.Count);
        Assert.Equal("Wi-Fi, encryption required", summary.EvidenceRows[0].SettingSentence);
        Assert.Equal(HomeConnectionGroup.WifiAndEthernet, summary.EvidenceRows[0].Group);

        HomeEvidenceRow vpnCard = summary.EvidenceRows[1];
        Assert.Equal(HomeConnectionGroup.VpnOrVirtualNetwork, vpnCard.Group);
        Assert.Equal("Work VPN, no encryption set in Windows", vpnCard.SettingSentence);
        Assert.Equal(EvidenceLineKind.NotEncrypted, vpnCard.LineKind);
        Assert.True(vpnCard.IsStateMarkNeutral);
        Assert.Equal("10.8.0.1", vpnCard.AddressLine);
        Assert.Equal("Its own DNS", vpnCard.ProviderLabel);
        Assert.Equal("Test adapter description", vpnCard.Source);
        Assert.Equal(
            ["Test adapter description", "Its own DNS · no encryption set in Windows. A VPN usually uses its own DNS. Not managed by DNS Guardian."],
            vpnCard.HomeCardDescription.Split((char)10));
        Assert.Equal(
            "The VPN or virtual network \"Work VPN\", from Test adapter description, uses its own DNS, no encryption set in Windows. A VPN usually uses its own DNS. Not managed by DNS Guardian. IPv4 DNS servers: 10.8.0.1. Provided by the network.",
            vpnCard.SpokenSentence);
    }

    [Fact]
    public void AVirtualAdaptersCard_IsMarkedByItsState_OnlyWhenWindowsHoldsRequiredEncryptionForIt()
    {
        IPAddress vpnServer = IPAddress.Parse("10.8.0.1");
        HomeEvidenceRow required = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", vpnServer, Encrypted(vpnServer, "https://dns.work.example/dns-query"))).EvidenceRows[1];
        Assert.Equal(EvidenceLineKind.EncryptionRequired, required.LineKind);
        Assert.False(required.IsStateMarkNeutral);
        Assert.Equal("Work VPN, encryption required", required.SettingSentence);

        HomeEvidenceRow fallback = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", vpnServer, WithFallback(vpnServer, "https://dns.work.example/dns-query"))).EvidenceRows[1];
        Assert.True(fallback.IsStateMarkNeutral);

        // A hardware connection's mark is always its state's.
        Assert.False(Describe(CreateWifi([RouterAddress], [])).EvidenceRows[0].IsStateMarkNeutral);
    }

    [Fact]
    public void OnDetails_AVirtualAdaptersCard_ListsItsFacts_AndAHardwareCardListsTheSameOnesItHas()
    {
        HomeSummary summary = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1")));

        Assert.Equal(
            [
                new HomeConnectionFact("Internet", "Internet access not reported"),
                new HomeConnectionFact("IPv4 DNS servers", "9.9.9.9 (Quad9). Provided by the network."),
                new HomeConnectionFact("Encryption", "Encryption required (DNS over HTTPS)"),
            ],
            summary.EvidenceRows[0].Facts);
        Assert.Empty(summary.EvidenceRows[0].Note);

        // "Device" is left out when it would repeat "From" word for word.
        Assert.Equal(
            [
                new HomeConnectionFact("From", "Test adapter description"),
                new HomeConnectionFact("Kind", "software or virtual"),
                new HomeConnectionFact("Internet", "Internet access not reported"),
                new HomeConnectionFact("IPv4 DNS servers", "10.8.0.1. Provided by the network."),
                new HomeConnectionFact("Encryption", "No encryption set in Windows"),
            ],
            summary.EvidenceRows[1].Facts);
        Assert.Equal(HomeEvidenceRow.VpnNoteOnDetails, summary.EvidenceRows[1].Note);
    }

    [Fact]
    public void AnAdapterDnsGuardianDoesNotManage_ThatUsesARecognizedProvider_IsLabelledWithThatProvider()
    {
        HomeSummary summary = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", GoogleIpv4));

        Assert.Equal("Google Public DNS", summary.EvidenceRows[1].ProviderLabel);
        Assert.StartsWith("The VPN or virtual network \"Work VPN\", from Test adapter description, uses Google Public DNS, no encryption set in Windows.", summary.EvidenceRows[1].SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void NotSecured_OwnConnectionAndAVirtualAdapter_OwnConnectionLeads_AndSaysQuad9DoesNotChangeTheOther()
    {
        HomeSummary summary = Describe(
            CreateWifi([RouterAddress], []),
            CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1")));

        Assert.Equal("Lookups go to your router", summary.ProviderLine);
        Assert.True(summary.OffersUseQuad9);
        Assert.False(summary.LinksToDetails);
        Assert.Equal("A VPN or virtual network also uses its own DNS. Setting Quad9 does not change that.", summary.SecondaryLine);
        Assert.Equal(2, summary.EvidenceRows.Count);
    }

    [Fact]
    public void NotSecured_TheSecondaryLineNamesAConnectionOfAnotherKindAsAnotherConnection()
    {
        NetworkAdapterDnsConfiguration wifi = CreateWifi([RouterAddress], []);
        NetworkAdapterDnsConfiguration cellular = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.MobileBroadband, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false),
            displayName: "Cellular",
            ipv4DnsServers: [IPAddress.Parse("10.20.0.1")]);

        Assert.Equal(
            "Another connection also uses its own DNS. Setting Quad9 does not change that.",
            Describe(wifi, cellular).SecondaryLine);
        Assert.Equal(
            "A VPN or virtual network and another connection also use their own DNS. Setting Quad9 does not change that.",
            Describe(wifi, cellular, CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1"))).SecondaryLine);
    }

    [Fact]
    public void NotSecured_BecauseAPolicyTurnsEncryptionOff_LeadsOverEverythingElse_AndNoRowClaimsEncryption()
    {
        HomeSummary summary = Describe(
            WindowsConnectivityLevel.InternetAccess,
            isOrganizationLikely: false,
            DnsOverHttpsSystemPolicy.Prohibited,
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateConnection("Ethernet", [RouterAddress], [], DnsServerSource.AutomaticFromNetwork));

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal("A Windows policy turns DNS encryption off", summary.ProviderLine);
        Assert.StartsWith("A Windows policy on this PC turns DNS over HTTPS off", summary.WhySentence, StringComparison.Ordinal);
        Assert.False(summary.OffersUseQuad9);
        Assert.True(summary.LinksToDetails);

        Assert.Equal("Wi-Fi, encryption set, turned off by a Windows policy", summary.EvidenceRows[0].SettingSentence);
        Assert.Equal(EvidenceLineKind.NotEncrypted, summary.EvidenceRows[0].LineKind);
        Assert.Equal("Ethernet, not encrypted", summary.EvidenceRows[1].SettingSentence);
        Assert.Equal(2, summary.EvidenceRows.Count);
    }

    [Fact]
    public void NotSecured_WithNoWifiOrEthernetToCheck_SaysSo_AndOffersNoUseQuad9()
    {
        HomeSummary summary = Describe();

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal("No Wi-Fi or Ethernet connection was found to check", summary.ProviderLine);
        Assert.False(summary.OffersUseQuad9);
        Assert.Empty(summary.EvidenceRows);
    }

    [Fact]
    public void AVirtualAdapterThatMayFallBack_DoesNotLowerTheState_AndSaysSoOnItsOwnCard()
    {
        IPAddress vpnServer = IPAddress.Parse("10.8.0.1");
        HomeSummary summary = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", vpnServer, WithFallback(vpnServer, "https://dns.work.example/dns-query")));

        Assert.Equal(DnsProtectionState.DnsSecured, summary.State);
        Assert.False(summary.OffersUseQuad9);
        Assert.Equal("Work VPN, encryption preferred, unencrypted fallback allowed", summary.EvidenceRows[1].SettingSentence);
        Assert.Equal(EvidenceLineKind.FallbackAllowed, summary.EvidenceRows[1].LineKind);
    }

    // ---- The line Home draws, and the sentence under the state ---------------------------

    [Fact]
    public void BeforeTheFirstRead_HomeDrawsNoLine_AndSaysItIsReading()
    {
        Assert.Null(HomeSummary.Checking.Line);
        Assert.Equal("Reading the DNS settings Windows holds.", HomeSummary.Checking.StateSentence);
    }

    [Fact]
    public void EachStateWithItsOrdinaryCause_HasItsFixedSentence()
    {
        Assert.Equal(
            "Lookups go to Quad9, encrypted",
            Describe(CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template))).StateSentence);
        Assert.Equal(
            "Encrypted, but Windows may fall back",
            Describe(CreateWifi([CloudflareIpv4], [], WithFallback(CloudflareIpv4, CloudflareTemplate))).StateSentence);
        Assert.Equal(
            "Lookups leave this PC without encryption",
            Describe(CreateWifi([RouterAddress], [])).StateSentence);
        Assert.Equal(
            "DNS Guardian waits for Internet access, then checks again by itself",
            Describe(WindowsConnectivityLevel.ConstrainedInternetAccess, isOrganizationLikely: false, CreateWifi([RouterAddress], [])).StateSentence);
    }

    [Fact]
    public void TheLine_EndsAtAProvider_ARouter_OrNothingReached_WithItsAddressesInTheTooltip()
    {
        HomeLine secured = Describe(CreateWifi([Quad9Ipv4, Quad9SecondIpv4], [], Encrypted(Quad9Ipv4, Quad9Template), Encrypted(Quad9SecondIpv4, Quad9Template))).Line!;
        Assert.Equal(HomeDestinationKind.DnsProvider, secured.DestinationKind);
        Assert.Equal(EvidenceLineKind.EncryptionRequired, secured.LineKind);
        Assert.Equal("Quad9", secured.DestinationCaption);
        Assert.Equal("Quad9: 9.9.9.9 and 149.112.112.112", secured.DestinationTooltip);
        Assert.Equal("This PC to Quad9, Wi-Fi, encryption required. IPv4 DNS servers: 9.9.9.9 and 149.112.112.112 (Quad9). Provided by the network. Internet access not reported.", secured.SpokenSentence);

        HomeLine router = Describe(CreateWifi([RouterAddress], [])).Line!;
        Assert.Equal(HomeDestinationKind.LocalNetwork, router.DestinationKind);
        Assert.Equal(EvidenceLineKind.NotEncrypted, router.LineKind);
        Assert.Equal("Your router", router.DestinationCaption);

        HomeLine serverOfAnOrganization = Describe(CreateWifi([RouterAddress], []), isOrganizationLikely: true).Line!;
        Assert.Equal(HomeDestinationKind.LocalNetwork, serverOfAnOrganization.DestinationKind);
        Assert.Equal("A server on your network", serverOfAnOrganization.DestinationCaption);

        HomeLine notReached = Describe(WindowsConnectivityLevel.ConstrainedInternetAccess, isOrganizationLikely: false, CreateWifi([RouterAddress], [])).Line!;
        Assert.Equal(HomeDestinationKind.NotReached, notReached.DestinationKind);
        Assert.Equal(EvidenceLineKind.NotReached, notReached.LineKind);
        Assert.Equal("Not reached", notReached.DestinationCaption);
    }

    [Fact]
    public void AServerThatIsNotRecognized_OrSettingsNotReported_EndTheLineAtNothingKnown()
    {
        HomeSummary notRecognized = Describe(CreateWifi([UnrecognizedAddress], []));
        Assert.Equal(HomeDestinationKind.Unknown, notRecognized.Line!.DestinationKind);
        Assert.Equal("Not recognized", notRecognized.Line.DestinationCaption);
        Assert.Equal("Lookups leave this PC without encryption", notRecognized.StateSentence);

        // The fixed sentence would claim to know the setting, so the cause is named instead.
        HomeSummary notReported = Describe(CreateWifi([], []));
        Assert.Equal(HomeDestinationKind.Unknown, notReported.Line!.DestinationKind);
        Assert.Equal(EvidenceLineKind.NotConfirmed, notReported.Line.LineKind);
        Assert.Equal("Not confirmed", notReported.Line.DestinationCaption);
        Assert.Equal("DNS Guardian could not confirm how lookups are set up", notReported.StateSentence);
    }

    [Fact]
    public void WithSeveralConnections_TheLineIsForTheOneThatDecidesTheState()
    {
        HomeSummary summary = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateConnection("Ethernet", [RouterAddress], [], DnsServerSource.AutomaticFromNetwork));

        Assert.Equal(DnsProtectionState.DnsNotSecured, summary.State);
        Assert.Equal("Your router", summary.Line!.DestinationCaption);
        Assert.StartsWith("This PC to Your router, Ethernet, not encrypted.", summary.Line.SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void AVirtualAdapterNeverDecidesTheLine_AndTheCaptionNamesAProvider_NeverAnAdapter()
    {
        // The tunnel is named like a provider, as on the acceptance PC (request 9).
        HomeSummary summary = Describe(
            CreateWifi([RouterAddress], []),
            CreateVirtualAdapter("Quad9", IPAddress.Parse("10.8.0.1")));

        Assert.Equal(HomeDestinationKind.LocalNetwork, summary.Line!.DestinationKind);
        Assert.Equal("Your router", summary.Line.DestinationCaption);

        HomeSummary secured = Describe(
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
            CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1")));
        Assert.Equal(HomeDestinationKind.DnsProvider, secured.Line!.DestinationKind);
        Assert.Equal(EvidenceLineKind.EncryptionRequired, secured.Line.LineKind);
        Assert.Equal("Quad9", secured.Line.DestinationCaption);
    }

    [Fact]
    public void WhenTheOwnConnectionAndAVirtualAdapterAreBothNotEncrypted_TheOwnConnectionIsDrawn()
    {
        HomeSummary summary = Describe(
            CreateWifi([RouterAddress], []),
            CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1")));

        Assert.Equal("Your router", summary.Line!.DestinationCaption);
        Assert.Equal("Lookups leave this PC without encryption. A VPN or virtual network also uses its own DNS.", summary.StateSentence);
    }

    [Fact]
    public void WhenAPolicyTurnsEncryptionOff_TheLineKeepsItsProvider_AndTheSentenceNamesThePolicy()
    {
        HomeSummary summary = Describe(
            WindowsConnectivityLevel.InternetAccess,
            isOrganizationLikely: false,
            DnsOverHttpsSystemPolicy.Prohibited,
            CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)));

        Assert.Equal(HomeDestinationKind.DnsProvider, summary.Line!.DestinationKind);
        Assert.Equal(EvidenceLineKind.NotEncrypted, summary.Line.LineKind);
        Assert.Equal("Quad9", summary.Line.DestinationCaption);
        Assert.Equal("A Windows policy turns DNS encryption off", summary.StateSentence);
    }

    [Fact]
    public void WithNoConnectionToDraw_TheLineClaimsNothingAboutTheFarEnd()
    {
        HomeSummary summary = Describe();

        Assert.Equal(HomeDestinationKind.Unknown, summary.Line!.DestinationKind);
        Assert.Equal(EvidenceLineKind.NotConfirmed, summary.Line.LineKind);
        Assert.Equal("Not confirmed", summary.Line.DestinationCaption);
        Assert.Equal("No Wi-Fi or Ethernet connection was found to check", summary.StateSentence);
    }

    [Fact]
    public void AConnectionsCardOnHome_SaysWhoAnswersAndTheSettingInPlainWords_WithoutTheProtocolsName()
    {
        Assert.Equal(
            "Internet access not reported · Your router · not encrypted",
            Describe(CreateWifi([RouterAddress], [])).EvidenceRows[0].HomeCardDescription);
        Assert.Equal(
            "Internet access not reported · Quad9 · encryption required",
            Describe(CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template))).EvidenceRows[0].HomeCardDescription);
    }

    [Theory]
    [InlineData(AdapterInternetAccess.InternetAccess, "Internet access · Quad9 · encryption required")]
    [InlineData(AdapterInternetAccess.NoInternetAccess, "No Internet access · Quad9 · encryption required")]
    [InlineData(AdapterInternetAccess.NotReported, "Internet access not reported · Quad9 · encryption required")]
    public void AConnectionsCard_BeginsWithWhetherWindowsReportsInternetAccessForIt_AndNeverGuesses(AdapterInternetAccess internetAccess, string expectedDescription)
    {
        NetworkAdapterDnsConfiguration wifi = CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template));

        HomeSummary summary = DescribeObserved(new ObservedNetworkAdapter(wifi, AdapterPolicy.Assess(wifi), internetAccess));

        Assert.Equal(expectedDescription, summary.EvidenceRows[0].HomeCardDescription);
        Assert.EndsWith($" {summary.EvidenceRows[0].InternetAccessText}.", summary.EvidenceRows[0].SpokenSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void AVpnsCardOnHome_SaysNothingAboutInternetAccess_AndOnDetailsSaysItIsAboutTheTunnelItself()
    {
        // Windows reports a WireGuard tunnel as a connection without Internet access of
        // its own while it carries traffic. "No Internet access" would read as "the VPN
        // is down" (owner and design session, 2026-12-10).
        NetworkAdapterDnsConfiguration wifi = CreateWifi([RouterAddress], []);
        NetworkAdapterDnsConfiguration tunnel = CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1"));

        HomeSummary summary = DescribeObserved(
            new ObservedNetworkAdapter(wifi, AdapterPolicy.Assess(wifi), AdapterInternetAccess.NoInternetAccess),
            new ObservedNetworkAdapter(tunnel, AdapterPolicy.Assess(tunnel), AdapterInternetAccess.NoInternetAccess));

        Assert.StartsWith("No Internet access · ", summary.EvidenceRows[0].HomeCardDescription, StringComparison.Ordinal);
        Assert.Contains(new HomeConnectionFact("Internet", "No Internet access"), summary.EvidenceRows[0].Facts);

        HomeEvidenceRow vpnCard = summary.EvidenceRows[1];
        Assert.Equal("Test adapter description", vpnCard.HomeCardDescription.Split((char)10)[0]);
        Assert.DoesNotContain("Internet", vpnCard.HomeCardDescription, StringComparison.Ordinal);
        Assert.DoesNotContain("Internet", vpnCard.SpokenSentence, StringComparison.Ordinal);
        Assert.Contains(new HomeConnectionFact("Internet", "None of its own, as Windows reports"), vpnCard.Facts);

        // What Windows does report as Internet access is said as that, on Details.
        HomeSummary withInternet = DescribeObserved(
            new ObservedNetworkAdapter(tunnel, AdapterPolicy.Assess(tunnel), AdapterInternetAccess.InternetAccess));
        Assert.Contains(new HomeConnectionFact("Internet", "Internet access"), withInternet.EvidenceRows[0].Facts);
    }

    [Fact]
    public void ASignInNetwork_HasLimitedInternetAccess_NotNone()
    {
        NetworkAdapterDnsConfiguration wifi = CreateWifi([RouterAddress], []);

        HomeSummary summary = DescribeObserved(new ObservedNetworkAdapter(wifi, AdapterPolicy.Assess(wifi), AdapterInternetAccess.LimitedInternetAccess));

        Assert.Equal("Limited Internet access · Your router · not encrypted", summary.EvidenceRows[0].HomeCardDescription);
    }

    [Fact]
    public void TheFirstGroupsHeading_NamesTheKindsThatAreInIt()
    {
        NetworkAdapterDnsConfiguration wifi = CreateWifi([RouterAddress], []);
        NetworkAdapterDnsConfiguration tunnel = CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1"));
        NetworkAdapterDnsConfiguration cellular = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.MobileBroadband, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false),
            displayName: "Cellular",
            ipv4DnsServers: [IPAddress.Parse("10.20.0.1")]);
        NetworkAdapterDnsConfiguration bluetooth = TestAdapters.Create(
            isOperational: true,
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.Ethernet, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: true),
            displayName: "Bluetooth Network Connection",
            ipv4DnsServers: [IPAddress.Parse("10.30.0.1")]);

        HomeSummary onlyWifi = Describe(wifi, tunnel);
        Assert.Equal("Wi-Fi and Ethernet", onlyWifi.DescribeGroupHeading(HomeConnectionGroup.WifiAndEthernet));
        Assert.Equal("VPN or virtual network", onlyWifi.DescribeGroupHeading(HomeConnectionGroup.VpnOrVirtualNetwork));

        HomeSummary withCellular = Describe(wifi, cellular, tunnel);
        Assert.Equal(HomeConnectionGroup.WifiAndEthernet, withCellular.EvidenceRows.Single(row => row.ConnectionName == "Cellular").Group);
        Assert.Equal("Wi-Fi, Ethernet and Cellular", withCellular.DescribeGroupHeading(HomeConnectionGroup.WifiAndEthernet));

        // A kind that has no word in the heading.
        Assert.Equal("Your connections", Describe(wifi, cellular, bluetooth, tunnel).DescribeGroupHeading(HomeConnectionGroup.WifiAndEthernet));
    }

    [Fact]
    public void WithAVpnThatIsNotSetToRequireEncryption_TheOpeningSentenceOfDetails_SpeaksOfTheOwnConnectionsOnly()
    {
        IPAddress vpnServer = IPAddress.Parse("10.8.0.1");
        NetworkAdapterDnsConfiguration securedWifi = CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template));

        // Without a VPN, and with one for which Windows holds required encryption, "in use" is true.
        Assert.Equal(
            "Every DNS server in use is set up for encrypted lookups, with no unencrypted fallback.",
            Describe(securedWifi).WhySentence);
        Assert.Equal(
            "Every DNS server in use is set up for encrypted lookups, with no unencrypted fallback.",
            Describe(securedWifi, CreateVirtualAdapter("Work VPN", vpnServer, Encrypted(vpnServer, "https://dns.work.example/dns-query"))).WhySentence);

        Assert.Equal(
            "Every DNS server on your Wi-Fi and Ethernet connections is set up for encrypted lookups, with no unencrypted fallback.",
            Describe(securedWifi, CreateVirtualAdapter("Work VPN", vpnServer)).WhySentence);

        Assert.Equal(
            "Lookups on your Wi-Fi and Ethernet connections are set up to be encrypted, but Windows may fall back to unencrypted DNS.",
            Describe(CreateWifi([Quad9Ipv4], [], WithFallback(Quad9Ipv4, Quad9Template)), CreateVirtualAdapter("Work VPN", vpnServer)).WhySentence);
    }

    [Fact]
    public void WithinAGroup_TheConnectionWindowsPrefersComesFirst_ThenThoseWithInternetAccess()
    {
        NetworkAdapterDnsConfiguration wifi = CreateWifi([RouterAddress], []);
        NetworkAdapterDnsConfiguration ethernet = CreateConnection("Ethernet", [RouterAddress], [], DnsServerSource.AutomaticFromNetwork);
        NetworkAdapterDnsConfiguration secondEthernet = CreateConnection("Ethernet 2", [RouterAddress], [], DnsServerSource.AutomaticFromNetwork);
        NetworkAdapterDnsConfiguration firstVpn = CreateVirtualAdapter("First VPN", IPAddress.Parse("10.8.0.1"));
        NetworkAdapterDnsConfiguration secondVpn = CreateVirtualAdapter("Second VPN", IPAddress.Parse("10.9.0.1"));

        HomeSummary summary = DescribeObserved(
            new ObservedNetworkAdapter(firstVpn, AdapterPolicy.Assess(firstVpn), AdapterInternetAccess.NoInternetAccess),
            new ObservedNetworkAdapter(wifi, AdapterPolicy.Assess(wifi), AdapterInternetAccess.NoInternetAccess),
            new ObservedNetworkAdapter(ethernet, AdapterPolicy.Assess(ethernet), AdapterInternetAccess.InternetAccess),
            new ObservedNetworkAdapter(secondEthernet, AdapterPolicy.Assess(secondEthernet), AdapterInternetAccess.InternetAccess, IsPreferredByWindows: true),
            new ObservedNetworkAdapter(secondVpn, AdapterPolicy.Assess(secondVpn), AdapterInternetAccess.InternetAccess));

        Assert.Equal(
            ["Ethernet 2", "Ethernet", "Wi-Fi", "Second VPN", "First VPN"],
            summary.EvidenceRows.Select(row => row.ConnectionName));
    }

    [Fact]
    public void AConnectionGetsACard_OnlyWhenItIsConnectedAndHasDnsServers()
    {
        NetworkAdapterDnsConfiguration wifi = CreateWifi([RouterAddress], []);
        NetworkAdapterDnsConfiguration vpnWithoutDns = TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName: "Virtual switch");
        NetworkAdapterDnsConfiguration disconnectedVpn = TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: "Idle VPN", ipv4DnsServers: [IPAddress.Parse("10.8.0.1")]);

        HomeSummary summary = Describe(wifi, vpnWithoutDns, disconnectedVpn);

        Assert.Equal(["Wi-Fi"], summary.EvidenceRows.Select(row => row.ConnectionName));
        Assert.False(summary.HasVpnOrVirtualNetwork);
        Assert.Equal("Lookups leave this PC without encryption", summary.StateSentence);
    }

    [Fact]
    public void ACardOnDetails_SaysTheSettingWithoutRepeatingTheConnectionsName()
    {
        Assert.Equal(
            "Not encrypted",
            Describe(CreateWifi([RouterAddress], [])).EvidenceRows[0].SettingWithoutConnectionName);
        Assert.Equal(
            "No encryption set in Windows",
            Describe(
                CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)),
                CreateVirtualAdapter("Work VPN", IPAddress.Parse("10.8.0.1"))).EvidenceRows[1].SettingWithoutConnectionName);
    }

    // ---- When DNS was checked, and the last change --------------------------------------

    [Fact]
    public void TheWordsBesideCheckAgain_SayWhenDnsWasChecked()
    {
        string checkedLabel = HomeDescriber.DescribeChecked(ObservationTime, ObservationTime.AddMinutes(5), System.Globalization.CultureInfo.GetCultureInfo("en-GB"));

        Assert.Equal("Checked today at 14:31", checkedLabel);
    }

    [Fact]
    public void WithoutAnyChange_DetailsSaysNoneWasSeen()
    {
        Assert.Equal(
            "No changes seen yet.",
            HomeDescriber.DescribeLastChange(latestChange: null, ObservationTime, System.Globalization.CultureInfo.GetCultureInfo("en-GB")));
    }

    [Theory]
    [InlineData(DnsChangeAttribution.DnsGuardian, "made by DNS Guardian")]
    [InlineData(DnsChangeAttribution.NetworkContext, "first seen")]
    [InlineData(DnsChangeAttribution.Unknown, "first seen")]
    public void TheLastChange_IsNamedWithItsConnection_AndWhatIsKnownOfItsOrigin(DnsChangeAttribution attribution, string expectedOrigin)
    {
        DnsConfigurationChangeEvent latestChange = new(
            ObservationTime.AddDays(-1).AddHours(-5),
            PreviousConfiguration: null,
            new RecordedAdapterDnsConfiguration(Guid.NewGuid(), "Wi-Fi", [], [], DnsServerSource.AutomaticFromNetwork, DnsServerSource.AutomaticFromNetwork),
            ObservationTrigger.DnsConfigurationChangeSignal,
            attribution);

        string lastChange = HomeDescriber.DescribeLastChange(latestChange, ObservationTime, System.Globalization.CultureInfo.GetCultureInfo("en-GB"));

        Assert.Equal($"Last change: yesterday 09:31, Wi-Fi, {expectedOrigin}.", lastChange);
    }

    [Fact]
    public void UnderDnsSecured_TheSentenceNamesTheProviderFirst_ThenSaysEncrypted()
    {
        HomeSummary secured = Describe(CreateWifi([Quad9Ipv4], [], Encrypted(Quad9Ipv4, Quad9Template)));

        Assert.Equal("Lookups go to Quad9, encrypted", secured.StateSentence);
        Assert.Equal("Lookups go to Quad9, encrypted.", secured.DescribeSentenceOnHome(testReport: null, isTestPending: false));
    }

    [Fact]
    public void UnderDnsSecured_AProviderThatIsNotKnownByName_IsCalledAnUnrecognizedDnsService()
    {
        IPAddress serverNobodyKnows = IPAddress.Parse("203.0.113.53");

        HomeSummary secured = Describe(CreateWifi([serverNobodyKnows], [], Encrypted(serverNobodyKnows, "https://dns.example/dns-query")));

        Assert.Equal(DnsProtectionState.DnsSecured, secured.State);
        Assert.Equal("Lookups go to an unrecognized DNS service, encrypted", secured.StateSentence);
    }

    [Fact]
    public void TheLastChange_DoesNotSayChangedOnThisPc_AndKeepsWhatElseIsKnown()
    {
        System.Globalization.CultureInfo british = System.Globalization.CultureInfo.GetCultureInfo("en-GB");
        Guid adapterId = Guid.NewGuid();
        RecordedAdapterDnsConfiguration Configuration(string address, DnsServerSource source) => new(
            adapterId,
            "Ethernet 2",
            [new RecordedDnsServer(address, DnsServerEncryptionConfiguration.NotConfigured, null)],
            [],
            source,
            source);

        // One hand-set provider to another: "changed on this PC, outside DNS Guardian" in History.
        DnsConfigurationChangeEvent changed = new(
            ObservationTime.AddHours(-1),
            Configuration("9.9.9.9", DnsServerSource.ManuallyConfigured),
            Configuration("1.1.1.1", DnsServerSource.ManuallyConfigured),
            ObservationTrigger.DnsConfigurationChangeSignal,
            DnsChangeAttribution.Unknown);
        Assert.Equal("changed on this PC, outside DNS Guardian", DnsConfigurationChangeDescriber.DescribeHowItCameAbout(changed));
        Assert.EndsWith(", Ethernet 2, outside DNS Guardian.", HomeDescriber.DescribeLastChange(changed, ObservationTime, british), StringComparison.Ordinal);

        // What was done is still said when it is more than "changed".
        DnsConfigurationChangeEvent switchedToAutomatic = changed with { NewConfiguration = Configuration("192.168.1.1", DnsServerSource.AutomaticFromNetwork) };
        Assert.EndsWith(", Ethernet 2, switched to automatic on this PC, outside DNS Guardian.", HomeDescriber.DescribeLastChange(switchedToAutomatic, ObservationTime, british), StringComparison.Ordinal);
    }

    [Fact]
    public void TheChangesOfADayOnTheHistoryPage_AreHeadedTodayYesterdayOrTheDate()
    {
        System.Globalization.CultureInfo british = System.Globalization.CultureInfo.GetCultureInfo("en-GB");

        Assert.Equal("Today", HomeDescriber.DescribeDayHeading(ObservationTime, ObservationTime.AddMinutes(5), british));
        Assert.Equal("Yesterday", HomeDescriber.DescribeDayHeading(ObservationTime.AddDays(-1), ObservationTime, british));
        Assert.Equal(
            ObservationTime.AddDays(-3).ToString("M", british),
            HomeDescriber.DescribeDayHeading(ObservationTime.AddDays(-3), ObservationTime, british));
        Assert.Equal(
            ObservationTime.AddYears(-1).ToString("d", british),
            HomeDescriber.DescribeDayHeading(ObservationTime.AddYears(-1), ObservationTime, british));
    }

    [Fact]
    public void TheExplanation_SaysWhichStateItIsFor_AndWhenThatWasChecked()
    {
        string lead = HomeDescriber.DescribeExplanationLead("DNS Not Secured", ObservationTime, ObservationTime.AddMinutes(5), System.Globalization.CultureInfo.GetCultureInfo("en-GB"));

        Assert.Equal("For DNS Not Secured, as checked today at 14:31.", lead);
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
            string everything = string.Join(" ", summary.ProviderLine, summary.StateSentence, summary.WhySentence, summary.UseQuad9Note, summary.SecondaryLine);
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
        return Describe(connectivityLevel, isOrganizationLikely, DnsOverHttpsSystemPolicy.NotConfigured, connections);
    }

    private static HomeSummary DescribeObserved(params ObservedNetworkAdapter[] adapters)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(WindowsConnectivityLevel.InternetAccess, ObservationTime),
            adapters,
            DnsOverHttpsSystemPolicy.NotConfigured);

        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely: false);
    }

    private static HomeSummary Describe(
        WindowsConnectivityLevel connectivityLevel,
        bool isOrganizationLikely,
        DnsOverHttpsSystemPolicy systemPolicy,
        params NetworkAdapterDnsConfiguration[] connections)
    {
        DnsObservation observation = new(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            connections.Select(connection => new ObservedNetworkAdapter(connection, AdapterPolicy.Assess(connection))).ToList(),
            systemPolicy);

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

    private static NetworkAdapterDnsConfiguration CreateVirtualAdapter(string displayName, IPAddress serverAddress, params DnsOverHttpsServerSetting[] settings)
    {
        return TestAdapters.Create(isOperational: true, TestAdapters.SoftwareEthernet, displayName, [serverAddress], [], settings);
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
