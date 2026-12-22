using System.Globalization;
using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Explanation;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect (PRD section 11, "Explain my DNS"): the explanation is
/// deterministic, restates only what was observed, always offers the user something to do,
/// never calls an unrecognized provider unsafe, never treats lost connectivity as a security
/// matter, and never claims DNS Guardian changes anything by itself.
/// </summary>
public sealed class DnsExplainerTests
{
    private const string Quad9DnsOverHttpsTemplate = "https://dns.quad9.net/dns-query";
    private const string CloudflareDnsOverHttpsTemplate = "https://cloudflare-dns.com/dns-query";
    private const string UnrecognizedProviderDnsOverHttpsTemplate = "https://dns.unrecognized-provider.example/dns-query";

    private const string EthernetName = "Ethernet";
    private const string WifiName = "Wi-Fi";
    private const string VpnName = "Work VPN";
    private const string UnclassifiedAdapterName = "Unclassified";

    private const string TechnicalDetailsPolicyLinePrefix = "Windows policy for DNS over HTTPS on this PC:";

    private static readonly IPAddress Quad9PrimaryIpv4 = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress Quad9SecondaryIpv4 = IPAddress.Parse("149.112.112.112");
    private static readonly IPAddress Quad9PrimaryIpv6 = IPAddress.Parse("2620:fe::fe");
    private static readonly IPAddress CloudflarePrimaryIpv4 = IPAddress.Parse("1.1.1.1");
    private static readonly IPAddress UnrecognizedProviderAddress = IPAddress.Parse("194.242.2.2");
    private static readonly IPAddress RouterAddress = IPAddress.Parse("192.168.1.1");
    private static readonly IPAddress VpnDnsAddress = IPAddress.Parse("10.0.0.1");

    private static readonly IPAddress[] Quad9Ipv4Servers = [Quad9PrimaryIpv4, Quad9SecondaryIpv4];

