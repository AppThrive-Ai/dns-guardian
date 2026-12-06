using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rule these tests protect: an unknown or inconclusive DNS security check must never
/// come out as DNS Secured, and there are exactly three states.
/// </summary>
public sealed class DnsProtectionEvaluatorTests
{
    private const string Quad9DnsOverHttpsTemplate = "https://dns.quad9.net/dns-query";
    private const string EthernetName = "Ethernet";
    private const string VpnName = "Work VPN";

    private static readonly IPAddress Quad9PrimaryIpv4 = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress Quad9SecondaryIpv4 = IPAddress.Parse("149.112.112.112");
    private static readonly IPAddress Quad9PrimaryIpv6 = IPAddress.Parse("2620:fe::fe");
    private static readonly IPAddress Quad9SecondaryIpv6 = IPAddress.Parse("2620:fe::9");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");
    private static readonly IPAddress CloudflareAddress = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress VpnDnsAddress = IPAddress.Parse("10.0.0.1");
    private static readonly IPAddress InternetProviderIpv6Address = IPAddress.Parse("2001:db8::53");

    private static readonly IPAddress[] Quad9Ipv4Servers = [Quad9PrimaryIpv4, Quad9SecondaryIpv4];
    private static readonly IPAddress[] Quad9Ipv6Servers = [Quad9PrimaryIpv6, Quad9SecondaryIpv6];

    private static readonly IPAddress[] WindowsPlaceholderIpv6Servers =
    [
        IPAddress.Parse("fec0:0:0:ffff::1"),
        IPAddress.Parse("fec0:0:0:ffff::2"),
        IPAddress.Parse("fec0:0:0:ffff::3"),
    ];

    private static readonly DateTimeOffset ObservationTime = new(2026, 3, 14, 9, 26, 53, TimeSpan.Zero);

    private static readonly SecureDnsPolicy EncryptionPreferredPolicy =
        SecureDnsPolicy.Quad9Secure with { EncryptionRequirement = EncryptionRequirement.Preferred };

    // ---- Connectivity decides first -------------------------------------------------

