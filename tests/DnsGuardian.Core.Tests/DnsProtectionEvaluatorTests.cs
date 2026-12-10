using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: Secured must be earned, so an unknown or inconclusive
/// check never comes out as DNS Secured or DNS Partly Secured; the provider names the
/// result but never decides it; and there are exactly four states.
/// </summary>
public sealed class DnsProtectionEvaluatorTests
{
    private const string Quad9DnsOverHttpsTemplate = "https://dns.quad9.net/dns-query";
    private const string CloudflareDnsOverHttpsTemplate = "https://cloudflare-dns.com/dns-query";
    private const string GoogleDnsOverHttpsTemplate = "https://dns.google/dns-query";
    private const string UnrecognizedProviderDnsOverHttpsTemplate = "https://dns.unrecognized-provider.example/dns-query";

    private const string Quad9Name = "Quad9";
    private const string CloudflareName = "Cloudflare";
    private const string GoogleName = "Google Public DNS";

    private const string EthernetName = "Ethernet";
    private const string WifiName = "Wi-Fi";
    private const string VpnName = "Work VPN";
    private const string UnclassifiedAdapterName = "Unclassified";

    private static readonly IPAddress Quad9PrimaryIpv4 = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress Quad9SecondaryIpv4 = IPAddress.Parse("149.112.112.112");
    private static readonly IPAddress Quad9PrimaryIpv6 = IPAddress.Parse("2620:fe::fe");
    private static readonly IPAddress Quad9SecondaryIpv6 = IPAddress.Parse("2620:fe::9");
    private static readonly IPAddress CloudflarePrimaryIpv4 = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress CloudflareSecondaryIpv4 = IPAddress.Parse("1.0.0.1");
    private static readonly IPAddress GooglePrimaryIpv4 = IPAddress.Parse("8.8.8.8");
    private static readonly IPAddress GoogleSecondaryIpv4 = IPAddress.Parse("8.8.4.4");
    private static readonly IPAddress UnrecognizedProviderAddress = IPAddress.Parse("194.242.2.2");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");
    private static readonly IPAddress VpnDnsAddress = IPAddress.Parse("10.0.0.1");
    private static readonly IPAddress InternetProviderIpv6Address = IPAddress.Parse("2001:db8::53");

    private static readonly IPAddress[] Quad9Ipv4Servers = [Quad9PrimaryIpv4, Quad9SecondaryIpv4];
    private static readonly IPAddress[] Quad9Ipv6Servers = [Quad9PrimaryIpv6, Quad9SecondaryIpv6];
    private static readonly IPAddress[] CloudflareIpv4Servers = [CloudflarePrimaryIpv4, CloudflareSecondaryIpv4];
    private static readonly IPAddress[] GoogleIpv4Servers = [GooglePrimaryIpv4, GoogleSecondaryIpv4];

    private static readonly IPAddress[] WindowsPlaceholderIpv6Servers =
    [
        IPAddress.Parse("fec0:0:0:ffff::1"),
        IPAddress.Parse("fec0:0:0:ffff::2"),
        IPAddress.Parse("fec0:0:0:ffff::3"),
    ];

    private static readonly NetworkAdapterHardwareFacts HardwareWifi =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static readonly DateTimeOffset ObservationTime = new(2026, 3, 14, 9, 26, 53, TimeSpan.Zero);

    // ---- Connectivity decides first -------------------------------------------------