    private static readonly NetworkAdapterHardwareFacts HardwareWifi =
        new(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static readonly NetworkAdapterHardwareFacts HardwareMobileBroadband =
        new(AdapterInterfaceKind.MobileBroadband, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false);

    private static readonly DateTimeOffset ObservationTime = new(2026, 3, 14, 9, 26, 53, TimeSpan.Zero);

    // ---- Determinism ----------------------------------------------------------------

    [Fact]
    public void ExplainingTheSameObservationTwice_GivesTheSameTextInEveryField()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsExplanation firstExplanation = Explain(observation);
            DnsExplanation secondExplanation = Explain(observation);

            Assert.True(firstExplanation.StateName == secondExplanation.StateName, $"'{description}': StateName differs.");
            Assert.True(firstExplanation.WhatThisMeans == secondExplanation.WhatThisMeans, $"'{description}': WhatThisMeans differs.");
            Assert.True(
                firstExplanation.WhoAnswersYourLookups == secondExplanation.WhoAnswersYourLookups,
                $"'{description}': WhoAnswersYourLookups differs.");
            AssertSameLines(firstExplanation.Reasons, secondExplanation.Reasons, description, "Reasons");
            AssertSameLines(firstExplanation.WhatYouCanDo, secondExplanation.WhatYouCanDo, description, "WhatYouCanDo");
            AssertSameLines(firstExplanation.TechnicalDetails, secondExplanation.TechnicalDetails, description, "TechnicalDetails");
        }
    }

    // ---- The four states ------------------------------------------------------------

    [Fact]
    public void Secured_IsNamedDnsSecured_AndSaysLookupsAreEncrypted()
    {
        DnsExplanation explanation = Explain(CreateSecuredObservation());

        Assert.Equal("DNS Secured", explanation.StateName);
        Assert.False(string.IsNullOrWhiteSpace(explanation.WhatThisMeans));
        Assert.Contains("encrypted", explanation.WhatThisMeans);
        Assert.Contains("never send them unencrypted", explanation.WhatThisMeans);
    }

    [Fact]
    public void PartlySecured_IsNamedDnsPartlySecured_AndSaysUnencryptedSendingIsAllowedWhenTheEncryptedConnectionFails()
    {
        DnsExplanation explanation = Explain(CreateFallbackObservation());

        Assert.Equal("DNS Partly Secured", explanation.StateName);
        Assert.False(string.IsNullOrWhiteSpace(explanation.WhatThisMeans));
        Assert.Contains("allowed to send them unencrypted when the encrypted connection fails", explanation.WhatThisMeans);
    }

    [Fact]
    public void NotSecured_IsNamedDnsNotSecured_AndSaysNotSetUpToBeEncryptedOrNotConfirmed()
    {
        DnsExplanation explanation = Explain(CreateRouterObservation());

        Assert.Equal("DNS Not Secured", explanation.StateName);
        Assert.False(string.IsNullOrWhiteSpace(explanation.WhatThisMeans));
        Assert.Contains("not set up to be encrypted", explanation.WhatThisMeans);
        Assert.Contains("could not confirm", explanation.WhatThisMeans);
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.LocalAccess)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess)]
    public void NoInternet_IsNamedNoInternet_AndIsDescribedAsAConnectionMatter_NotASecurityOne(WindowsConnectivityLevel connectivityLevel)
    {
        // A router as the DNS server would be Not Secured with Internet access. Without it,
        // none of that may leak into the wording.
        DnsExplanation explanation = Explain(CreateObservation(
            connectivityLevel,
            DnsOverHttpsSystemPolicy.NotConfigured,
            CreateEthernet(ipv4DnsServers: [RouterAddress])));

        Assert.Equal("No Internet", explanation.StateName);
        Assert.False(string.IsNullOrWhiteSpace(explanation.WhatThisMeans));
        Assert.Contains("connection matter", explanation.WhatThisMeans);

        string[] alarmingWords = ["unsafe", "danger", "attack", "risk", "hacked"];
        foreach (string alarmingWord in alarmingWords)
        {
            Assert.DoesNotContain(alarmingWord, explanation.WhatThisMeans, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- Reasons --------------------------------------------------------------------

    [Fact]
    public void Reasons_AreTheDescribedFindings_OneForOne()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsProtectionEvaluation evaluation = Evaluate(observation);
            DnsExplanation explanation = DnsExplainer.Explain(observation, evaluation);

            List<string> expectedReasons = evaluation.Findings.Select(DnsProtectionDescriber.DescribeFinding).ToList();

            AssertSameLines(expectedReasons, explanation.Reasons, description, "Reasons");
        }
    }

    [Fact]
    public void Reasons_AreEmpty_ExactlyWhenTheStateIsSecured()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsProtectionEvaluation evaluation = Evaluate(observation);
            DnsExplanation explanation = DnsExplainer.Explain(observation, evaluation);

            bool isSecured = evaluation.State == DnsProtectionState.DnsSecured;
            bool hasNoReasons = explanation.Reasons.Count == 0;

            Assert.True(
                isSecured == hasNoReasons,
                $"'{description}': state {evaluation.State} with {explanation.Reasons.Count} reason(s).");
        }
    }

    // ---- What you can do ------------------------------------------------------------

    [Fact]
    public void WhatYouCanDo_IsNeverEmpty_AndNoSuggestionIsBlank()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsExplanation explanation = Explain(observation);

            Assert.True(explanation.WhatYouCanDo.Count > 0, $"'{description}': no suggestion was given.");
            Assert.All(explanation.WhatYouCanDo, suggestion => Assert.False(string.IsNullOrWhiteSpace(suggestion)));
        }
    }

    [Fact]
    public void TheVariedObservations_ReachEveryStateAndEveryKindOfFinding()
    {
        // Keeps the tests that loop over the varied observations honest: they would pass
        // trivially over a set that never reached a state or a kind of finding.
        List<DnsProtectionEvaluation> evaluations = CreateVariedObservations().Values.Select(Evaluate).ToList();

        HashSet<DnsProtectionState> statesReached = evaluations.Select(evaluation => evaluation.State).ToHashSet();
        HashSet<ProtectionFindingKind> findingKindsReached = evaluations
            .SelectMany(evaluation => evaluation.Findings.Concat(evaluation.VpnOrVirtualAdapterFindings))
            .Select(finding => finding.Kind)
            .ToHashSet();

        // DNS via VPN and DNS via Rule are never the state of the person's own
        // connections: they are only ever the state at the top (VpnLookupsTests,
        // RuleForEveryNameTests).
        Assert.Equal(
            Enum.GetValues<DnsProtectionState>().Where(state => state is not (DnsProtectionState.DnsViaVpn or DnsProtectionState.DnsViaRule)).ToHashSet(),
            statesReached);
        Assert.Equal(Enum.GetValues<ProtectionFindingKind>().ToHashSet(), findingKindsReached);
    }

    [Fact]
    public void Secured_GetsExactlyOneSuggestion_SayingNothingNeedsDoing()
    {
        DnsExplanation explanation = Explain(CreateSecuredObservation());

        string onlySuggestion = Assert.Single(explanation.WhatYouCanDo);
        Assert.Contains("Nothing needs doing", onlySuggestion);
    }

    [Fact]
    public void RouterWithNoEncryption_IsOfferedUseQuad9_AndGetsTheWindowsSettingsSteps()
    {
        DnsExplanation explanation = Explain(CreateRouterObservation());

        Assert.Contains(
            explanation.WhatYouCanDo,
            suggestion => suggestion.Contains("Windows Settings") && suggestion.Contains("DNS over HTTPS"));
        // The button is on Home whenever this advice is given (docs/ux-brief.md, decision 13).
        Assert.Contains(explanation.WhatYouCanDo, suggestion => suggestion.Contains("DNS Guardian can set this up for you with Quad9: choose Secure my DNS on Home.", StringComparison.Ordinal));
    }

    [Fact]
    public void EncryptionThatCouldNotBeConfirmed_GetsTheWindowsSettingsStepsToo()
    {
        DnsExplanation explanation = Explain(CreateEncryptionNotConfirmedObservation());

        Assert.Contains(
            explanation.WhatYouCanDo,
            suggestion => suggestion.Contains("Windows Settings") && suggestion.Contains("DNS over HTTPS"));
    }

    [Fact]
    public void FallbackAllowed_GetsTheSuggestionToTurnFallbackToPlaintextOff_AndIsNotToldToReplaceTheProvider()
    {
        DnsExplanation explanation = Explain(CreateFallbackObservation());

        Assert.Contains(
            explanation.WhatYouCanDo,
            suggestion => suggestion.Contains("Windows Settings") && suggestion.Contains("turn Fallback to plaintext off"));

        // The provider already encrypts; only the fallback needs closing. Secure my DNS would
        // replace a provider the user chose.
        Assert.DoesNotContain(explanation.WhatYouCanDo, suggestion => suggestion.Contains("Secure my DNS", StringComparison.Ordinal));
    }

    [Fact]
    public void LimitedInternet_GetsTheSuggestionToSignIn_AndNothingAboutChangingDns()
    {
        DnsExplanation explanation = Explain(CreateObservation(
            WindowsConnectivityLevel.ConstrainedInternetAccess,
            DnsOverHttpsSystemPolicy.NotConfigured,
            CreateEthernet(ipv4DnsServers: [RouterAddress])));

        string onlySuggestion = Assert.Single(explanation.WhatYouCanDo);
        Assert.Contains("sign in", onlySuggestion);
        Assert.DoesNotContain("DNS", onlySuggestion);
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.LocalAccess)]
    public void NoInternet_GetsTheSuggestionToCheckWifiOrTheCable_AndNothingAboutChangingDns(WindowsConnectivityLevel connectivityLevel)
    {
        DnsExplanation explanation = Explain(CreateObservation(
            connectivityLevel,
            DnsOverHttpsSystemPolicy.NotConfigured,
            CreateEthernet(ipv4DnsServers: [RouterAddress])));

        string onlySuggestion = Assert.Single(explanation.WhatYouCanDo);
        Assert.Contains("Wi-Fi", onlySuggestion);
        Assert.Contains("cable", onlySuggestion);
        Assert.DoesNotContain("DNS", onlySuggestion);
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.Prohibited)]
    [InlineData(DnsOverHttpsSystemPolicy.NotUnderstood)]
    public void AWindowsPolicyThatPreventsOrObscuresEncryption_GetsTheSuggestionToAskTheItAdministrator(DnsOverHttpsSystemPolicy systemPolicy)
    {
        DnsExplanation explanation = Explain(CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            systemPolicy,
            CreateFullyEncryptedEthernet()));

        Assert.Contains(explanation.WhatYouCanDo, suggestion => suggestion.Contains("IT administrator"));
    }

    [Fact]
    public void VpnWithUnencryptedDns_IsToldThisIsNormalForAWorkVpn_AndTheVpnIsNotBlamed()
    {
        DnsExplanation explanation = Explain(CreateVpnObservation());

        string vpnSuggestion = Assert.Single(explanation.WhatYouCanDo, suggestion => suggestion.Contains("VPN"));
        Assert.Contains("normal", vpnSuggestion);
        Assert.Contains("work VPN", vpnSuggestion);

        string[] blamingWords = ["unsafe", "problem", "fault", "wrong", "turn off", "disconnect"];
        foreach (string blamingWord in blamingWords)
        {
            Assert.DoesNotContain(blamingWord, vpnSuggestion, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SettingsThatCouldNotBeRead_GetTheSuggestionToVerifyAgain()
    {
        DnsExplanation explanation = Explain(CreateUnreadableObservation());

        Assert.Contains(explanation.WhatYouCanDo, suggestion => suggestion.Contains("Check again"));
    }

    [Fact]
    public void NothingClaimsThatDnsGuardianChangesSettingsByItself()
    {
        string[] phrasesThatClaimAChangeWasMade = ["automatically", "has been changed", "we changed"];

        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            foreach (string line in ListEveryLine(Explain(observation)))
            {
                foreach (string phrase in phrasesThatClaimAChangeWasMade)
                {
                    Assert.False(
                        line.Contains(phrase, StringComparison.OrdinalIgnoreCase),
                        $"'{description}': \"{phrase}\" appears in: {line}");
                }
            }
        }
    }

    // ---- Who answers your lookups ---------------------------------------------------

    [Fact]
    public void WhoAnswers_NamesQuad9()
    {
        DnsExplanation explanation = Explain(CreateSecuredObservation());

        Assert.Equal("Your DNS settings point to Quad9.", explanation.WhoAnswersYourLookups);
    }

    [Fact]
    public void WhoAnswers_JoinsTwoProvidersWithAnd()
    {
        List<DnsOverHttpsServerSetting> settings =
        [
            .. CreateExplicitTemplateSettings([Quad9PrimaryIpv4]),
            .. CreateExplicitTemplateSettings([CloudflarePrimaryIpv4], CloudflareDnsOverHttpsTemplate),
        ];

        DnsExplanation explanation = Explain(CreateObservationWithInternet(
            CreateEthernet(ipv4DnsServers: [Quad9PrimaryIpv4, CloudflarePrimaryIpv4], dnsOverHttpsServerSettings: settings)));

        Assert.Contains("Quad9 and Cloudflare", explanation.WhoAnswersYourLookups);
    }

    [Fact]
    public void WhoAnswers_DescribesARouterAddressAsOnYourLocalNetwork_UsuallyYourRouter()
    {
        DnsExplanation explanation = Explain(CreateRouterObservation());

        Assert.Contains("192.168.1.1 on your local network", explanation.WhoAnswersYourLookups);
        Assert.Contains("usually your router", explanation.WhoAnswersYourLookups);
        Assert.DoesNotContain("does not recognize", explanation.WhoAnswersYourLookups);
    }

    [Fact]
    public void WhoAnswers_DescribesAPublicUnrecognizedAddressAsNotRecognized_AndSaysThatDoesNotMeanUnsafe()
    {
        DnsExplanation explanation = Explain(CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [UnrecognizedProviderAddress],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([UnrecognizedProviderAddress], UnrecognizedProviderDnsOverHttpsTemplate))));

        Assert.Contains("194.242.2.2, which DNS Guardian does not recognize", explanation.WhoAnswersYourLookups);
        Assert.Contains("does not mean it is unsafe", explanation.WhoAnswersYourLookups);
        Assert.DoesNotContain("local network", explanation.WhoAnswersYourLookups);
    }

    [Theory]
    [InlineData(WindowsConnectivityLevel.None)]
    [InlineData(WindowsConnectivityLevel.LocalAccess)]
    [InlineData(WindowsConnectivityLevel.ConstrainedInternetAccess)]
    public void WhoAnswers_SaysNotChecked_WithoutNormalInternetAccess(WindowsConnectivityLevel connectivityLevel)
    {
        DnsExplanation explanation = Explain(CreateObservation(
            connectivityLevel,
            DnsOverHttpsSystemPolicy.NotConfigured,
            CreateFullyEncryptedEthernet()));

        Assert.Contains("Not checked", explanation.WhoAnswersYourLookups);
        Assert.DoesNotContain("Quad9", explanation.WhoAnswersYourLookups);
    }

    [Fact]
    public void WhoAnswers_IsNeverBlank()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            Assert.False(
                string.IsNullOrWhiteSpace(Explain(observation).WhoAnswersYourLookups),
                $"'{description}': WhoAnswersYourLookups is blank.");
        }
    }

    // ---- Local network addresses ----------------------------------------------------

    [Theory]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.1.1")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.254")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    public void IsLocalNetworkAddress_IsTrueForPrivateLinkLocalAndSharedAddresses(string serverAddress)
    {
        Assert.True(DnsExplainer.IsLocalNetworkAddress(IPAddress.Parse(serverAddress)));
    }

    [Theory]
    [InlineData("9.9.9.9")]
    [InlineData("172.15.0.1")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.0.1")]
    [InlineData("100.63.0.1")]
    [InlineData("100.128.0.1")]
    [InlineData("1.1.1.1")]
    [InlineData("2620:fe::fe")]
    public void IsLocalNetworkAddress_IsFalseForPublicAddresses_IncludingThoseJustOutsideALocalRange(string serverAddress)
    {
        Assert.False(DnsExplainer.IsLocalNetworkAddress(IPAddress.Parse(serverAddress)));
    }

    // ---- Technical details ----------------------------------------------------------

    [Fact]
    public void TechnicalDetails_AreNeverEmpty_AndAlwaysCarryTheStateName()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsExplanation explanation = Explain(observation);

            Assert.True(explanation.TechnicalDetails.Count > 0, $"'{description}': no technical details.");
            Assert.Contains($"State: {explanation.StateName}", explanation.TechnicalDetails);
        }
    }

    [Fact]
    public void TechnicalDetails_NameTheConnection_AndEveryConfiguredDnsServerAddress()
    {
        DnsObservation observation = CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [Quad9PrimaryIpv4, RouterAddress],
                ipv6DnsServers: [Quad9PrimaryIpv6],
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4, Quad9PrimaryIpv6])));

        DnsExplanation explanation = Explain(observation);

        string activeConnectionLine = Assert.Single(explanation.TechnicalDetails, line => line.StartsWith("Active connection:", StringComparison.Ordinal));
        Assert.Contains(EthernetName, activeConnectionLine);

        string ipv4Line = Assert.Single(explanation.TechnicalDetails, line => line.StartsWith("IPv4 DNS:", StringComparison.Ordinal));
        Assert.Contains("9.9.9.9", ipv4Line);
        Assert.Contains("192.168.1.1", ipv4Line);

        string ipv6Line = Assert.Single(explanation.TechnicalDetails, line => line.StartsWith("IPv6 DNS:", StringComparison.Ordinal));
        Assert.Contains("2620:fe::fe", ipv6Line);
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.NotConfigured, "not set")]
    [InlineData(DnsOverHttpsSystemPolicy.Prohibited, "DNS over HTTPS is turned off")]
    [InlineData(DnsOverHttpsSystemPolicy.Allowed, "DNS over HTTPS is allowed")]
    [InlineData(DnsOverHttpsSystemPolicy.Required, "DNS over HTTPS is required")]
    [InlineData(DnsOverHttpsSystemPolicy.NotUnderstood, "set to a value DNS Guardian does not recognize")]
    public void TechnicalDetails_DescribeTheWindowsPolicy(DnsOverHttpsSystemPolicy systemPolicy, string expectedPolicyDescription)
    {
        DnsExplanation explanation = Explain(CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            systemPolicy,
            CreateFullyEncryptedEthernet()));

        Assert.Contains($"{TechnicalDetailsPolicyLinePrefix} {expectedPolicyDescription}", explanation.TechnicalDetails);
    }

    [Fact]
    public void TechnicalDetails_SayThatWindowsSetupWasRead_NotARecordOfLookups()
    {
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsExplanation explanation = Explain(observation);

            Assert.True(
                explanation.TechnicalDetails.Any(line =>
                    line.Contains("reads how Windows is set up") && line.Contains("not a record of what was sent")),
                $"'{description}': the caveat about reading configuration is missing.");
        }
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("th-TH")]
    [InlineData("ar-SA")]
    public void TechnicalDetails_TimestampIsWrittenTheSameWay_WhateverTheCultureOfThePc(string cultureName)
    {
        // Thai and Saudi Arabian settings use other calendars, so a culture-sensitive
        // format would print a different year.
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);

            DnsExplanation explanation = Explain(CreateSecuredObservation());

            Assert.Contains("Checked at 2026-03-14 09:26:53 UTC, requested with Check again.", explanation.TechnicalDetails);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    // ---- Wording guards -------------------------------------------------------------

    [Fact]
    public void ThePolicyWord_AppearsOnlyWhenAPolicyFindingIsPresent_OrOnTheTechnicalDetailsPolicyLine()
    {
        // The app says whether DNS is secured and by whom. It speaks of a policy only when
        // a Windows policy is the actual reason, and when listing the observed facts.
        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            DnsProtectionEvaluation evaluation = Evaluate(observation);
            DnsExplanation explanation = DnsExplainer.Explain(observation, evaluation);

            bool hasSystemPolicyFinding = evaluation.Findings.Any(finding =>
                finding.Kind is ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps or ProtectionFindingKind.SystemPolicyNotUnderstood);
            if (hasSystemPolicyFinding)
            {
                continue;
            }

            IEnumerable<string> linesOtherThanTheTechnicalPolicyLine = ListEveryLine(explanation)
                .Where(line => !line.StartsWith(TechnicalDetailsPolicyLinePrefix, StringComparison.Ordinal));

            foreach (string line in linesOtherThanTheTechnicalPolicyLine)
            {
                Assert.False(
                    line.Contains("policy", StringComparison.OrdinalIgnoreCase),
                    $"'{description}': \"policy\" appears in: {line}");
            }
        }
    }

    [Fact]
    public void NoFieldUsesAccusingWords()
    {
        string[] accusingWords = ["malicious", "suspicious", "hacker"];

        foreach ((string description, DnsObservation observation) in CreateVariedObservations())
        {
            foreach (string line in ListEveryLine(Explain(observation)))
            {
                foreach (string accusingWord in accusingWords)
                {
                    Assert.False(
                        line.Contains(accusingWord, StringComparison.OrdinalIgnoreCase),
                        $"'{description}': \"{accusingWord}\" appears in: {line}");
                }
            }
        }
    }

    [Fact]
    public void MissingArguments_AreRejected()
    {
        DnsObservation observation = CreateSecuredObservation();

        Assert.Throws<ArgumentNullException>(() => DnsExplainer.Explain(null!, Evaluate(observation)));
        Assert.Throws<ArgumentNullException>(() => DnsExplainer.Explain(observation, null!));
        Assert.Throws<ArgumentNullException>(() => DnsExplainer.IsLocalNetworkAddress(null!));
    }

    // ---- Helpers --------------------------------------------------------------------

    private static DnsProtectionEvaluation Evaluate(DnsObservation observation)
    {
        return DnsProtectionEvaluator.Evaluate(observation, DnsProvider.BuiltIn);
    }

    [Fact]
    public void WhoAnswers_DoesNotCallAVpnsPrivateDnsServerTheRouter()
    {
        DnsExplanation explanation = Explain(CreateVpnObservation());

        Assert.DoesNotContain("router", explanation.WhoAnswersYourLookups, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("A VPN or virtual network on this PC has its own DNS", explanation.WhoAnswersYourLookups, StringComparison.Ordinal);
        Assert.Contains(VpnDnsAddress.ToString(), explanation.WhoAnswersYourLookups, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.Prohibited)]
    [InlineData(DnsOverHttpsSystemPolicy.NotUnderstood)]
    public void UnderAnOrganizationPolicy_NeitherDoItYourselfStepsNorUseQuad9AreSuggested(DnsOverHttpsSystemPolicy systemPolicy)
    {
        DnsObservation observation = CreateObservation(
            WindowsConnectivityLevel.InternetAccess,
            systemPolicy,
            CreateEthernet(ipv4DnsServers: [RouterAddress]));

        DnsExplanation explanation = Explain(observation);

        Assert.Contains(explanation.WhatYouCanDo, suggestion => suggestion.Contains("IT administrator", StringComparison.Ordinal));
        Assert.DoesNotContain(explanation.WhatYouCanDo, suggestion => suggestion.Contains("Windows Settings", StringComparison.Ordinal));
        Assert.DoesNotContain(explanation.WhatYouCanDo, suggestion => suggestion.Contains("Secure my DNS", StringComparison.Ordinal));
    }

    [Fact]
    public void DoItYourselfSteps_ComeWithAWarningAboutWifiThatNeedsSignIn()
    {
        DnsExplanation explanation = Explain(CreateRouterObservation());

        Assert.Contains(explanation.WhatYouCanDo, suggestion =>
            suggestion.Contains("sign in", StringComparison.Ordinal) && suggestion.Contains("open DNS options and choose Use Windows Defaults", StringComparison.Ordinal));
    }

    [Fact]
    public void AVpnOnlyFinding_DoesNotSuggestUseQuad9()
    {
        DnsExplanation explanation = Explain(CreateVpnObservation());

        Assert.DoesNotContain(explanation.WhatYouCanDo, suggestion => suggestion.Contains("Secure my DNS", StringComparison.Ordinal));
    }

    private static DnsExplanation Explain(DnsObservation observation)
    {
        return DnsExplainer.Explain(observation, Evaluate(observation));
    }

    /// <summary>Every piece of text an explanation carries, across all of its fields.</summary>
    private static List<string> ListEveryLine(DnsExplanation explanation)
    {
        return
        [
            explanation.StateName,
            explanation.WhatThisMeans,
            explanation.WhoAnswersYourLookups,
            .. explanation.Reasons,
            .. explanation.WhatYouCanDo,
            .. explanation.TechnicalDetails,
        ];
    }

    private static void AssertSameLines(
        IReadOnlyList<string> expectedLines,
        IReadOnlyList<string> actualLines,
        string observationDescription,
        string fieldName)
    {
        Assert.True(
            expectedLines.Count == actualLines.Count,
            $"'{observationDescription}': {fieldName} has {actualLines.Count} line(s), expected {expectedLines.Count}.");

        for (int lineIndex = 0; lineIndex < expectedLines.Count; lineIndex++)
        {
            Assert.True(
                expectedLines[lineIndex] == actualLines[lineIndex],
                $"'{observationDescription}': {fieldName} line {lineIndex} is \"{actualLines[lineIndex]}\", expected \"{expectedLines[lineIndex]}\".");
        }
    }

    private static DnsObservation CreateSecuredObservation()
    {
        return CreateObservationWithInternet(CreateFullyEncryptedEthernet());
    }

    /// <summary>Quad9 with encryption set up for every server, but unencrypted fallback allowed.</summary>
    private static DnsObservation CreateFallbackObservation()
    {
        return CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers, allowsFallbackToPlaintext: true)));
    }

    /// <summary>The usual home setup: the router is the DNS server and nothing is encrypted.</summary>
    private static DnsObservation CreateRouterObservation()
    {
        return CreateObservationWithInternet(CreateEthernet(ipv4DnsServers: [RouterAddress]));
    }

    /// <summary>A fully encrypted Ethernet connection next to a VPN whose own DNS is not encrypted.</summary>
    private static DnsObservation CreateVpnObservation()
    {
        return CreateObservationWithInternet(
            CreateFullyEncryptedEthernet(),
            CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress]));
    }

    private static DnsObservation CreateUnreadableObservation()
    {
        return CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: Quad9Ipv4Servers,
                dnsOverHttpsServerSettings: CreateExplicitTemplateSettings(Quad9Ipv4Servers),
                ipv4DnsServerSource: DnsServerSource.Unknown));
    }

    /// <summary>
    /// A router address whose encryption setting relies on Windows' own known-server list,
    /// which DNS Guardian cannot confirm for a server it does not recognize.
    /// </summary>
    private static DnsObservation CreateEncryptionNotConfirmedObservation()
    {
        return CreateObservationWithInternet(
            CreateEthernet(
                ipv4DnsServers: [RouterAddress],
                dnsOverHttpsServerSettings: CreateKnownServerSettings([RouterAddress])));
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
        DnsServerSource ipv4DnsServerSource = DnsServerSource.AutomaticFromNetwork)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.HardwareEthernet,
            displayName: EthernetName,
            ipv4DnsServers: ipv4DnsServers,
            ipv6DnsServers: ipv6DnsServers,
            dnsOverHttpsServerSettings: dnsOverHttpsServerSettings,
            ipv4DnsServerSource: ipv4DnsServerSource);
    }

    /// <summary>An active software adapter, as a VPN client, Hyper-V, or WSL creates.</summary>
    private static NetworkAdapterDnsConfiguration CreateVirtualAdapter(
        IReadOnlyList<IPAddress>? ipv4DnsServers = null,
        IReadOnlyList<DnsOverHttpsServerSetting>? dnsOverHttpsServerSettings = null)
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: VpnName,
            ipv4DnsServers: ipv4DnsServers,
            dnsOverHttpsServerSettings: dnsOverHttpsServerSettings);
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
    private static List<DnsOverHttpsServerSetting> CreateKnownServerSettings(IReadOnlyList<IPAddress> serverAddresses)
    {
        return serverAddresses
            .Select(serverAddress => new DnsOverHttpsServerSetting(
                serverAddress,
                DnsOverHttpsTemplate: null,
                UsesWindowsKnownServerTemplate: true,
                AllowsFallbackToPlaintext: false))
            .ToList();
    }

    /// <summary>
    /// A spread of observations that reaches all four states and every kind of finding the
    /// evaluator can raise.
    /// </summary>
    private static Dictionary<string, DnsObservation> CreateVariedObservations()
    {
        return new Dictionary<string, DnsObservation>
        {
            ["Quad9 fully encrypted"] = CreateSecuredObservation(),
            ["unrecognized provider fully encrypted"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: [UnrecognizedProviderAddress],
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([UnrecognizedProviderAddress], UnrecognizedProviderDnsOverHttpsTemplate))),
            ["policy requires DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Required,
                CreateFullyEncryptedEthernet()),
            ["fallback allowed"] = CreateFallbackObservation(),
            ["router DNS"] = CreateRouterObservation(),
            ["router DNS, noticed through a DNS configuration change"] = CreateRouterObservation() with
            {
                Trigger = ObservationTrigger.DnsConfigurationChangeSignal,
            },
            ["router and an unrecognized public server on Wi-Fi"] = CreateObservationWithInternet(
                TestAdapters.Create(
                    isOperational: true,
                    HardwareWifi,
                    displayName: WifiName,
                    ipv4DnsServers: [RouterAddress, UnrecognizedProviderAddress])),
            ["fallback on one server and no encryption on another"] = CreateObservationWithInternet(
                CreateEthernet(
                    ipv4DnsServers: Quad9Ipv4Servers,
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([Quad9PrimaryIpv4], allowsFallbackToPlaintext: true))),
            ["encryption could not be confirmed"] = CreateEncryptionNotConfirmedObservation(),
            ["settings unreadable"] = CreateUnreadableObservation(),
            ["no DNS servers"] = CreateObservationWithInternet(CreateEthernet()),
            ["no adapters"] = CreateObservationWithInternet(),
            ["VPN with unencrypted DNS"] = CreateVpnObservation(),
            ["VPN with fallback allowed"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                CreateVirtualAdapter(
                    ipv4DnsServers: [CloudflarePrimaryIpv4],
                    dnsOverHttpsServerSettings: CreateExplicitTemplateSettings([CloudflarePrimaryIpv4], CloudflareDnsOverHttpsTemplate, allowsFallbackToPlaintext: true))),
            ["tethered phone with unencrypted DNS"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                TestAdapters.Create(isOperational: true, HardwareMobileBroadband, displayName: "Cellular", ipv4DnsServers: [VpnDnsAddress])),
            ["unclassified adapter with unencrypted DNS"] = CreateObservationWithInternet(
                CreateFullyEncryptedEthernet(),
                TestAdapters.Create(isOperational: true, hardwareFacts: null, displayName: UnclassifiedAdapterName, ipv4DnsServers: [VpnDnsAddress])),
            ["policy forbids DNS over HTTPS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Prohibited,
                CreateFullyEncryptedEthernet()),
            ["policy forbids DNS over HTTPS and router DNS"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.Prohibited,
                CreateEthernet(ipv4DnsServers: [RouterAddress])),
            ["policy not understood"] = CreateObservation(
                WindowsConnectivityLevel.InternetAccess,
                DnsOverHttpsSystemPolicy.NotUnderstood,
                CreateFullyEncryptedEthernet()),
            ["no network connection"] = CreateObservation(
                WindowsConnectivityLevel.None,
                DnsOverHttpsSystemPolicy.NotConfigured,
                CreateEthernet(ipv4DnsServers: [RouterAddress])),
            ["local network only"] = CreateObservation(
                WindowsConnectivityLevel.LocalAccess,
                DnsOverHttpsSystemPolicy.NotConfigured,
                CreateFullyEncryptedEthernet()),
            ["limited Internet, as on guest Wi-Fi"] = CreateObservation(
                WindowsConnectivityLevel.ConstrainedInternetAccess,
                DnsOverHttpsSystemPolicy.NotConfigured,
                CreateEthernet(ipv4DnsServers: [RouterAddress]),
                CreateVirtualAdapter(ipv4DnsServers: [VpnDnsAddress])),
        };
    }
}