    [Theory]
    [InlineData(WindowsConnectivityLevel.None, ProtectionFindingKind.WindowsReportsNoInternet)]
    [InlineData(WindowsConnectivityLevel.LocalAccess, ProtectionFindingKind.WindowsReportsNoInternet)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess, ProtectionFindingKind.WindowsReportsLimitedInternet)]
    public void WithoutNormalInternetAccess_StateIsNoInternet_HoweverGoodTheDnsConfigurationIs(
        WindowsConnectivityLevel connectivityLevel,
        ProtectionFindingKind expectedFindingKind)
    {
        DnsObservation observation = CreateObservation(connectivityLevel, DnsOverHttpsSystemPolicy.NotConfigured, CreateCompliantEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.NoInternet, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(expectedFindingKind, onlyFinding.Kind);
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

    // ---- Fully compliant ------------------------------------------------------------

    [Fact]
    public void Quad9OverIpv4_WithItsOwnDnsOverHttpsAddressAndNoFallback_IsSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void Quad9OverIpv4_WithTheWindowsKnownServerListAndNoFallback_IsSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(Quad9Ipv4Servers)));

        AssertSecured(Evaluate(observation));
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

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void ThePolicyDnsOverHttpsAddress_IsRecognizedWhateverItsLetterCase()
    {
        // Host names are not case-sensitive, and Windows stores the address as it was typed.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, "HTTPS://DNS.QUAD9.NET/dns-query", UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
                ]));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void SeveralCompliantConnections_AreSecuredTogether()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(
                isOperational: true,
                TestAdapters.HardwareEthernet,
                displayName: "Ethernet 2",
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(Quad9Ipv4Servers)));

        AssertSecured(Evaluate(observation));
    }

    // ---- One thing wrong is enough --------------------------------------------------

    [Fact]
    public void RouterAsDnsServer_IsNotSecured_BecauseTheResolverIsNotInThePolicy()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, RouterAddress), onlyFinding);
    }

    [Fact]
    public void AnotherProviderWithEncryptionRequired_IsStillNotSecured_BecauseTheResolverIsNotInThePolicy()
    {
        // Encrypted DNS to a different provider is not what the Quad9 policy promises.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [CloudflareAddress],
                dnsOverHttpsServerSettings: CreateKnownServerSettings([CloudflareAddress])));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, CloudflareAddress), onlyFinding);
    }

    [Fact]
    public void Quad9WithoutAnyEncryptionSetting_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4), onlyFinding);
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
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4), onlyFinding);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenEncryptionIsRequired_AllowingUnencryptedFallback_IsNotSecured(bool usesWindowsKnownServerTemplate)
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(
                        Quad9PrimaryIpv4,
                        usesWindowsKnownServerTemplate ? null : Quad9DnsOverHttpsTemplate,
                        usesWindowsKnownServerTemplate,
                        AllowsFallbackToPlaintext: true),
                ]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9PrimaryIpv4), onlyFinding);
    }

    [Fact]
    public void Quad9AddressReachedThroughAnotherDnsOverHttpsAddress_IsNotSecured()
    {
        // The server address is Quad9's, but lookups are sent to whoever runs the other
        // DNS-over-HTTPS address.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, "https://dns.example.net/dns-query", UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
                ]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsOverHttpsTemplateNotInPolicy, EthernetName, Quad9PrimaryIpv4), onlyFinding);
    }

    [Fact]
    public void EncryptionSettingWithNeitherAnAddressNorTheKnownServerList_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4],
                dnsOverHttpsServerSettings:
                [
                    new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, DnsOverHttpsTemplate: null, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false),
                ]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(ProtectionFindingKind.DnsOverHttpsTemplateNotInPolicy, onlyFinding.Kind);
    }

    [Fact]
    public void OneUnapprovedServerAmongCompliantOnes_IsEnoughToBeNotSecured()
    {
        // Windows may send a lookup to any server on the list.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4, Quad9SecondaryIpv4, RouterAddress],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, RouterAddress), onlyFinding);
    }

    [Fact]
    public void OneUnencryptedQuad9ServerAmongEncryptedOnes_IsEnoughToBeNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4])));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9SecondaryIpv4), onlyFinding);
    }

    [Fact]
    public void EveryProblemServer_GetsItsOwnFinding()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [RouterAddress, Quad9PrimaryIpv4]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            [
                new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, RouterAddress),
                new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv4),
            ],
            evaluation.Findings);
    }

    [Fact]
    public void OneNonCompliantConnection_IsEnoughEvenWhenAnotherConnectionIsCompliant()
    {
        const string wifiName = "Wi-Fi";
        NetworkAdapterHardwareFacts hardwareWifi =
            new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(isOperational: true, hardwareWifi, displayName: wifiName, ipv4DnsServers: [RouterAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, wifiName, RouterAddress), onlyFinding);
    }

    // ---- Encryption Preferred policy ------------------------------------------------

    [Fact]
    public void WhenEncryptionIsOnlyPreferred_AllowingUnencryptedFallback_IsAccepted()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, EncryptionPreferredPolicy);

        AssertSecured(evaluation);
    }

    [Fact]
    public void WhenEncryptionIsOnlyPreferred_NoEncryptionSettingAtAll_IsStillNotSecured()
    {
        // "Preferred" tolerates falling back. It does not tolerate never trying.
        DnsObservation observation = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, EncryptionPreferredPolicy);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(2, evaluation.Findings.Count);
        Assert.All(evaluation.Findings, finding => Assert.Equal(ProtectionFindingKind.EncryptionNotConfigured, finding.Kind));
    }

    [Fact]
    public void WhenEncryptionIsOnlyPreferred_AnUnapprovedResolver_IsStillNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [CloudflareAddress],
                dnsOverHttpsServerSettings: CreateKnownServerSettings([CloudflareAddress], allowsFallbackToPlaintext: true)));

        DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, EncryptionPreferredPolicy);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(ProtectionFindingKind.ResolverNotInPolicy, Assert.Single(evaluation.Findings).Kind);
    }

    // ---- IPv4 and IPv6 are both judged ----------------------------------------------

    [Fact]
    public void CompliantIpv4WithAnUnapprovedIpv6Server_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: [InternetProviderIpv6Address],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, InternetProviderIpv6Address), onlyFinding);
    }

    [Fact]
    public void CompliantIpv4WithUnencryptedQuad9Ipv6Servers_IsNotSecured()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            [
                new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9PrimaryIpv6),
                new ProtectionFinding(ProtectionFindingKind.EncryptionNotConfigured, EthernetName, Quad9SecondaryIpv6),
            ],
            evaluation.Findings);
    }

    [Fact]
    public void WindowsPlaceholderIpv6Addresses_AreNotJudgedAsDnsServers()
    {
        // Windows lists these three addresses on an adapter that was given no IPv6 DNS
        // server. Nobody configured them, so they must not make a compliant connection
        // look non-compliant.
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers)));

        AssertSecured(Evaluate(observation));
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
        ProtectionFinding onlyFinding = Assert.Single(evaluation.Findings);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, InternetProviderIpv6Address), onlyFinding);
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
    public void InternetAccessThroughSoftwareAdaptersOnly_IsNotSecured_EvenWhenTheirDnsIsCompliant()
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
    public void ADisconnectedCompliantEthernetAdapter_DoesNotCountAsAConnection()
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

    // ---- Settings Windows could not report ------------------------------------------

    [Fact]
    public void Ipv4ServersWhoseSettingsCouldNotBeRead_AreUnreadable_NotSecured()
    {
        // The servers look compliant, but Windows could not report where they come from,
        // so what was read cannot be trusted as the whole picture.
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
    public void Ipv6ServersWhoseSettingsCouldNotBeRead_AreUnreadable_EvenWhenIpv4IsCompliant()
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
    public void UnreadableIpv6SettingsWithNoIpv6Servers_DoNotSpoilACompliantIpv4Configuration()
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
    public void UnreadableIpv4SettingsWithNoIpv4Servers_DoNotSpoilACompliantIpv6Configuration()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv6DnsServers: Quad9Ipv6Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv6Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));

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
    public void BothAddressFamiliesUnreadableWithCompliantLookingServers_AreUnreadable_NotSecured()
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

    [Fact]
    public void ManuallyConfiguredCompliantServers_AreSecuredJustAsNetworkProvidedOnesAre()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.ManuallyConfigured,
                ipv6DnsServerSource: DnsServerSource.ManuallyConfigured));

        AssertSecured(Evaluate(observation));
    }

    // ---- VPN and virtual adapters ---------------------------------------------------

    [Fact]
    public void ActiveVirtualAdapterWithItsOwnOtherDns_IsNotSecured_EvenWhenEthernetIsCompliant()
    {
        // The VPN's servers may be answering lookups instead of Ethernet's.
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns, VpnName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void ActiveTunnelAdapterWithItsOwnOtherDns_IsNotSecured_EvenWhenEthernetIsCompliant()
    {
        NetworkAdapterHardwareFacts tunnel =
            new(AdapterInterfaceKind.Tunnel, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(isOperational: true, tunnel, displayName: VpnName, ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns, VpnName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void VirtualAdapterUsingUnencryptedQuad9_StillRaisesTheFinding()
    {
        // The right provider is not enough: the adapter's servers must satisfy the whole policy.
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: Quad9Ipv4Servers));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns, VpnName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void VirtualAdapterWithServersItsSettingsCouldNotBeReadFor_StillRaisesTheFinding()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(VpnName, Assert.Single(evaluation.Findings).AdapterDisplayName);
    }

    [Fact]
    public void VirtualAdapterWithSeveralBadServers_RaisesOneFindingForTheAdapter()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress, RouterAddress, CloudflareAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns, VpnName), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void VirtualAdapterFinding_IsAddedToTheConnectionFindings_NotInsteadOfThem()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [RouterAddress]),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(
            [
                new ProtectionFinding(ProtectionFindingKind.ResolverNotInPolicy, EthernetName, RouterAddress),
                new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns, VpnName),
            ],
            evaluation.Findings);
    }

    [Fact]
    public void VirtualAdapterWithOnlyPlaceholderAddresses_DoesNotAffectTheResult()
    {
        // Hyper-V and WSL adapters commonly show nothing but the Windows placeholders.
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(ipv6DnsServers: WindowsPlaceholderIpv6Servers));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VirtualAdapterWithNoDnsServers_DoesNotAffectTheResult()
    {
        DnsObservation observation = CreateObservationWithInternet(CreateCompliantEthernet(), CreateVirtualAdapter());

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VirtualAdapterThatIsNotOperational_DoesNotAffectTheResult()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(isOperational: false, TestAdapters.SoftwareEthernet, displayName: VpnName, ipv4DnsServers: [VpnDnsAddress]));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VirtualAdapterWhoseOwnDnsFullySatisfiesThePolicy_DoesNotRaiseAFinding()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(
                ipv4DnsServers: Quad9Ipv4Servers,
                ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                dnsOverHttpsServerSettings: CreateKnownServerSettings(Quad9Ipv4Servers)));

        AssertSecured(Evaluate(observation));
    }

    // ---- Computer-wide Windows policy -----------------------------------------------

    [Fact]
    public void WindowsPolicyForbiddingDnsOverHttps_IsNotSecured_EvenWhenEverythingElseIsCompliant()
    {
        // With this policy set the per-connection encryption settings have no effect.
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            DnsOverHttpsSystemPolicy.Prohibited,
            CreateCompliantEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void WindowsPolicyValueThatIsNotUnderstood_IsNotSecured_EvenWhenEverythingElseIsCompliant()
    {
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            DnsOverHttpsSystemPolicy.NotUnderstood,
            CreateCompliantEthernet());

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
        DnsObservation observation = CreateObservation(WindowsConnectivityLevel.InternetAccess, systemPolicy, CreateCompliantEthernet());

        AssertSecured(Evaluate(observation));
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.NotConfigured)]
    [InlineData(DnsOverHttpsSystemPolicy.Allowed)]
    [InlineData(DnsOverHttpsSystemPolicy.Required)]
    public void WindowsPolicyThatLeavesDnsOverHttpsAvailable_DoesNotMakeANonCompliantConnectionSecured(DnsOverHttpsSystemPolicy systemPolicy)
    {
        // In particular a "Required" policy is not taken as proof that this connection's
        // servers are encrypted: the connection's own settings are still judged.
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            systemPolicy,
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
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
            DnsObservation observation = CreateObservation(WindowsConnectivityLevel.InternetAccess, systemPolicy, CreateCompliantEthernet());

            DnsProtectionState expectedState = valuesKnownToLeaveEncryptionAvailable.Contains(systemPolicy)
                ? DnsProtectionState.DnsSecured
                : DnsProtectionState.DnsNotSecured;

            Assert.Equal(expectedState, Evaluate(observation).State);
        }
    }

    // ---- Invariants -----------------------------------------------------------------

    [Fact]
    public void FindingsAreEmpty_ExactlyWhenTheStateIsSecured()
    {
        Dictionary<string, DnsObservation> observationsByDescription = CreateVariedObservations();

        foreach ((string description, DnsObservation observation) in observationsByDescription)
        {
            foreach (SecureDnsPolicy policy in new[] { SecureDnsPolicy.Quad9Secure, EncryptionPreferredPolicy })
            {
                DnsProtectionEvaluation evaluation = DnsProtectionEvaluator.Evaluate(observation, policy);

                bool isSecured = evaluation.State == DnsProtectionState.DnsSecured;
                bool hasNoFindings = evaluation.Findings.Count == 0;

                Assert.True(
                    isSecured == hasNoFindings,
                    $"'{description}' under {policy.EncryptionRequirement}: state {evaluation.State} with {evaluation.Findings.Count} finding(s).");
            }
        }
    }

    [Fact]
    public void SecuredIsNeverReported_WithoutNormalInternetAccess()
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
    public void ThereAreExactlyThreeStates()
    {
        Assert.Equal(
            [DnsProtectionState.NoInternet, DnsProtectionState.DnsNotSecured, DnsProtectionState.DnsSecured],
            Enum.GetValues<DnsProtectionState>());
    }

    // ---- What the evaluation carries ------------------------------------------------

    [Fact]
    public void Evaluation_CarriesThePolicyNameAndTheTimeOfTheObservation()
    {
        SecureDnsPolicy renamedPolicy = SecureDnsPolicy.Quad9Secure with { PolicyName = "Renamed policy" };

        DnsProtectionEvaluation securedEvaluation = Evaluate(CreateObservationWithInternet(CreateCompliantEthernet()));
        DnsProtectionEvaluation renamedPolicyEvaluation =
            DnsProtectionEvaluator.Evaluate(CreateObservationWithInternet(CreateCompliantEthernet()), renamedPolicy);

        Assert.Equal("Quad9 Secure", securedEvaluation.PolicyName);
        Assert.Equal(ObservationTime, securedEvaluation.EvaluatedAtUtc);
        Assert.Equal("Renamed policy", renamedPolicyEvaluation.PolicyName);
    }

    [Fact]
    public void Evaluation_CarriesThePolicyNameAndTheTime_EvenWithoutInternetAccess()
    {
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.None,
            DnsOverHttpsSystemPolicy.NotConfigured,
            CreateCompliantEthernet());

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal("Quad9 Secure", evaluation.PolicyName);
        Assert.Equal(ObservationTime, evaluation.EvaluatedAtUtc);
    }

    [Fact]
    public void MissingArguments_AreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => DnsProtectionEvaluator.Evaluate(null!, SecureDnsPolicy.Quad9Secure));
        Assert.Throws<ArgumentNullException>(() => DnsProtectionEvaluator.Evaluate(CreateObservationWithInternet(), null!));
    }

    // ---- Helpers --------------------------------------------------------------------

    [Fact]
    public void ActiveAdapterWindowsCouldNotClassify_WithItsOwnOtherDns_IsNotSecured()
    {
        // An unknown adapter is an unknown: its DNS may be answering lookups.
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(isOperational: true, hardwareFacts: null, displayName: "Unclassified", ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(DnsProtectionState.DnsNotSecured, evaluation.State);
        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.OtherConnectionUsesOtherDns, "Unclassified"), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void TetheredMobileBroadbandWithCarrierDns_IsNotSecured_EvenWhenEthernetIsCompliant()
    {
        NetworkAdapterHardwareFacts mobileBroadband =
            new(AdapterInterfaceKind.MobileBroadband, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(isOperational: true, mobileBroadband, displayName: "Cellular", ipv4DnsServers: [VpnDnsAddress]));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.OtherConnectionUsesOtherDns, "Cellular"), Assert.Single(evaluation.Findings));
    }

    [Fact]
    public void LoopbackAdapterWithDnsServers_DoesNotAffectTheResult()
    {
        NetworkAdapterHardwareFacts loopback =
            new(AdapterInterfaceKind.Loopback, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false);

        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            TestAdapters.Create(isOperational: true, loopback, ipv4DnsServers: [RouterAddress]));

        AssertSecured(Evaluate(observation));
    }

    [Fact]
    public void VpnAdapterWhoseSettingsCouldNotBeRead_IsReportedAsUnreadable_NotAsUsingOtherDns()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateCompliantEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress], ipv4DnsServerSource: DnsServerSource.Unknown));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, VpnName), Assert.Single(evaluation.Findings));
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
    public void TwoSettingsForOneServer_MustBothSatisfyThePolicy()
    {
        List<DnsOverHttpsServerSetting> settings = CreateExplicitTemplateSettings(Quad9Ipv4Servers);
        settings.Add(new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, Quad9DnsOverHttpsTemplate, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: true));

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers, dnsOverHttpsServerSettings: settings));

        DnsProtectionEvaluation evaluation = Evaluate(observation);

        Assert.Equal(ProtectionFindingKind.PlaintextFallbackAllowed, Assert.Single(evaluation.Findings).Kind);
    }

    [Fact]
    public void KnownServerSettingThatAlsoCarriesAnotherAddress_IsNotSecured()
    {
        // Whenever Windows reports an address, it must be the policy's own.
        List<DnsOverHttpsServerSetting> settings =
        [
            new DnsOverHttpsServerSetting(Quad9PrimaryIpv4, "https://elsewhere.example/dns-query", UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: false),
        ];

        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4], dnsOverHttpsServerSettings: settings));

        Assert.Equal(ProtectionFindingKind.DnsOverHttpsTemplateNotInPolicy, Assert.Single(Evaluate(observation).Findings).Kind);
    }

    private static DnsProtectionEvaluation Evaluate(DnsObservation observation)
    {
        return DnsProtectionEvaluator.Evaluate(observation, SecureDnsPolicy.Quad9Secure);
    }

    private static void AssertSecured(DnsProtectionEvaluation evaluation)
    {
        // Findings are checked first so that a failure shows which finding was raised.
        Assert.Empty(evaluation.Findings);
        Assert.Equal(DnsProtectionState.DnsSecured, evaluation.State);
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

    /// <summary>An active hardware Ethernet connection that fully satisfies Quad9 Secure.</summary>
    private static NetworkAdapterDnsConfiguration CreateCompliantEthernet()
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

    /// <summary>DNS-over-HTTPS settings that name Quad9's own address for each server.</summary>
    private static List<DnsOverHttpsServerSetting> CreateExplicitTemplateSettings(
        IReadOnlyList<IPAddress> serverAddresses,
        bool allowsFallbackToPlaintext = false)
    {
        return serverAddresses
            .Select(serverAddress => new DnsOverHttpsServerSetting(
                serverAddress,
                Quad9DnsOverHttpsTemplate,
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
    /// A spread of observations, all with Internet access: compliant ones, each kind of
    /// non-compliance, and each kind of "could not be established".
    /// </summary>
    private static Dictionary<string, DnsObservation> CreateVariedObservations()
    {
        IPAddress[] allQuad9Servers = [.. Quad9Ipv4Servers, .. Quad9Ipv6Servers];

        return new Dictionary<string, DnsObservation>
        {
            ["compliant IPv4"] = CreateObservationWithInternet(CreateCompliantEthernet()),
            ["compliant IPv4 and IPv6"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    ipv6DnsServers: Quad9Ipv6Servers,
                    dnsOverHttpsServerSettings: CreateKnownServerSettings(allQuad9Servers))),
            ["compliant with placeholder IPv6"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    ipv6DnsServers: WindowsPlaceholderIpv6Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers))),
            ["compliant with fallback allowed"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true))),
            ["no adapters"] = CreateObservationWithInternet(),
            ["software adapters only"] = CreateObservationWithInternet(CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress])),
            ["adapter Windows could not classify"] = CreateObservationWithInternet(
                TestAdapters.Create(isOperational: true, hardwareFacts: null, ipv4DnsServers: Quad9Ipv4Servers)),
            ["no DNS servers"] = CreateObservationWithInternet(CreateEthernet()),
            ["router DNS"] = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [RouterAddress])),
            ["Quad9 without encryption"] = CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: Quad9Ipv4Servers)),
            ["other provider with encryption"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: [CloudflareAddress],
                    dnsOverHttpsServerSettings: CreateKnownServerSettings([CloudflareAddress]))),
            ["unapproved IPv6 server"] = CreateObservationWithInternet(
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
            ["compliant Ethernet with VPN DNS"] = CreateObservationWithInternet(
                CreateCompliantEthernet(),
                CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress])),
            ["compliant Ethernet with idle virtual adapter"] = CreateObservationWithInternet(
                CreateCompliantEthernet(),
                CreateVirtualAdapter(ipv6DnsServers: WindowsPlaceholderIpv6Servers)),
            ["policy forbids DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Prohibited,
                CreateCompliantEthernet()),
            ["policy not understood"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.NotUnderstood,
                CreateCompliantEthernet()),
            ["policy requires DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Required,
                CreateCompliantEthernet()),
        };
    }
}