    [Theory]
    [InlineData(WindowsConnectivityLevel.None, ProtectionFindingKind.WindowsReportsNoInternet)]
    [InlineData(WindowsConnectivityLevel.LocalAccess, ProtectionFindingKind.WindowsReportsNoInternet)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess, ProtectionFindingKind.WindowsReportsLimitedInternet)]
    public void WithoutNormalInternetAccess_StateIsNoInternet_HoweverGoodTheDnsConfigurationIs(
        WindowsConnectivityLevel connectivityLevel,
        ProtectionFindingKind expectedFindingKind)
    {
        DnsObservation observation = CreateObservation(connectivityLevel, DnsOverHttpsSystemPolicy.NotConfigured, CreateFullyEncryptedEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.NoInternet, evaluation.State);
        Assert.Equal(new ProtectionFinding(expectedFindingKind), Assert.Single(evaluation.Findings));
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.LocalAccess)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess)]
    public void WithoutNormalInternetAccess_DnsIsNotJudgedAtAll(WindowsConnectivityLevel connectivityLevel)
    {
        // Everything here would raise a DNS finding with Internet access: a router as the
        // DNS server, a VPN with its own DNS, and a policy that forbids DNS over HTTPS.
        DnsObservation observation = CreateObservation(
            connectivityLevel,
            DnsOverHttpsSystemPolicy.Prohibited,
            CreateEthernet(ipv4DnsServers: [RouterAddress]),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.NoInternet, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Contains(
            onlyFinding.Kind,
            new[] { ProtectionFindingKind.WindowsReportsNoInternet, ProtectionFindingKind.WindowsReportsLimitedInternet });
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.LocalAccess)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess)]
    public void WithoutNormalInternetAccess_NoProviderIsReported(WindowsConnectivityLevel connectivityLevel)
    {
        // One recognized provider and one unrecognized server, neither of which may be named.
        DnsObservation observation = CreateObservation(
            connectivityLevel,
            DnsOverHttpsSystemPolicy.NotConfigured,
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4, RouterAddress],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4])));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: []);
    }

    // ---- Secured: every server encrypted, no fallback, whoever the provider is ------

    [Fact]
    public void Quad9_WithItsOwnDnsOverHttpsAddressAndNoFallback_IsSecuredByQuad9()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void Quad9_WithTheWindowsKnownServerListAndNoFallback_IsSecuredByQuad9()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void Cloudflare_WithEncryptionRequired_IsSecuredByCloudflare()
    {
        // The provider does not decide the state: required encryption does.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: CloudflareIpv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(CloudflareIpv4Servers, CloudflareDnsOverHttpsTemplate)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [CloudflareName], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void GooglePublicDns_WithEncryptionRequired_IsSecuredByGooglePublicDns()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: GoogleIpv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(GoogleIpv4Servers, GoogleDnsOverHttpsTemplate)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [GoogleName], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void AnUnrecognizedProvider_WithItsOwnDnsOverHttpsAddressAndNoFallback_IsSecured()
    {
        // Not being recognized only means the provider cannot be named. It is not a problem.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [UnrecognizedProviderAddress],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([UnrecognizedProviderAddress], UnrecognizedProviderDnsOverHttpsTemplate)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: [UnrecognizedProviderAddress]);
    }

    [Fact]
    public void Quad9OverIpv4AndIpv6_WithEveryServerEncryptedAndNoFallback_IsSecured()
    {
        IPAddress[] allQuad9Servers = [.. Quad9Ipv4Servers, .. Quad9Ipv6Servers];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(allQuad9Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void TwoProvidersOnOneConnection_EachWithEncryptionRequired_AreSecured_AndBothAreNamed()
    {
        List<DnsOverHttpsServerSetting> settings =
        [
            .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4]),
            .. CreateExplicitTemplateSettings([CloudflarePrimaryIpv4], CloudflareDnsOverHttpsTemplate),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4, CloudflarePrimaryIpv4], dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name, CloudflareName], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void SeveralFullyEncryptedConnections_AreSecuredTogether_AndEveryProviderIsNamed()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(
                isOperational: true,
                HardwareWifi,
                displayName: WifiName,
                ipv4DnsServers: CloudflareIpv4Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(CloudflareIpv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name, CloudflareName], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void ManuallyConfiguredEncryptedServers_AreSecuredJustAsNetworkProvidedOnesAre()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.ManuallyConfigured,
                ipv6DnsServerSource: DnsServerSource.ManuallyConfigured));

        AssertSecured(Evaluate(observation));
    }

    // ---- Partly Secured: encrypted everywhere, but fallback allowed somewhere -------

    [Fact]
    public void FallbackAllowedOnOneServerAmongFullyEncryptedOnes_IsPartlySecured()
    {
        List<DnsOverHttpsServerSetting> settings =
        [
            .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4]),
            .. CreateExplicitTemplateSettings([Quad9SecondaryIpv4], allowsFallbackToPlaintext: true),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers, dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9SecondaryIpv4),
            Assert.Single(evaluation.Findings));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FallbackAllowedOnEveryServer_IsPartlySecured_WithOneFindingPerServer(bool usesWindowsKnownServerTemplate)
    {
        List<DnsOverHttpsServerSetting> settings = usesWindowsKnownServerTemplate
            ? CreateKnownServerSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)
            : CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true);

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers, dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv4),
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9SecondaryIpv4));
    }

    [Fact]
    public void WhenPartlySecured_TheProviderIsStillNamed()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void AnUnrecognizedProviderWithFallbackAllowed_IsPartlySecured_NotWorse()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [UnrecognizedProviderAddress],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(
                    [UnrecognizedProviderAddress],
                    UnrecognizedProviderDnsOverHttpsTemplate,
                    allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: [UnrecognizedProviderAddress]);
    }

    [Fact]
    public void FallbackOnOneServerAndNoEncryptionOnAnother_IsNotSecured_AndBothFindingsAreListed()
    {
        // The worse finding decides the state. The fallback finding is still reported.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv4),
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9SecondaryIpv4));
    }

    [Fact]
    public void FallbackOnOneConnectionAndNoEncryptionOnAnother_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], allowsFallbackToPlaintext: true)),
            TestAdapters.Create(isOperational: true, HardwareWifi, displayName: WifiName, ipv4DnsServers: [RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv4),
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, WifiName, RouterAddress));
    }

    // ---- Not Secured: any server without encryption ---------------------------------

    [Fact]
    public void RouterAsDnsServer_WithNoEncryption_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, RouterAddress),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void ARecognizedProviderWithoutAnyEncryptionSetting_IsNotSecured()
    {
        // A well-known provider's address earns nothing by itself.
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void EncryptionSettingForADifferentServer_DoesNotCoverTheServerInUse()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings: CreateKnownServerSettings([Quad9SecondaryIpv4])));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void OneUnencryptedServerAmongEncryptedOnes_IsEnoughToBeNotSecured()
    {
        // Windows may send a lookup to any server on the list.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4, Quad9SecondaryIpv4, RouterAddress],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, RouterAddress),
            Assert.Single(evaluation.Findings));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EncryptionSettingWithNeitherAnAddressNorTheKnownServerList_IsNotSecured(string? dnsOverHttpsTemplate)
    {
        // Such a setting encrypts nothing, even though it forbids fallback.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, dnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
                ]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void EncryptionSettingWithNoAddressThatAlsoAllowsFallback_IsNotSecured_NotPartlySecured()
    {
        // The more serious problem (nothing is encrypted) must not be hidden behind the
        // milder one (fallback allowed).
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, DnsOverHttpsTemplate: null, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true),
                ]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(ProtectionFindingKind.EncryptionNotConfigured, Assert.Single(evaluation.Findings).Kind);
    }

    [Fact]
    public void EveryProblemServer_GetsItsOwnFinding()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [RouterAddress, Quad9PrimaryIpv4]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, RouterAddress),
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4));
    }

    [Fact]
    public void OneUnencryptedConnection_IsEnoughEvenWhenAnotherConnectionIsFullyEncrypted()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: true, HardwareWifi, displayName: WifiName, ipv4DnsServers: [RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, WifiName, RouterAddress),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void TwoSettingsForOneServer_MustBothForbidFallback()
    {
        // It is not known which of the two Windows would apply, so the weaker one counts.
        List<DnsOverHttpsServerSetting> settings = CreateExplicitTemplateSettings(Quad9Ipv4Servers);
        settings.Add(new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, Quad9DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true));

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers, dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv4),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void TwoSettingsForOneServer_OneOfWhichEncryptsNothing_IsNotSecured()
    {
        List<DnsOverHttpsServerSetting> settings = CreateExplicitTemplateSettings([Quad9PrimaryIpv4]);
        settings.Add(new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, DnsOverHttpsTemplate: null, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false));

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4], dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4),
            Assert.Single(evaluation.Findings));
    }

    // ---- IPv4 and IPv6 are both judged ----------------------------------------------

    [Fact]
    public void EncryptedIpv4WithAnUnencryptedIpv6Server_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: [InternetProviderIpv6Address],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, InternetProviderIpv6Address),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void EncryptedIpv4WithUnencryptedQuad9Ipv6Servers_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv6),
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9SecondaryIpv6));
    }

    [Fact]
    public void EncryptedIpv4WithFallbackAllowedOnIpv6_IsPartlySecured()
    {
        List<DnsOverHttpsServerSetting> settings =
        [
            .. CreateExplicitTemplateSettings(Quad9Ipv4Servers),
            .. CreateExplicitTemplateSettings(Quad9Ipv6Servers, allowsFallbackToPlaintext: true),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers, ipv6DnsServers: Quad9Ipv6Servers, dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv6),
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9SecondaryIpv6));
    }

    [Fact]
    public void WindowsPlaceholderIpv6Addresses_AreNotJudgedAsDnsServers_AndAreNotReportedAsProviders()
    {
        // Windows lists these three addresses on an adapter that was given no IPv6 DNS
        // server. Nobody configured them, so they must not make an encrypted connection
        // look unencrypted, nor appear as an unrecognized provider.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void ARealIpv6ServerNextToPlaceholderAddresses_IsStillJudged()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: [.. WindowsPlaceholderIpv6Servers, InternetProviderIpv6Address],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, InternetProviderIpv6Address),
            Assert.Single(evaluation.Findings));
    }

    // ---- Nothing to evaluate is not Secured -----------------------------------------

    [Fact]
    public void InternetAccessWithNoAdaptersAtAll_IsNotSecured_BecauseNothingCouldBeEvaluated()
    {
        DnsObservation observation = CreateObservationWithInternet();

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.NoConnectionToEvaluate), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void InternetAccessThroughSoftwareAdaptersOnly_IsNotSecured_EvenWhenTheirDnsIsFullyEncrypted()
    {
        // Without an active hardware Wi-Fi or Ethernet connection there is nothing DNS
        // Guardian evaluates, so it has not established anything.
        DnsObservation observation = CreateObservationWithInternet(
            CreateVirtualAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.NoConnectionToEvaluate), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void ADisconnectedFullyEncryptedEthernetAdapter_DoesNotCountAsAConnection()
    {
        DnsObservation observation = CreateObservationWithInternet(
            TestAdapters.Create(
                isOperational: false,
                TestAdapters.HardwareEthernet,
                displayName: EthernetName,
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(ProtectionFindingKind.NoConnectionToEvaluate, Assert.Single(evaluation.Findings).Kind);
    }

    [Fact]
    public void ConnectionWithNoDnsServers_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.NoDnsServersFound, EthernetName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void ConnectionWithOnlyPlaceholderAddresses_IsNotSecured_BecauseItHasNoRealDnsServer()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv6DnsServers: WindowsPlaceholderIpv6Servers));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.NoDnsServersFound, EthernetName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void AConnectionWithNoDnsServers_IsNotSecured_EvenWhenAnotherConnectionIsFullyEncrypted()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: true, HardwareWifi, displayName: WifiName));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.NoDnsServersFound, WifiName), Assert.Single(evaluation.Findings));
    }

    // ---- Settings Windows could not report ------------------------------------------

    [Fact]
    public void Ipv4ServersWhoseSettingsCouldNotBeRead_AreUnreadable_NotSecured()
    {
        // The servers look fully encrypted, but Windows could not report where they come
        // from, so what was read cannot be trusted as the whole picture.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, EthernetName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void Ipv6ServersWhoseSettingsCouldNotBeRead_AreUnreadable_EvenWhenIpv4IsFullyEncrypted()
    {
        IPAddress[] allQuad9Servers = [.. Quad9Ipv4Servers, .. Quad9Ipv6Servers];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(allQuad9Servers),
                ipv6DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, EthernetName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void UnreadableServers_AreReportedAsUnreadable_NotAsUnencrypted()
    {
        // When the settings could not be read the encryption settings are unknown, not
        // absent. Reporting "no encryption" would be a guess.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [RouterAddress], ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(ProtectionFindingKind.DnsSettingsUnreadable, Assert.Single(evaluation.Findings).Kind);
    }

    [Fact]
    public void UnreadableServersWithFallbackAllowed_AreNotSecured_NotPartlySecured()
    {
        // Partly Secured must be earned too: an unreadable connection cannot be shown as
        // "encrypted, with fallback".
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true),
                ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, EthernetName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void UnreadableIpv6SettingsWithNoIpv6Servers_DoNotSpoilAFullyEncryptedIpv4Configuration()
    {
        // An address family with no servers has nothing to judge.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv6DnsServerSource: DnsServerSource.Unknown));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void UnreadableIpv4SettingsWithNoIpv4Servers_DoNotSpoilAFullyEncryptedIpv6Configuration()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv6Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void UnreadableIpv6Settings_WithOnlyWindowsPlaceholderAddresses_DoNotPreventSecured()
    {
        // Placeholder addresses are not configured servers, so there is nothing unread.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv6DnsServerSource: DnsServerSource.Unknown));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void BothAddressFamiliesUnreadableWithNoServers_AreUnreadable_NotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServerSource: DnsServerSource.Unknown,
                ipv6DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, EthernetName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void BothAddressFamiliesUnreadableWithEncryptedLookingServers_AreUnreadable_NotSecured()
    {
        IPAddress[] allQuad9Servers = [.. Quad9Ipv4Servers, .. Quad9Ipv6Servers];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(allQuad9Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown,
                ipv6DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(ProtectionFindingKind.DnsSettingsUnreadable, Assert.Single(evaluation.Findings).Kind);
    }

    // ---- VPN and virtual adapters with their own DNS --------------------------------

    [Fact]
    public void VirtualAdapterWithUnencryptedDns_DoesNotLowerTheState_AndIsReportedApart()
    {
        // Owner's decision of 2026-12-09: the state is that of the person's own connections.
        // What is found about the VPN is reported for its card and lowers nothing.
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void TunnelAdapterWithUnencryptedDns_DoesNotLowerTheState_AndIsReportedApart()
    {
        NetworkAdapterHardwareFacts tunnel =
            new(AdapterInterfaceKind.Tunnel, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: true, tunnel, displayName: VpnName, ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterUsingARecognizedProviderWithoutEncryption_IsReportedApartAsUnencrypted()
    {
        // A well-known provider's address is not enough to call the adapter's DNS encrypted.
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: Quad9Ipv4Servers));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterWhoseOnlyProblemIsFallback_IsReportedApartAsFallback()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterWithFallbackOnOneServerAndNoEncryptionOnAnother_IsReportedApartAsUnencrypted()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterWhoseSettingsCouldNotBeRead_IsReportedAsUnreadable_NotAsUnencrypted()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress], ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, VpnName), Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterWhoseSettingsCouldNotBeRead_IsReportedAsUnreadable_EvenWhenItsServersLookFullyEncrypted()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
        Assert.Empty(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, VpnName), Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterWithSeveralUnencryptedServers_RaisesOneFindingForTheAdapter()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress, RouterAddress, CloudflarePrimaryIpv4]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterFinding_IsKeptApartFromTheConnectionFindings()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [RouterAddress]),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, RouterAddress));
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, VpnName),
            Assert.Single(evaluation.VpnOrVirtualAdapterFindings));
    }

    [Fact]
    public void VirtualAdapterWhoseDnsIsFullyEncryptedWithNoFallback_RaisesNothing()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(
                ipv4DnsServers: CloudflareIpv4Servers,
                ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(CloudflareIpv4Servers)));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VirtualAdapterWithOnlyPlaceholderAddresses_DoesNotAffectTheResult()
    {
        // Hyper-V and WSL adapters commonly show nothing but the Windows placeholders.
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv6DnsServers: WindowsPlaceholderIpv6Servers));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VirtualAdapterWithNoDnsServers_DoesNotAffectTheResult()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateFullyEncryptedEthernet(), CreateVirtualAdapter());

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VirtualAdapterThatIsNotOperational_DoesNotAffectTheResult()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: VpnName, ipv4DnsServers: [VpnDnsAddress]));

        AssertSecured(Evaluate(observation));
    }

    // ---- Other adapters DNS Guardian does not manage --------------------------------

    [Fact]
    public void AdapterWindowsCouldNotClassify_WithUnencryptedDns_IsNotSecured()
    {
        // An unknown adapter is an unknown: its DNS may be answering lookups.
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateUnclassifiedAdapter(ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.OtherConnectionUsesUnencryptedDns, UnclassifiedAdapterName),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void AdapterWindowsCouldNotClassify_WhoseOnlyProblemIsFallback_IsPartlySecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateUnclassifiedAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsPartlySecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback, UnclassifiedAdapterName),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void AdapterWindowsCouldNotClassify_WhoseSettingsCouldNotBeRead_IsReportedAsUnreadable()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateUnclassifiedAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, UnclassifiedAdapterName),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void AdapterWindowsCouldNotClassify_WhoseDnsIsFullyEncryptedWithNoFallback_RaisesNothing()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateUnclassifiedAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void AdapterWindowsCouldNotClassify_ThatIsNotOperational_DoesNotAffectTheResult()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: false, hardwareFacts: null, displayName: UnclassifiedAdapterName, ipv4DnsServers: [VpnDnsAddress]));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void AdapterWindowsCouldNotClassify_WithOnlyPlaceholderAddresses_DoesNotAffectTheResult()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateUnclassifiedAdapter(ipv6DnsServers: WindowsPlaceholderIpv6Servers));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void TetheredMobileBroadbandWithUnencryptedCarrierDns_IsNotSecured_EvenWhenEthernetIsFullyEncrypted()
    {
        NetworkAdapterHardwareFacts mobileBroadband =
            new(AdapterInterfaceKind.MobileBroadband, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: true, mobileBroadband, displayName: "Cellular", ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            new ProtectionFinding(ProtectionFindingKind.OtherConnectionUsesUnencryptedDns, "Cellular"),
            Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void LoopbackAdapterWithDnsServers_DoesNotAffectTheResult()
    {
        NetworkAdapterHardwareFacts loopback =
            new(AdapterInterfaceKind.Loopback, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            TestAdapters.Create(isOperational: true, loopback, ipv4DnsServers: [RouterAddress]));

        AssertSecured(Evaluate(observation));
    }

    // ---- Computer-wide Windows policy -----------------------------------------------

    [Fact]
    public void WindowsPolicyForbiddingDnsOverHttps_IsNotSecured_EvenWhenEverythingElseIsFullyEncrypted()
    {
        // With this policy set the per-connection encryption settings have no effect.
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            DnsOverHttpsSystemPolicy.Prohibited,
            CreateFullyEncryptedEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void WindowsPolicyForbiddingDnsOverHttps_IsNotSecured_NotPartlySecured_WhenFallbackIsAlsoAllowed()
    {
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            DnsOverHttpsSystemPolicy.Prohibited,
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(
            evaluation,
            new ProtectionFinding(ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps),
            new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv4));
    }

    [Fact]
    public void WindowsPolicyValueThatIsNotUnderstood_IsNotSecured_EvenWhenEverythingElseIsFullyEncrypted()
    {
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            DnsOverHttpsSystemPolicy.NotUnderstood,
            CreateFullyEncryptedEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.SystemPolicyNotUnderstood), Assert.Single(evaluation.Findings));
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.NotConfigured)]
    [InlineData(DnsOverHttpsSystemPolicy.Allowed)]
    [InlineData(DnsOverHttpsSystemPolicy.Required)]
    public void WindowsPolicyThatLeavesDnsOverHttpsAvailable_RaisesNoFindingByItself(DnsOverHttpsSystemPolicy systemPolicy)
    {
        DnsObservation observation = CreateObservation(WindowsConnectivityLevel.InternetAccess, systemPolicy, CreateFullyEncryptedEthernet());

        AssertSecured(Evaluate(observation));
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.NotConfigured)]
    [InlineData(DnsOverHttpsSystemPolicy.Allowed)]
    [InlineData(DnsOverHttpsSystemPolicy.Required)]
    public void WindowsPolicyThatLeavesDnsOverHttpsAvailable_DoesNotMakeAnUnencryptedConnectionSecured(DnsOverHttpsSystemPolicy systemPolicy)
    {
        // In particular a "Required" policy is not taken as proof that this connection's
        // servers are encrypted: the connection's own settings are still judged.
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            systemPolicy,
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(2, evaluation.Findings.Count);
        Assert.All(evaluation.Findings, finding => Assert.Equal(ProtectionFindingKind.EncryptionNotConfigured, finding.Kind));
    }

    [Fact]
    public void EveryDefinedWindowsPolicyValue_IsEitherKnownToLeaveEncryptionAvailableOrRaisesAFinding()
    {
        // Guards against a value being added to the enum later and silently treated as harmless.
        DnsOverHttpsSystemPolicy[] valuesKnownToLeaveEncryptionAvailable =
        [
            DnsOverHttpsSystemPolicy.NotConfigured,
            DnsOverHttpsSystemPolicy.Allowed,
            DnsOverHttpsSystemPolicy.Required,
        ];

        foreach (DnsOverHttpsSystemPolicy systemPolicy in Enum.GetValues<DnsOverHttpsSystemPolicy>())
        {
            DnsObservation observation = CreateObservation(WindowsConnectivityLevel.InternetAccess, systemPolicy, CreateFullyEncryptedEthernet());

            DnsProtectionState expectedState = valuesKnownToLeaveEncryptionAvailable.Contains(systemPolicy)
                ? DnsProtectionState.DnsSecured
                : DnsProtectionState.DnsNotSecured;

            Assert.Equal(expectedState, Evaluate(observation).State);
        }
    }

    // ---- Naming the provider --------------------------------------------------------

    [Fact]
    public void ProviderNames_AreListedOnce_InTheOrderTheyAreMet()
    {
        // Cloudflare first, then Quad9 twice, then Cloudflare again over IPv6.
        IPAddress cloudflarePrimaryIpv6 = IPAddress.Parse("2606:4700:4700::1111");
        IPAddress[] ipv4DnsServers = [CloudflarePrimaryIpv4, Quad9PrimaryIpv4, Quad9SecondaryIpv4];
        IPAddress[] ipv6DnsServers = [cloudflarePrimaryIpv6];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: ipv4DnsServers,
                ipv6DnsServers: ipv6DnsServers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings([.. ipv4DnsServers, .. ipv6DnsServers])));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [CloudflareName, Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void UnrecognizedServerAddresses_AreListedOnce_EvenWhenSeveralConnectionsUseThem()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [RouterAddress, UnrecognizedProviderAddress]),
            TestAdapters.Create(isOperational: true, HardwareWifi, displayName: WifiName, ipv4DnsServers: [RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertProvidersReported(
            evaluation,
            expectedProviderNames: [],
            expectedUnrecognizedServerAddresses: [RouterAddress, UnrecognizedProviderAddress]);
    }

    [Fact]
    public void RecognizedAndUnrecognizedServersTogether_AreReportedSeparately()
    {
        List<DnsOverHttpsServerSetting> settings =
        [
            .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4]),
            .. CreateExplicitTemplateSettings([UnrecognizedProviderAddress], UnrecognizedProviderDnsOverHttpsTemplate),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4, UnrecognizedProviderAddress], dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: [UnrecognizedProviderAddress]);
    }

    [Fact]
    public void AProviderIsNamed_EvenWhenItsServersAreNotEncrypted()
    {
        // Naming says who answers lookups. Whether they are encrypted is the state's job.
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void TheProvidersDnsOverHttpsAddress_IsRecognizedWhateverItsLetterCase()
    {
        // Host names are not case-sensitive, and Windows stores the address as it was typed.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], "HTTPS://DNS.QUAD9.NET/dns-query")));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [Quad9Name], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void AProvidersAddressReachedThroughAnotherDnsOverHttpsAddress_IsSecured_ButNotNamedAsThatProvider()
    {
        // The server address is Quad9's, but lookups are sent to whoever runs the other
        // DNS-over-HTTPS address. They are still encrypted, so the state is Secured; the
        // app must not say "by Quad9".
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], UnrecognizedProviderDnsOverHttpsTemplate)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: [Quad9PrimaryIpv4]);
    }

    [Fact]
    public void AProvidersAddressReachedThroughAnotherRecognizedProvidersDnsOverHttpsAddress_IsNotNamedAsEither()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], CloudflareDnsOverHttpsTemplate)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: [Quad9PrimaryIpv4]);
    }

    [Fact]
    public void KnownServerSettingThatAlsoCarriesAnotherAddress_IsSecured_ButNotNamedAsTheProvider()
    {
        // Whenever Windows reports a DNS-over-HTTPS address, it must be the provider's own
        // for the provider to be named.
        List<DnsOverHttpsServerSetting> settings =
        [
            new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, "https://elsewhere.example/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4], dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: [Quad9PrimaryIpv4]);
    }

    [Fact]
    public void TwoSettingsForOneServer_OneWithAnotherDnsOverHttpsAddress_IsNotNamedAsTheProvider()
    {
        List<DnsOverHttpsServerSetting> settings =
        [
            .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4]),
            .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4], UnrecognizedProviderDnsOverHttpsTemplate),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4], dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertProvidersReported(evaluation, expectedProviderNames: [], expectedUnrecognizedServerAddresses: [Quad9PrimaryIpv4]);
    }

    [Fact]
    public void Providers_OfAVpnAdapter_AreKeptApart_SoThatTheStateLineNamesWhoAnswersOnTheOwnConnections()
    {
        // The VPN uses Cloudflare and an unrecognized server, both fully encrypted.
        IPAddress[] vpnDnsServers = [CloudflarePrimaryIpv4, UnrecognizedProviderAddress];
        List<DnsOverHttpsServerSetting> vpnSettings =
        [
            .. CreateExplicitTemplateSettings([CloudflarePrimaryIpv4], CloudflareDnsOverHttpsTemplate),
            .. CreateExplicitTemplateSettings([UnrecognizedProviderAddress], UnrecognizedProviderDnsOverHttpsTemplate),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: vpnDnsServers, dnsOverHttpsServerSettings: vpnSettings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertSecured(evaluation);
        AssertProvidersReported(
            evaluation,
            expectedProviderNames: [Quad9Name],
            expectedUnrecognizedServerAddresses: []);
        Assert.Equal([CloudflareName], evaluation.VpnOrVirtualAdapterProviderNames);
        Assert.Equal("DNS Guardian: DNS Secured by Quad9", DnsProtectionDescriber.DescribeForTooltip(evaluation));
    }

    [Fact]
    public void Providers_IncludeThoseOfAnAdapterWindowsCouldNotClassify()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateUnclassifiedAdapter(ipv4DnsServers: [CloudflarePrimaryIpv4, RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        AssertProvidersReported(
            evaluation,
            expectedProviderNames: [Quad9Name, CloudflareName],
            expectedUnrecognizedServerAddresses: [RouterAddress]);
    }

    [Fact]
    public void KnownServerListSetting_ForAServerNoProviderIsRecognizedFor_IsNotSecured()
    {
        // DNS Guardian does not read Windows' known-server list, so for a server it does
        // not recognize it cannot tell whether Windows has an entry to encrypt with.
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(
            ipv4DnsServers: [RouterAddress],
            dnsOverHttpsServerSettings: CreateKnownServerSettings([RouterAddress])));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(evaluation, new ProtectionFinding(ProtectionFindingKind.EncryptionCouldNotBeConfirmed, EthernetName, RouterAddress));
    }

    [Theory]
    [InlineData("http://dns.quad9.net/dns-query")]
    [InlineData("not an address")]
    [InlineData("dns.quad9.net/dns-query")]
    public void DnsOverHttpsAddressThatIsNotAnHttpsAddress_IsNotSecured(string dnsOverHttpsTemplate)
    {
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(
            ipv4DnsServers: [Quad9PrimaryIpv4],
            dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], dnsOverHttpsTemplate)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        AssertFindings(evaluation, new ProtectionFinding(ProtectionFindingKind.EncryptionCouldNotBeConfirmed, EthernetName, Quad9PrimaryIpv4));
    }

    [Fact]
    public void OnlyTheSuppliedProviders_AreNamed()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateFullyEncryptedEthernet());

        DnsProtectionEvaluation evaluationWithNoProviders = DnsProtectionEvaluator.Evaluate(observation, []);
        DnsProtectionEvaluation evaluationWithARenamedProvider = DnsProtectionEvaluator.Evaluate(
            observation,
            [DnsProvider.Quad9 with { ProviderName = "Renamed provider" }]);

        AssertSecured(evaluationWithNoProviders);
        AssertProvidersReported(evaluationWithNoProviders, expectedProviderNames: [], expectedUnrecognizedServerAddresses: Quad9Ipv4Servers);
        AssertProvidersReported(evaluationWithARenamedProvider, expectedProviderNames: ["Renamed provider"], expectedUnrecognizedServerAddresses: []);
    }

    [Fact]
    public void TheBuiltInProviders_AreTheWellKnownPublicServices_EachWithItsOwnAddressesAndHostNames()
    {
        Assert.Equal(
            new[]
            {
                Quad9Name, CloudflareName, GoogleName, "Quad9 (no malware blocking)", "AdGuard",
                "Quad9 (with ECS)", "Quad9 (no malware blocking, with ECS)",
                "Cloudflare (malware blocking)", "Cloudflare (malware and adult content blocking)",
                "AdGuard (family protection)", "AdGuard (no filtering)",
            },
            DnsProvider.BuiltIn.Select(provider => provider.ProviderName));
        Assert.Same(DnsProvider.Quad9, DnsProvider.BuiltIn[0]);

        // An address or a host name on two entries would name the wrong provider.
        List<System.Net.IPAddress> allAddresses = DnsProvider.BuiltIn.SelectMany(provider => provider.ServerAddresses).ToList();
        List<string> allHostNames = DnsProvider.BuiltIn.SelectMany(provider => provider.EncryptedDnsHostNames).ToList();
        Assert.Equal(allAddresses.Count, allAddresses.Distinct().Count());
        Assert.Equal(allHostNames.Count, allHostNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(DnsProvider.BuiltIn, provider => Assert.NotEmpty(provider.EncryptedDnsHostNames));

        // Every provider's own DNS-over-HTTPS address is at one of its host names.
        Assert.All(DnsProvider.BuiltIn, provider => Assert.Contains(new Uri(provider.DnsOverHttpsTemplate).Host, provider.EncryptedDnsHostNames));
    }

    [Theory]
    [InlineData("dns.quad9.net", "Quad9")]
    [InlineData("DNS.QUAD9.NET.", "Quad9")]
    [InlineData("dns10.quad9.net", "Quad9 (no malware blocking)")]
    [InlineData("one.one.one.one", "Cloudflare")]
    [InlineData("dns.google", "Google Public DNS")]
    [InlineData("family.adguard-dns.com", "AdGuard (family protection)")]
    [InlineData("quad9.net", null)]
    [InlineData("dns.quad9.net.example.org", null)]
    public void AProviderIsFoundByAHostNameOnItsList_AndByNoOther(string hostName, string? expectedProviderName)
    {
        Assert.Equal(expectedProviderName, DnsProvider.FindByEncryptedDnsHostName(hostName, DnsProvider.BuiltIn)?.ProviderName);
    }

    // ---- Invariants -----------------------------------------------------------------

    [Fact]
    public void FindingsAreEmpty_ExactlyWhenTheStateIsSecured()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsProtectionEvaluation evaluation = Evaluate(observation);

            bool isSecured = evaluation.State == DnsProtectionState.DnsSecured;
            bool hasNoFindings = evaluation.Findings.Count == 0;

            Assert.True(
                isSecured == hasNoFindings,
                $"'{description}': state {evaluation.State} with {evaluation.Findings.Count} finding(s).");
        }
    }

    [Fact]
    public void WhenThereAreFindings_TheStateIsTheLowestThatAnyFindingAllows()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsProtectionEvaluation evaluation = Evaluate(observation);
            if (evaluation.Findings.Count == 0)
            {
                continue;
            }

            DnsProtectionState lowestStateAnyFindingAllows = evaluation.Findings.Min(finding => finding.BestPossibleState);

            Assert.True(
                evaluation.State == lowestStateAnyFindingAllows,
                $"'{description}': state {evaluation.State}, but the findings allow at best {lowestStateAnyFindingAllows}.");
        }
    }

    [Fact]
    public void AFindingThatAllowsOnlyNotSecured_NeverComesOutAsPartlySecuredOrSecured()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsProtectionEvaluation evaluation = Evaluate(observation);

            bool hasFindingThatAllowsOnlyNotSecured =
                evaluation.Findings.Any(finding => finding.BestPossibleState == DnsProtectionState.DnsNotSecured);
            if (!hasFindingThatAllowsOnlyNotSecured)
            {
                continue;
            }

            Assert.True(
                evaluation.State == DnsProtectionState.DnsNotSecured,
                $"'{description}': state {evaluation.State} despite a finding that allows only Not Secured.");
        }
    }

    [Fact]
    public void TheVariedObservations_ReachEveryStateThatInternetAccessAllows()
    {
        // Keeps the invariant tests above honest: they would pass trivially over a set
        // that never reached one of the states.
        HashSet<DnsProtectionState> statesReached = CreateVariedObservations().Values
            .Select(observation => Evaluate(observation).State)
            .ToHashSet();

        Assert.Equal(
            new HashSet<DnsProtectionState> { DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsPartlySecured, DnsProtectionState.DnsSecured },
            statesReached);
    }

    [Fact]
    public void NothingButNoInternetIsReported_WithoutNormalInternetAccess()
    {
        WindowsConnectivityLevel[] levelsWithoutNormalInternetAccess =
            Enum.GetValues<WindowsConnectivityLevel>()
                .Where(connectivityLevel => connectivityLevel != WindowsConnectivityLevel.InternetAccess)
                .ToArray();

        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            foreach (WindowsConnectivityLevel connectivityLevel in levelsWithoutNormalInternetAccess)
            {
                DnsObservation observationWithoutInternet = observation with
                {
                    WindowsConnectivityState = new WindowsConnectivityState(connectivityLevel, ObservationTime),
                };

                DnsProtectionEvaluation evaluation = Evaluate(observationWithoutInternet);

                Assert.True(
                    evaluation.State == DnsProtectionState.NoInternet,
                    $"'{description}' at {connectivityLevel}: state {evaluation.State}.");
            }
        }
    }

    [Fact]
    public void ThereAreFourStatesInOrderOfProtection_AndTwoThatJudgeNothing()
    {
        Assert.Equal(
            new[]
            {
                DnsProtectionState.NoInternet,
                DnsProtectionState.DnsNotSecured,
                DnsProtectionState.DnsPartlySecured,
                DnsProtectionState.DnsSecured,
                DnsProtectionState.DnsViaVpn,
                DnsProtectionState.DnsViaRule,
            },
            Enum.GetValues<DnsProtectionState>());
    }

    [Fact]
    public void NoFindingAllowsSecured_AndOnlyTheTwoFallbackFindingsAllowPartlySecured()
    {
        // Guards against a finding kind being added later that quietly allows a better
        // state than "could not be established" deserves.
        Dictionary<ProtectionFindingKind, DnsProtectionState> expectedBestPossibleStates = new()
        {
            [ProtectionFindingKind.WindowsReportsNoInternet] = DnsProtectionState.NoInternet,
            [ProtectionFindingKind.WindowsReportsLimitedInternet] = DnsProtectionState.NoInternet,
            [ProtectionFindingKind.PlaintextFallbackAllowed] = DnsProtectionState.DnsPartlySecured,
            [ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback] = DnsProtectionState.DnsPartlySecured,
        };

        foreach (ProtectionFindingKind findingKind in Enum.GetValues<ProtectionFindingKind>())
        {
            DnsProtectionState expectedBestPossibleState =
                expectedBestPossibleStates.GetValueOrDefault(findingKind, DnsProtectionState.DnsNotSecured);

            Assert.Equal(expectedBestPossibleState, new ProtectionFinding(findingKind).BestPossibleState);
        }
    }

    // ---- What the evaluation carries ------------------------------------------------

    [Theory]
    [InlineData(WindowsConnectivityLevel.InternetAccess)]
    [InlineData(WindowsConnectivityLevel.None)]
    public void Evaluation_CarriesTheTimeOfTheObservation(WindowsConnectivityLevel connectivityLevel)
    {
        DnsObservation observation = CreateObservation(connectivityLevel, DnsOverHttpsSystemPolicy.NotConfigured, CreateFullyEncryptedEthernet());

        Assert.Equal(ObservationTime, Evaluate(observation).EvaluatedAtUtc);
    }

    [Fact]
    public void MissingArguments_AreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => DnsProtectionEvaluator.Evaluate(null!, DnsProvider.BuiltIn));
        Assert.Throws<ArgumentNullException>(() => DnsProtectionEvaluator.Evaluate(CreateObservationWithInternet(), null!));
    }

    // ---- Helpers --------------------------------------------------------------------

    private static DnsProtectionEvaluation Evaluate(DnsObservation observation)
    {
        return DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
    }

    private static void AssertSecured(DnsProtectionEvaluation evaluation)
    {
        // Findings are checked first so that a failure shows which finding was raised.
        Assert.Empty(evaluation.Findings);
        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
    }

    private static void AssertFindings(DnsProtectionEvaluation evaluation, params ProtectionFinding[] expectedFindings)
    {
        Assert.Equal(expectedFindings.AsEnumerable(), evaluation.Findings);
    }

    private static void AssertProvidersReported(
        DnsProtectionEvaluation evaluation,
        string[] expectedProviderNames,
        IPAddress[] expectedUnrecognizedServerAddresses)
    {
        Assert.Equal(expectedProviderNames.AsEnumerable(), evaluation.ProviderNames);
        Assert.Equal(expectedUnrecognizedServerAddresses.AsEnumerable(), evaluation.UnrecognizedServerAddresses);
    }

    private static DnsObservation CreateObservationWithInternet(params NetworkAdapterDnsConfiguration[] adapters)
    {
        return CreateObservation(WindowsConnectivityLevel.InternetAccess, DnsOverHttpsSystemPolicy.NotConfigured, adapters);
    }

    private static DnsObservation CreateObservation(
        WindowsConnectivityLevel connectivityLevel,
        DnsOverHttpsSystemPolicy systemPolicy,
        params NetworkAdapterDnsConfiguration[] adapters)
    {
        // Adapters are assessed by the real adapter policy, so these tests cannot drift
        // from what production code considers a connection or a virtual adapter.
        return new DnsObservation(
            ObservationTime,
            ObservationTrigger.UserRequested,
            new WindowsConnectivityState(connectivityLevel, ObservationTime),
            adapters.Select(adapter => new ObservedNetworkAdapter(adapter, AdapterPolicy.Assess(adapter))).ToList(),
            systemPolicy);
    }

    /// <summary>An active hardware Ethernet connection using Quad9 with encryption required for every server.</summary>
    private static NetworkAdapterDnsConfiguration CreateFullyEncryptedEthernet()
    {
        return CreateEthernet(
            ipv4DnsServers: Quad9Ipv4Servers,
            dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers));
    }

    private static NetworkAdapterDnsConfiguration CreateEthernet(
        IReadOnlyList<IPAddress>? ipv4DnsServers = null,
        IReadOnlyList<IPAddress>? ipv6DnsServers = null,
        IReadOnlyList<DnsOverHttpsServerSetting>? dnsOverHttpsServerSettings = null,
        DnsServerSource ipv4DnsServerSource = DnsServerSource.AutomaticFromNetwork,
        DnsServerSource ipv6DnsServerSource = DnsServerSource.AutomaticFromNetwork)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: EthernetName,
            ipv4DnsServers: ipv4DnsServers,
            ipv6DnsServers: ipv6DnsServers,
            dnsOverHttpsServerSettings: dnsOverHttpsServerSettings,
            ipv4DnsServerSource: ipv4DnsServerSource,
            ipv6DnsServerSource: ipv6DnsServerSource);
    }

    /// <summary>An active software adapter, as a VPN client, Hyper-V, or WSL creates.</summary>
    private static NetworkAdapterDnsConfiguration CreateVirtualAdapter(
        IReadOnlyList<IPAddress>? ipv4DnsServers = null,
        IReadOnlyList<IPAddress>? ipv6DnsServers = null,
        IReadOnlyList<DnsOverHttpsServerSetting>? dnsOverHttpsServerSettings = null,
        DnsServerSource ipv4DnsServerSource = DnsServerSource.AutomaticFromNetwork)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: VpnName,
            ipv4DnsServers: ipv4DnsServers,
            ipv6DnsServers: ipv6DnsServers,
            dnsOverHttpsServerSettings: dnsOverHttpsServerSettings,
            ipv4DnsServerSource: ipv4DnsServerSource);
    }

    /// <summary>An active adapter Windows reported no hardware facts for, so it could not be classified.</summary>
    private static NetworkAdapterDnsConfiguration CreateUnclassifiedAdapter(
        IReadOnlyList<IPAddress>? ipv4DnsServers = null,
        IReadOnlyList<IPAddress>? ipv6DnsServers = null,
        IReadOnlyList<DnsOverHttpsServerSetting>? dnsOverHttpsServerSettings = null,
        DnsServerSource ipv4DnsServerSource = DnsServerSource.AutomaticFromNetwork)
    {
        return TestAdapters.Create(
            isOperational: true,
            hardwareFacts: null,
            displayName: UnclassifiedAdapterName,
            ipv4DnsServers: ipv4DnsServers,
            ipv6DnsServers: ipv6DnsServers,
            dnsOverHttpsServerSettings: dnsOverHttpsServerSettings,
            ipv4DnsServerSource: ipv4DnsServerSource);
    }

    /// <summary>
    /// DNS-over-HTTPS settings that name one DNS-over-HTTPS address for each server:
    /// Quad9's unless another is given.
    /// </summary>
    private static List<DnsOverHttpsServerSetting> CreateExplicitTemplateSettings(
        IReadOnlyList<IPAddress> serverAddresses,
        string dnsOverHttpsTemplate = Quad9DnsOverHttpsTemplate,
        bool allowsFallbackToPlaintext = false)
    {
        return serverAddresses
            .Select(serverAddress => new DnsOverHttpsServerSetting(
                serverAddress,
                dnsOverHttpsTemplate,
                UsesWindowsKnownServerTemplate: false,
                allowsFallbackToPlaintext))
            .ToList();
    }

    /// <summary>DNS-over-HTTPS settings that tell Windows to use its own known-server list for each server.</summary>
    private static List<DnsOverHttpsServerSetting> CreateKnownServerSettings(
        IReadOnlyList<IPAddress> serverAddresses,
        bool allowsFallbackToPlaintext = false)
    {
        return serverAddresses
            .Select(serverAddress => new DnsOverHttpsServerSetting(
                serverAddress,
                DnsOverHttpsTemplate: null,
                UsesWindowsKnownServerTemplate: true,
                allowsFallbackToPlaintext))
            .ToList();
    }

    /// <summary>
    /// A spread of observations, all with Internet access: fully encrypted ones, each kind
    /// of fallback, each kind of missing encryption, and each kind of "could not be
    /// established".
    /// </summary>
    private static Dictionary<string, DnsObservation> CreateVariedObservations()
    {
        IPAddress[] allQuad9Servers = [.. Quad9Ipv4Servers, .. Quad9Ipv6Servers];

        return new Dictionary<string, DnsObservation>
        {
            ["Quad9 over IPv4"] = CreateObservationWithInternet(CreateFullyEncryptedEthernet()),
            ["Quad9 over IPv4 and IPv6"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    ipv6DnsServers: Quad9Ipv6Servers,
                    dnsOverHttpsServerSettings: CreateKnownServerSettings(allQuad9Servers))),
            ["Quad9 with placeholder IPv6"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers))),
            ["Cloudflare with encryption required"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: CloudflareIpv4Servers,
                    dnsOverHttpsServerSettings: CreateKnownServerSettings(CloudflareIpv4Servers))),
            ["unrecognized provider with encryption required"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: [UnrecognizedProviderAddress],
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([UnrecognizedProviderAddress], UnrecognizedProviderDnsOverHttpsTemplate))),
            ["Quad9 address through another DNS-over-HTTPS address"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: [Quad9PrimaryIpv4],
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], UnrecognizedProviderDnsOverHttpsTemplate))),
            ["fallback allowed on every server"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true))),
            ["fallback allowed on one server"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings:
                    [
                        .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4]),
                        .. CreateExplicitTemplateSettings([Quad9SecondaryIpv4], allowsFallbackToPlaintext: true),
                    ])),
            ["fallback on one server and no encryption on another"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], allowsFallbackToPlaintext: true))),
            ["fallback allowed and settings unreadable"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true),
                    ipv4DnsServerSource: DnsServerSource.Unknown)),
            ["fallback allowed and policy forbids DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Prohibited,
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true))),
            ["setting with no DNS-over-HTTPS address"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: [Quad9PrimaryIpv4],
                    dnsOverHttpsServerSettings:
                    [
                        new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, DnsOverHttpsTemplate: null, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true),
                    ])),
            ["no adapters"] = CreateObservationWithInternet(),
            ["software adapters only"] = CreateObservationWithInternet(CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress])),
            ["only an adapter Windows could not classify"] = CreateObservationWithInternet(
                CreateUnclassifiedAdapter(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers))),
            ["no DNS servers"] = CreateObservationWithInternet(CreateEthernet()),
            ["router DNS"] = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [RouterAddress])),
            ["Quad9 without encryption"] = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers)),
            ["unencrypted IPv6 server"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    ipv6DnsServers: [InternetProviderIpv6Address],
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers))),
            ["IPv4 settings unreadable"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                    ipv4DnsServerSource: DnsServerSource.Unknown)),
            ["both families unreadable"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServerSource: DnsServerSource.Unknown,
                    ipv6DnsServerSource: DnsServerSource.Unknown)),
            ["VPN with unencrypted DNS"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress])),
            ["VPN with fallback allowed"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateVirtualAdapter(
                    ipv4DnsServers: CloudflareIpv4Servers,
                    dnsOverHttpsServerSettings: CreateKnownServerSettings(CloudflareIpv4Servers, allowsFallbackToPlaintext: true))),
            ["VPN with fully encrypted DNS"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateVirtualAdapter(
                    ipv4DnsServers: CloudflareIpv4Servers,
                    dnsOverHttpsServerSettings: CreateKnownServerSettings(CloudflareIpv4Servers))),
            ["VPN with fallback allowed whose settings are unreadable"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateVirtualAdapter(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true),
                    ipv4DnsServerSource: DnsServerSource.Unknown)),
            ["fallback on Ethernet and VPN with unencrypted DNS"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)),
                CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress])),
            ["idle virtual adapter"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateVirtualAdapter(ipv6DnsServers: WindowsPlaceholderIpv6Servers)),
            ["unclassified adapter with unencrypted DNS"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateUnclassifiedAdapter(ipv4DnsServers: [VpnDnsAddress])),
            ["unclassified adapter with fallback allowed"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateUnclassifiedAdapter(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true))),
            ["policy forbids DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Prohibited,
                CreateFullyEncryptedEthernet()),
            ["policy not understood"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.NotUnderstood,
                CreateFullyEncryptedEthernet()),
            ["policy requires DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Required,
                CreateFullyEncryptedEthernet()),
        };
    }
}
