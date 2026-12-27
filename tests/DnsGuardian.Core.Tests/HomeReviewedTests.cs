using System.Globalization;
using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Request 17, "Home reviewed": the header in one reading order, the action with its
/// reason in one card, the DNS setting that says what is in use, and the link to
/// Quad9's own check page. The rules these tests protect: nothing here decides when or
/// how DNS is changed; the app never recommends a change it will first question;
/// "asked second" is said only where Microsoft's stated order supports it; and the link
/// is offered only when the app's own test says Quad9 answered.
/// </summary>
public sealed class HomeReviewedTests
{
    private static readonly DateTimeOffset ObservationTime = new(2026, 12, 11, 3, 0, 0, TimeSpan.Zero);
    private static readonly CultureInfo UnitedStates = CultureInfo.GetCultureInfo("en-US");
    private static readonly IPAddress Router = IPAddress.Parse("192.168.10.1");
    private static readonly IPAddress Cloudflare = IPAddress.Parse("1.1.1.1");
    private const string Quad9Template = "https://dns.quad9.net/dns-query";

    private static readonly NetworkAdapterDnsConfiguration EthernetOnRouter = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet",
        ipv4DnsServers: [Router]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [Router] };

    private static readonly NetworkAdapterDnsConfiguration EthernetWithCloudflareUnencrypted = TestAdapters.Create(
        isOperational: true,
        TestAdapters.HardwareEthernet,
        displayName: "Ethernet",
        ipv4DnsServers: [Cloudflare],
        ipv4DnsServerSource: DnsServerSource.ManuallyConfigured) with { Ipv4InterfaceMetric = 25 };

    private static readonly NetworkAdapterDnsConfiguration Tunnel = TestAdapters.Create(
        isOperational: true,
        TestAdapters.SoftwareEthernet,
        displayName: "Office",
        ipv4DnsServers: [IPAddress.Parse("10.2.0.1")]) with { Ipv4InterfaceMetric = 5, AdapterDescription = "WireGuard Tunnel" };

    // ---- Part A: the sentence under DNS Not Secured says what follows ----------------------

    [Fact]
    public void BehindARouter_WithNothingKnownBeyondIt_TheProviderIsSaidWithPossibly()
    {
        HomeSummary summary = Summarize([EthernetOnRouter]);

        const string expected = "Lookups leave this PC without encryption. Whoever runs this network, and possibly your Internet provider, can see which websites you look up.";
        Assert.Equal(expected, summary.DescribeSentenceOnHome(testReport: null, isTestPending: false));
        Assert.Equal(expected, summary.DescribeSentenceOnHome(Test(Quad9TestOutcome.AnotherServiceAnswered), isTestPending: false));
        Assert.Equal(expected, summary.DescribeSentenceOnHome(Test(Quad9TestOutcome.AnsweredOverPlainDns), isTestPending: false));

        // What a screen reader is told once per change of state does not depend on the test.
        Assert.Equal("Lookups leave this PC without encryption", summary.StateSentence);
    }

    [Fact]
    public void BehindARouter_WhenQuad9ReportsTheLookupArrivedEncrypted_OnlyTheNetworkIsNamed()
    {
        HomeSummary summary = Summarize([EthernetOnRouter]);

        Assert.Equal(
            "Lookups leave this PC without encryption. Whoever runs this network can see which websites you look up.",
            summary.DescribeSentenceOnHome(Test(Quad9TestOutcome.AnsweredOverDnsOverHttps), isTestPending: false));
    }

    [Fact]
    public void BehindARouter_WhileQuad9sTestIsStillToAnswer_OnlyWhatIsCertainIsSaid()
    {
        // True whatever the test answers; "and possibly your Internet provider" is added
        // only once the test has answered and left it open (owner decision 145).
        Assert.Equal(
            "Lookups leave this PC without encryption. Whoever runs this network can see which websites you look up.",
            Summarize([EthernetOnRouter]).DescribeSentenceOnHome(testReport: null, isTestPending: true));

        // Straight to a provider nothing depends on the test, so nothing waits for it.
        Assert.Equal(
            "Lookups leave this PC without encryption. Whoever runs this network, and your Internet provider, can see which websites you look up.",
            Summarize([EthernetWithCloudflareUnencrypted]).DescribeSentenceOnHome(testReport: null, isTestPending: true));
    }

    [Fact]
    public void UnencryptedStraightToAProvider_TheInternetProviderIsNamedWithoutPossibly()
    {
        HomeSummary summary = Summarize([EthernetWithCloudflareUnencrypted]);

        Assert.Equal(
            "Lookups leave this PC without encryption. Whoever runs this network, and your Internet provider, can see which websites you look up.",
            summary.DescribeSentenceOnHome(testReport: null, isTestPending: false));
    }

    [Fact]
    public void WhereAnOrganizationLikelyRunsTheNetwork_NoSecondSentenceIsAdded()
    {
        HomeSummary summary = Summarize([EthernetOnRouter], isOrganizationLikely: true);

        Assert.Equal("Lookups leave this PC without encryption.", summary.DescribeSentenceOnHome(testReport: null, isTestPending: false));
    }

    [Fact]
    public void TheSecondSentenceComesBeforeTheOneAboutAVpn_AndOnlyInDnsNotSecured()
    {
        NetworkAdapterDnsConfiguration vpnThatIsNotAskedFirst = Tunnel with { Ipv4InterfaceMetric = 50 };

        Assert.Equal(
            "Lookups leave this PC without encryption. Whoever runs this network, and possibly your Internet provider, can see which websites you look up. A VPN or virtual network also uses its own DNS.",
            Summarize([EthernetOnRouter, vpnThatIsNotAskedFirst]).DescribeSentenceOnHome(testReport: null, isTestPending: false));

        // DNS via VPN keeps its own sentence, now with its full stop.
        Assert.Equal("Windows prefers a VPN's DNS for your lookups.", Summarize([EthernetOnRouter, Tunnel]).DescribeSentenceOnHome(testReport: null, isTestPending: false));
        Assert.Equal("Lookups go to Quad9, encrypted.", Summarize([CreateEthernetWithProfile(DnsProfile.Quad9Secure)]).DescribeSentenceOnHome(testReport: null, isTestPending: false));
    }

    [Fact]
    public void TheLastChangeInTheHeader_IsShort_AndEndsWithoutAFullStop()
    {
        RecordedAdapterDnsConfiguration before = Record("Ethernet", [Router], DnsServerSource.AutomaticFromNetwork);
        RecordedAdapterDnsConfiguration after = Record("Ethernet", [IPAddress.Parse("9.9.9.9")], DnsServerSource.ManuallyConfigured) with { AdapterId = before.AdapterId };
        DateTimeOffset changedAt = ObservationTime.AddMinutes(-30);

        Assert.Equal("No changes seen yet", HomeDescriber.DescribeLastChangeOnHome(null, ObservationTime, UnitedStates));
        Assert.Equal(
            "Last change today 2:30 AM, by DNS Guardian",
            HomeDescriber.DescribeLastChangeOnHome(new DnsConfigurationChangeEvent(changedAt, before, after, ObservationTrigger.UserRequested, DnsChangeAttribution.DnsGuardian), ObservationTime, UnitedStates));
        Assert.Equal(
            "Last change today 2:30 AM, put back by DNS Guardian",
            HomeDescriber.DescribeLastChangeOnHome(new DnsConfigurationChangeEvent(changedAt, before, before, ObservationTrigger.UserRequested, DnsChangeAttribution.DnsGuardianPutBack), ObservationTime, UnitedStates));
        Assert.Equal(
            "Last change today 2:30 AM, Ethernet first seen",
            HomeDescriber.DescribeLastChangeOnHome(new DnsConfigurationChangeEvent(changedAt, null, after, ObservationTrigger.DnsConfigurationChangeSignal, DnsChangeAttribution.Unknown), ObservationTime, UnitedStates));
        Assert.Equal(
            "Last change today 2:30 AM, Ethernet, set on this PC, outside DNS Guardian",
            HomeDescriber.DescribeLastChangeOnHome(new DnsConfigurationChangeEvent(changedAt, before, after, ObservationTrigger.DnsConfigurationChangeSignal, DnsChangeAttribution.Unknown), ObservationTime, UnitedStates));
    }

    // ---- Part B: the reason and the button in one card -------------------------------------

    [Fact]
    public void InDnsNotSecured_TheActionIsRecommended_WithItsReason()
    {
        HomeRecommendation? card = HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter]), testReport: null, isChangeConfirmedFirst: false);

        Assert.Equal(
            new HomeRecommendation(
                "Encrypt your lookups with Quad9",
                "Switches this PC to Quad9's encrypted DNS. You can undo it.",
                HomeRecommendationAction.UseQuad9,
                IsRecommended: true),
            card);
    }

    [Fact]
    public void WhenQuad9AlreadyAnswersThroughTheRouter_TheCardSaysWhatSettingItHereStillGains()
    {
        HomeRecommendation? card = HomeRecommendationDescriber.Describe(
            Summarize([EthernetOnRouter]),
            Test(Quad9TestOutcome.AnsweredOverDnsOverHttps),
            isChangeConfirmedFirst: false);

        Assert.Equal("Set Quad9 on this PC too", card?.Title);
        Assert.Equal(
            "Sets Quad9 on this PC, so lookups are encrypted as they leave it, even if the router changes. Windows asks you first, and you can undo it.",
            card?.Description);
        Assert.True(card?.IsRecommended);
    }

    /// <summary>
    /// Owner decision of 2026-12-22 (decision 180): the button reads "Secure my DNS", so the
    /// sentence beside it names Quad9 before the press, and says the change can be undone
    /// (decision 91). Each cause's exact words are owned by its own test.
    /// </summary>
    [Theory]
    [InlineData("router")]
    [InlineData("router, Quad9 answered")]
    [InlineData("DNS server on the network, Quad9 answered")]
    [InlineData("Cloudflare without encryption")]
    [InlineData("Quad9 with fallback")]
    [InlineData("VPN asked first")]
    [InlineData("rule for every name")]
    [InlineData("confirmed first")]
    public void EveryReasonBesideSecureMyDns_NamesQuad9_AndSaysTheChangeCanBeUndone(string cause)
    {
        NetworkAdapterDnsConfiguration ethernetOnADnsServerThatIsNotTheRouter = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [IPAddress.Parse("192.168.10.53")]) with { Ipv4InterfaceMetric = 25, Ipv4DefaultGateways = [Router] };
        NetworkAdapterDnsConfiguration quad9WithFallback = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [IPAddress.Parse("9.9.9.9")],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(IPAddress.Parse("9.9.9.9"), Quad9Template, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: true)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);
        NameResolutionRule ruleForEveryName = new(["."], [IPAddress.Parse("127.0.0.1")], null);
        Quad9TestReport quad9Answered = Test(Quad9TestOutcome.AnsweredOverDnsOverHttps);

        HomeRecommendation? card = cause switch
        {
            "router" => HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter]), testReport: null, isChangeConfirmedFirst: false),
            "router, Quad9 answered" => HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter]), quad9Answered, isChangeConfirmedFirst: false),
            "DNS server on the network, Quad9 answered" => HomeRecommendationDescriber.Describe(Summarize([ethernetOnADnsServerThatIsNotTheRouter]), quad9Answered, isChangeConfirmedFirst: false),
            "Cloudflare without encryption" => HomeRecommendationDescriber.Describe(Summarize([EthernetWithCloudflareUnencrypted]), testReport: null, isChangeConfirmedFirst: false),
            "Quad9 with fallback" => HomeRecommendationDescriber.Describe(Summarize([quad9WithFallback]), testReport: null, isChangeConfirmedFirst: false),
            "VPN asked first" => HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter, Tunnel]), testReport: null, isChangeConfirmedFirst: false),
            "rule for every name" => HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter], rules: [ruleForEveryName]), testReport: null, isChangeConfirmedFirst: true),
            "confirmed first" => HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter]), testReport: null, isChangeConfirmedFirst: true),
            _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, "Not a cause of this test."),
        };

        Assert.Equal(HomeRecommendationAction.UseQuad9, card?.Action);
        Assert.Contains("Quad9", card!.Description, StringComparison.Ordinal);
        Assert.Contains("can undo it", card.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void AChangeThatIsConfirmedFirst_IsNeverTheRecommendedOne()
    {
        HomeRecommendation? card = HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter]), testReport: null, isChangeConfirmedFirst: true);

        Assert.Equal("Encrypt your lookups with Quad9", card?.Title);
        Assert.False(card?.IsRecommended);
    }

    [Fact]
    public void WhereSettingQuad9ReplacesAProvider_TheCardSaysSo()
    {
        HomeRecommendation? card = HomeRecommendationDescriber.Describe(Summarize([EthernetWithCloudflareUnencrypted]), testReport: null, isChangeConfirmedFirst: false);

        Assert.Equal("Encrypt your lookups with Quad9", card?.Title);
        Assert.Equal("Replaces Cloudflare with Quad9, with encryption required. Windows asks you first, and you can undo it.", card?.Description);
    }

    [Fact]
    public void InDnsPartlySecured_TheCardKeepsThePresentActionAndReason()
    {
        NetworkAdapterDnsConfiguration quad9WithFallback = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: [IPAddress.Parse("9.9.9.9")],
            dnsOverHttpsServerSettings: [new DnsOverHttpsServerSetting(IPAddress.Parse("9.9.9.9"), Quad9Template, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: true)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        HomeRecommendation? card = HomeRecommendationDescriber.Describe(Summarize([quad9WithFallback]), testReport: null, isChangeConfirmedFirst: false);

        Assert.Equal("Require encryption with Quad9", card?.Title);
        Assert.Equal(
            "Sets Quad9 again with encryption required, which turns the unencrypted fallback off. Windows asks you first, and you can undo it.",
            card?.Description);
        Assert.True(card?.IsRecommended);
    }

    [Fact]
    public void BehindAVpnAskedFirst_TheActionIsNeverRecommended_AndNamesTheConnection()
    {
        // Even when nothing would be confirmed first: behind a VPN the card is about
        // your own connection, which claims no place after the VPN, and is never the
        // recommended action.
        HomeRecommendation? card = HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter, Tunnel]), testReport: null, isChangeConfirmedFirst: false);

        Assert.Equal(
            new HomeRecommendation(
                "Ethernet is set without encryption",
                "You can set Quad9 on Ethernet. Windows still prefers the VPN. Windows asks you first, and you can undo it.",
                HomeRecommendationAction.UseQuad9,
                IsRecommended: false),
            card);
    }

    [Fact]
    public void BesideARuleForEveryName_TheCardDoesNotClaimAnOrder()
    {
        // A rule was measured to send the names it covers to its own servers alone, so
        // the strip gives the connection no number, and the card no "second".
        NameResolutionRule ruleForEveryName = new(["."], [IPAddress.Parse("127.0.0.1")], null);

        HomeRecommendation? card = HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter], rules: [ruleForEveryName]), testReport: null, isChangeConfirmedFirst: true);

        Assert.Equal("Ethernet is set without encryption", card?.Title);
        Assert.Equal("You can set Quad9 on Ethernet. The rule still sends every lookup elsewhere. Windows asks you first, and you can undo it.", card?.Description);
        Assert.False(card?.IsRecommended);
    }

    [Fact]
    public void DnsSecured_AndNoInternetWithoutServersSetByHand_HaveNoCard()
    {
        Assert.Null(HomeRecommendationDescriber.Describe(Summarize([CreateEthernetWithProfile(DnsProfile.Quad9Secure)]), testReport: null, isChangeConfirmedFirst: false));
        Assert.Null(HomeRecommendationDescriber.Describe(Summarize([EthernetOnRouter], WindowsConnectivityLevel.None), testReport: null, isChangeConfirmedFirst: false));
    }

    [Fact]
    public void WithoutInternetAccess_WithServersSetByHand_TheCardCarriesUseAutomaticDns_AsAnOrdinaryButton()
    {
        HomeSummary summary = Summarize([CreateEthernetWithProfile(DnsProfile.Quad9Secure)], WindowsConnectivityLevel.None);

        HomeRecommendation? card = HomeRecommendationDescriber.Describe(summary, testReport: null, isChangeConfirmedFirst: false);

        Assert.Equal(HomeRecommendationAction.UseAutomaticDns, card?.Action);
        Assert.Equal("Use this network's own DNS", card?.Title);
        Assert.Equal(summary.SecondaryLine, card?.Description);
        Assert.False(card?.IsRecommended);
    }

    // ---- Part E: which DNS setting is in use, in words -------------------------------------------

    [Fact]
    public void TheSettingInUse_IsNamedForEachChoice()
    {
        Assert.Equal("Quad9", InUse(CreateEthernetWithProfile(DnsProfile.Quad9Secure)).Name);
        Assert.Equal("Quad9 without malware blocking", InUse(CreateEthernetWithProfile(DnsProfile.Quad9WithoutMalwareBlocking)).Name);
        Assert.Equal("automatic, from your network", InUse(EthernetOnRouter).Name);
        Assert.Equal(DnsSettingKind.Quad9, InUse(CreateEthernetWithProfile(DnsProfile.Quad9Secure)).Kind);
        Assert.Equal(DnsSettingKind.Automatic, InUse(EthernetOnRouter).Kind);
    }

    [Fact]
    public void AnythingElse_IsNamedByItsProviderWhenRecognized_AndAsServersSetInWindowsWhenNot()
    {
        NetworkAdapterDnsConfiguration notRecognized = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            ipv4DnsServers: [IPAddress.Parse("203.0.113.5")],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);
        NetworkAdapterDnsConfiguration twoProviders = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            ipv4DnsServers: [Cloudflare, IPAddress.Parse("8.8.8.8")],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        DnsSettingInUse cloudflare = InUse(EthernetWithCloudflareUnencrypted);
        Assert.Equal(DnsSettingKind.ProviderSetInWindows, cloudflare.Kind);
        Assert.Equal("Cloudflare, set in Windows", cloudflare.Name);
        Assert.Equal("Cloudflare, set in Windows", cloudflare.NameAsTitle);
        Assert.Equal("DNS servers set in Windows", InUse(notRecognized).Name);
        Assert.Equal("DNS servers set in Windows", InUse(twoProviders).Name);
    }

    [Fact]
    public void Quad9SetByHandWithoutRequiredEncryption_IsNotCalledTheChoiceQuad9()
    {
        // The choice Quad9 is "in use" only when Windows holds exactly what Use Quad9
        // sets. Quad9's address without encryption is a provider set in Windows, and
        // the page still offers the button.
        NetworkAdapterDnsConfiguration quad9Unencrypted = TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            ipv4DnsServers: [IPAddress.Parse("9.9.9.9")],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);

        Assert.Equal(new DnsSettingInUse(DnsSettingKind.ProviderSetInWindows, "Quad9, set in Windows"), InUse(quad9Unencrypted));
    }

    [Fact]
    public void ConnectionsSetDifferently_AreSaidToDiffer_AndNoConnectionIsSaidAsSuch()
    {
        NetworkAdapterDnsConfiguration wifiOnRouter = EthernetOnRouter with { AdapterId = Guid.NewGuid(), AdapterDisplayName = "Wi-Fi" };

        Assert.Equal(
            "different settings on different connections",
            DnsSettingDescriber.Describe(Observe([EthernetWithCloudflareUnencrypted, wifiOnRouter]), DnsProvider.BuiltIn).Name);
        Assert.Equal(
            new DnsSettingInUse(DnsSettingKind.NoConnection, "No active Wi-Fi or Ethernet connection"),
            DnsSettingDescriber.Describe(Observe([]), DnsProvider.BuiltIn));
        Assert.Equal("No active Wi-Fi or Ethernet connection", DnsSettingDescriber.Describe(Observe([]), DnsProvider.BuiltIn).Name);
    }

    [Fact]
    public void YourPreviousSettings_SayWhatTheyWereFromTheHistory_AndWhenTheyWereSaved()
    {
        RecordedAdapterDnsConfiguration before = Record("Ethernet", [Cloudflare], DnsServerSource.ManuallyConfigured);
        RecordedAdapterDnsConfiguration after = Record("Ethernet", [IPAddress.Parse("9.9.9.9")], DnsServerSource.ManuallyConfigured) with { AdapterId = before.AdapterId };
        DateTimeOffset savedAt = ObservationTime.AddDays(-1).AddHours(16).AddMinutes(18);
        KeptDnsChange keptChange = new(savedAt, [before.AdapterId]);
        DnsConfigurationChangeEvent ownChange = new(savedAt, before, after, ObservationTrigger.UserRequested, DnsChangeAttribution.DnsGuardian);
        DnsConfigurationChangeEvent changeBySomeoneElse = ownChange with { ObservedAtUtc = savedAt.AddMinutes(-5), Attribution = DnsChangeAttribution.Unknown };

        Assert.Equal(
            "Cloudflare, set in Windows. Saved yesterday at 7:18 PM",
            DnsSettingDescriber.DescribePreviousSettings(keptChange, [changeBySomeoneElse, ownChange], DnsProvider.BuiltIn, ObservationTime, UnitedStates));

        // The note holds no address. With the history cleared, only the time is left.
        Assert.Equal("Saved yesterday at 7:18 PM", DnsSettingDescriber.DescribePreviousSettings(keptChange, [], DnsProvider.BuiltIn, ObservationTime, UnitedStates));
        Assert.Equal("Saved yesterday at 7:18 PM", DnsSettingDescriber.DescribePreviousSettings(keptChange, [changeBySomeoneElse], DnsProvider.BuiltIn, ObservationTime, UnitedStates));
        Assert.Null(DnsSettingDescriber.DescribePreviousSettings(null, [ownChange], DnsProvider.BuiltIn, ObservationTime, UnitedStates));
    }

    [Fact]
    public void PreviousSettingsThatCameFromTheNetwork_AreCalledAutomatic()
    {
        RecordedAdapterDnsConfiguration before = Record("Ethernet", [Router], DnsServerSource.AutomaticFromNetwork);
        RecordedAdapterDnsConfiguration after = Record("Ethernet", [IPAddress.Parse("9.9.9.9")], DnsServerSource.ManuallyConfigured) with { AdapterId = before.AdapterId };
        KeptDnsChange keptChange = new(ObservationTime.AddHours(-1), [before.AdapterId]);
        DnsConfigurationChangeEvent ownChange = new(keptChange.MadeAtUtc, before, after, ObservationTrigger.UserRequested, DnsChangeAttribution.DnsGuardian);

        Assert.Equal(
            "Automatic, from your network. Saved today at 2:00 AM",
            DnsSettingDescriber.DescribePreviousSettings(keptChange, [ownChange], DnsProvider.BuiltIn, ObservationTime, UnitedStates));
    }

    [Theory]
    [InlineData(false, "Quad9. Saved today at 2:00 AM")]
    [InlineData(true, "Quad9 without malware blocking. Saved today at 2:00 AM")]
    public void PreviousSettingsThatDnsGuardianMade_AreNamedAsThePageNamesTheChoice(bool isWithoutMalwareBlocking, string expected)
    {
        // Seen on build 0.1.1141.0: "Quad9 (no malware blocking), set in Windows".
        DnsProfile profile = isWithoutMalwareBlocking ? DnsProfile.Quad9WithoutMalwareBlocking : DnsProfile.Quad9Secure;
        List<RecordedDnsServer> ServersOf(System.Net.Sockets.AddressFamily family) => profile.AllResolvers
            .Where(resolver => resolver.AddressFamily == family)
            .Select(resolver => new RecordedDnsServer(resolver.ToString(), DnsServerEncryptionConfiguration.DnsOverHttpsRequired, null))
            .ToList();
        RecordedAdapterDnsConfiguration before = new(
            Guid.NewGuid(),
            "Ethernet",
            ServersOf(System.Net.Sockets.AddressFamily.InterNetwork),
            ServersOf(System.Net.Sockets.AddressFamily.InterNetworkV6),
            DnsServerSource.ManuallyConfigured,
            DnsServerSource.ManuallyConfigured);
        RecordedAdapterDnsConfiguration after = Record("Ethernet", [Router], DnsServerSource.AutomaticFromNetwork) with { AdapterId = before.AdapterId };
        KeptDnsChange keptChange = new(ObservationTime.AddHours(-1), [before.AdapterId]);
        DnsConfigurationChangeEvent ownChange = new(keptChange.MadeAtUtc, before, after, ObservationTrigger.UserRequested, DnsChangeAttribution.DnsGuardian);

        Assert.Equal(expected, DnsSettingDescriber.DescribePreviousSettings(keptChange, [ownChange], DnsProvider.BuiltIn, ObservationTime, UnitedStates));

        // The same servers without encryption required are not what the choice sets.
        RecordedAdapterDnsConfiguration withoutEncryption = before with
        {
            Ipv4Servers = before.Ipv4Servers.Select(server => server with { EncryptionConfiguration = DnsServerEncryptionConfiguration.NotConfigured }).ToList(),
        };
        Assert.EndsWith(
            ", set in Windows. Saved today at 2:00 AM",
            DnsSettingDescriber.DescribePreviousSettings(keptChange, [ownChange with { PreviousConfiguration = withoutEncryption }], DnsProvider.BuiltIn, ObservationTime, UnitedStates),
            StringComparison.Ordinal);
    }

    // ---- Parts F and H: the link to Quad9's own check page ---------------------------------

    [Theory]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverHttps, true)]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsOverTls, true)]
    [InlineData(Quad9TestOutcome.AnsweredOverDnsCrypt, true)]
    [InlineData(Quad9TestOutcome.AnsweredOverPlainDns, true)]
    [InlineData(Quad9TestOutcome.AnsweredNotRecognized, true)]
    [InlineData(Quad9TestOutcome.AnotherServiceAnswered, false)]
    [InlineData(Quad9TestOutcome.NoResult, false)]
    public void TheLinkIsShown_OnlyWhenTheAppsOwnTestSaysQuad9Answered(Quad9TestOutcome outcome, bool isShown)
    {
        Assert.Equal(isShown, Quad9CheckPage.IsLinkShown(Test(outcome)));
        Assert.False(Quad9CheckPage.IsLinkShown(null));
    }

    [Fact]
    public void TheLinkNamesTheBrowserWindowsGives_OrYourBrowserWhenNoneCouldBeRead()
    {
        Assert.Equal("https://on.quad9.net/", Quad9CheckPage.Address.AbsoluteUri);
        Assert.Equal("Opens on.quad9.net in Microsoft Edge.", Quad9CheckPage.DescribeWhereItOpens("Microsoft Edge"));
        Assert.Equal("Opens on.quad9.net in your browser.", Quad9CheckPage.DescribeWhereItOpens(null));
        Assert.Equal("Opens on.quad9.net in your browser.", Quad9CheckPage.DescribeWhereItOpens("  "));
    }

    [Fact]
    public void TheCautionIsForTheBrowser_FirefoxAndBraveHaveTheirOwn()
    {
        Assert.Equal(
            "That page shows what Google Chrome uses. A browser with its own secure DNS setting, or a VPN, can show a different answer from Windows.",
            Quad9CheckPage.DescribeCaution("Google Chrome"));
        Assert.Equal(
            "Firefox can use its own DNS service by default. If the page says No, look at DNS over HTTPS in Firefox's settings.",
            Quad9CheckPage.DescribeCaution("Firefox"));
        Assert.Equal(
            "Brave can use its own DNS service by default. If the page says No, look at DNS over HTTPS in Brave's settings.",
            Quad9CheckPage.DescribeCaution("Brave"));
        Assert.Equal(
            "That page shows what your browser uses. A browser with its own secure DNS setting, or a VPN, can show a different answer from Windows.",
            Quad9CheckPage.DescribeCaution(null));
    }

    private static DnsSettingInUse InUse(NetworkAdapterDnsConfiguration connection)
    {
        return DnsSettingDescriber.Describe(Observe([connection]), DnsProvider.BuiltIn);
    }

    private static NetworkAdapterDnsConfiguration CreateEthernetWithProfile(DnsProfile profile)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: "Ethernet",
            ipv4DnsServers: profile.Ipv4Resolvers.ToList(),
            ipv6DnsServers: profile.Ipv6Resolvers.ToList(),
            dnsOverHttpsServerSettings: profile.AllResolvers
                .Select(serverAddress => new DnsOverHttpsServerSetting(serverAddress, profile.DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false))
                .ToList(),
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured,
            ipv6DnsServerSource: DnsServerSource.ManuallyConfigured);
    }

    private static RecordedAdapterDnsConfiguration Record(string name, IPAddress[] ipv4Servers, DnsServerSource source)
    {
        return new RecordedAdapterDnsConfiguration(
            Guid.NewGuid(),
            name,
            ipv4Servers.Select(serverAddress => new RecordedDnsServer(serverAddress.ToString(), DnsServerEncryptionConfiguration.NotConfigured, null)).ToList(),
            [],
            source,
            DnsServerSource.AutomaticFromNetwork);
    }

    private static Quad9TestReport Test(Quad9TestOutcome outcome)
    {
        return new Quad9TestReport(outcome, Quad9ProtocolTest.DescribeOutcome(outcome, null), [Quad9ProtocolTest.CaptionUnderEveryResult]);
    }

    private static DnsObservation Observe(
        NetworkAdapterDnsConfiguration[] adapters,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null)
    {
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.WindowsNetworkStatusChanged,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            DnsOverHttpsSystemPolicy.NotConfigured)
        {
            NameResolutionRules = rules ?? [],
        };
    }

    private static HomeSummary Summarize(
        NetworkAdapterDnsConfiguration[] adapters,
        WindowsConnectivityLevel connectivityLevel = WindowsConnectivityLevel.InternetAccess,
        NameResolutionRule[]? rules = null,
        bool isOrganizationLikely = false)
    {
        DnsObservation observation = Observe(adapters, connectivityLevel, rules);
        return HomeDescriber.Describe(observation, DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn), isOrganizationLikely);
    }
}
