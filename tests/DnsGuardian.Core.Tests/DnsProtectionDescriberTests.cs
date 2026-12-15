using System.Net;
using DnsGuardian.Core.Evaluation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The wording rules these tests protect: the app says whether DNS is secured and by whom;
/// it does not speak of policies; a provider it does not recognize is never called unsafe;
/// and losing connectivity is not described as a security incident.
/// </summary>
public sealed class DnsProtectionDescriberTests
{
    private const string Quad9Name = "Quad9";
    private const string CloudflareName = "Cloudflare";
    private const string EthernetName = "Ethernet";

    /// <summary>The text returned for a finding kind the describer has no sentence for.</summary>
    private const string GenericFindingDescription = "A check could not be completed.";

    private static readonly IPAddress Quad9Address = IPAddress.Parse("9.9.9.9");
    private static readonly IPAddress UnrecognizedProviderAddress = IPAddress.Parse("194.242.2.2");
    private static readonly IPAddress SecondUnrecognizedProviderAddress = IPAddress.Parse("194.242.2.3");

    private static readonly DateTimeOffset EvaluationTime = new(2026, 3, 14, 9, 26, 53, TimeSpan.Zero);

    private static readonly string[] WordsThatCallAProviderUnsafe =
        ["unsafe", "malicious", "suspicious", "dangerous", "untrusted", "risk", "warning"];

    private static readonly string[] AlarmistWords = ["unsafe", "danger", "attack", "risk"];

    // ---- State names ----------------------------------------------------------------

    [Theory]
    [InlineData(DnsProtectionState.DnsSecured, "DNS Secured")]
    [InlineData(DnsProtectionState.DnsPartlySecured, "DNS Partly Secured")]
    [InlineData(DnsProtectionState.DnsNotSecured, "DNS Not Secured")]
    [InlineData(DnsProtectionState.NoInternet, "No Internet")]
    public void EachState_HasExactlyTheNameTheProductDefines(DnsProtectionState state, string expectedStateName)
    {
        Assert.Equal(expectedStateName, DnsProtectionDescriber.DescribeState(state));
    }

    [Fact]
    public void EveryState_HasItsOwnName()
    {
        string[] stateNames = Enum.GetValues<DnsProtectionState>().Select(DnsProtectionDescriber.DescribeState).ToArray();

        Assert.Equal(stateNames.Length, stateNames.Distinct().Count());
    }

    // ---- Summaries ------------------------------------------------------------------

    [Fact]
    public void SecuredSummary_NamesTheProvider()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(CreateSecuredEvaluation(providerNames: [Quad9Name]));

        Assert.Equal("Your DNS lookups are set to be encrypted, and are provided by Quad9.", summary);
    }

    [Fact]
    public void SecuredSummary_JoinsTwoProvidersWithAnd()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(CreateSecuredEvaluation(providerNames: [Quad9Name, CloudflareName]));

        Assert.Contains("Quad9 and Cloudflare", summary);
    }

    [Fact]
    public void SecuredSummary_SeparatesThreeProvidersWithCommasAndAFinalAnd()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(
            CreateSecuredEvaluation(providerNames: [Quad9Name, CloudflareName, "Google Public DNS"]));

        Assert.Contains("Quad9, Cloudflare and Google Public DNS", summary);
    }

    [Fact]
    public void SecuredSummary_DescribesAnUnrecognizedProviderByItsAddress()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(
            CreateSecuredEvaluation(unrecognizedServerAddresses: [UnrecognizedProviderAddress]));

        Assert.Contains("194.242.2.2", summary);
        Assert.Contains("a provider DNS Guardian does not recognize", summary);
    }

    [Fact]
    public void SecuredSummary_DoesNotCallAnUnrecognizedProviderUnsafe()
    {
        DnsProtectionEvaluation[] evaluationsWithUnrecognizedProviders =
        [
            CreateSecuredEvaluation(unrecognizedServerAddresses: [UnrecognizedProviderAddress]),
            CreateSecuredEvaluation(unrecognizedServerAddresses: [UnrecognizedProviderAddress, SecondUnrecognizedProviderAddress]),
            CreateSecuredEvaluation(providerNames: [Quad9Name], unrecognizedServerAddresses: [UnrecognizedProviderAddress]),
        ];

        foreach (DnsProtectionEvaluation evaluation in evaluationsWithUnrecognizedProviders)
        {
            string summary = DnsProtectionDescriber.DescribeSummary(evaluation);

            AssertContainsNoneOf(WordsThatCallAProviderUnsafe, summary);
        }
    }

    [Fact]
    public void SecuredSummary_ListsEveryUnrecognizedAddress()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(
            CreateSecuredEvaluation(unrecognizedServerAddresses: [UnrecognizedProviderAddress, SecondUnrecognizedProviderAddress]));

        Assert.Contains("providers DNS Guardian does not recognize (194.242.2.2, 194.242.2.3)", summary);
    }

    [Fact]
    public void SecuredSummary_NamesRecognizedProvidersBeforeUnrecognizedOnes()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(
            CreateSecuredEvaluation(providerNames: [Quad9Name], unrecognizedServerAddresses: [UnrecognizedProviderAddress]));

        Assert.Contains("Quad9 and a provider DNS Guardian does not recognize (194.242.2.2)", summary);
    }

    [Fact]
    public void PartlySecuredSummary_SaysPotentiallyUnsafe_AndMentionsFallingBackToUnencryptedDns()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(CreatePartlySecuredEvaluation(providerNames: [Quad9Name]));

        Assert.Contains("Not fully private", summary);
        Assert.Contains("fall back to unencrypted DNS", summary);
    }

    [Fact]
    public void PartlySecuredSummary_StillNamesTheProvider()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(CreatePartlySecuredEvaluation(providerNames: [Quad9Name]));

        Assert.Contains("provided by Quad9", summary);
    }

    [Fact]
    public void NotSecuredSummary_SaysLookupsAreNotSetToBeEncrypted()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(CreateNotSecuredEvaluation(ProtectionFindingKind.EncryptionNotConfigured));

        Assert.Contains("not set to be encrypted", summary);
    }

    [Theory]
    [InlineData(ProtectionFindingKind.WindowsReportsNoInternet)]
    [InlineData(ProtectionFindingKind.WindowsReportsLimitedInternet)]
    public void NoInternetSummaryAndFindings_AreNotAlarmist(ProtectionFindingKind connectivityFindingKind)
    {
        // Losing the connection, or meeting a sign-in page, is not a security incident.
        DnsProtectionEvaluation evaluation = CreateNoInternetEvaluation(connectivityFindingKind);

        AssertContainsNoneOf(AlarmistWords, DnsProtectionDescriber.DescribeSummary(evaluation));
        AssertContainsNoneOf(AlarmistWords, DnsProtectionDescriber.DescribeFindings(evaluation));
        AssertContainsNoneOf(AlarmistWords, DnsProtectionDescriber.DescribeForTooltip(evaluation));
    }

    [Fact]
    public void NoInternetSummary_SaysDnsIsNotBeingChecked()
    {
        string summary = DnsProtectionDescriber.DescribeSummary(CreateNoInternetEvaluation(ProtectionFindingKind.WindowsReportsNoInternet));

        Assert.Contains("Windows does not report normal Internet access", summary);
        Assert.Contains("not being checked", summary);
    }

    // ---- The word "policy" ----------------------------------------------------------

    [Fact]
    public void NoStateNameSummaryOrTooltip_SpeaksOfAPolicy()
    {
        DnsProtectionEvaluation[] oneEvaluationPerState =
        [
            CreateSecuredEvaluation(providerNames: [Quad9Name]),
            CreateSecuredEvaluation(unrecognizedServerAddresses: [UnrecognizedProviderAddress]),
            CreatePartlySecuredEvaluation(providerNames: [Quad9Name]),
            CreateNotSecuredEvaluation(ProtectionFindingKind.EncryptionNotConfigured),
            CreateNoInternetEvaluation(ProtectionFindingKind.WindowsReportsNoInternet),
        ];

        foreach (DnsProtectionState state in Enum.GetValues<DnsProtectionState>())
        {
            Assert.DoesNotContain("policy", DnsProtectionDescriber.DescribeState(state), StringComparison.OrdinalIgnoreCase);
        }

        foreach (DnsProtectionEvaluation evaluation in oneEvaluationPerState)
        {
            Assert.DoesNotContain("policy", DnsProtectionDescriber.DescribeSummary(evaluation), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("policy", DnsProtectionDescriber.DescribeForTooltip(evaluation), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void OnlyTheTwoWindowsPolicyFindings_SpeakOfAPolicy()
    {
        // "Policy" here means the Windows setting an organization or administrator makes.
        // The app has no policies of its own to speak of.
        ProtectionFindingKind[] findingKindsAboutAWindowsPolicy =
        [
            ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps,
            ProtectionFindingKind.SystemPolicyNotUnderstood,
        ];

        foreach (ProtectionFindingKind findingKind in Enum.GetValues<ProtectionFindingKind>())
        {
            string description = DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(findingKind, EthernetName, Quad9Address));

            bool speaksOfAPolicy = description.Contains("policy", StringComparison.OrdinalIgnoreCase);
            bool isAboutAWindowsPolicy = findingKindsAboutAWindowsPolicy.Contains(findingKind);

            Assert.True(speaksOfAPolicy == isAboutAWindowsPolicy, $"{findingKind}: \"{description}\"");
        }
    }

    // ---- Tooltip --------------------------------------------------------------------

    [Fact]
    public void Tooltip_ForSecuredWithOneRecognizedProvider_SaysByWhom()
    {
        string tooltip = DnsProtectionDescriber.DescribeForTooltip(CreateSecuredEvaluation(providerNames: [Quad9Name]));

        Assert.Equal("DNS Guardian: DNS Secured by Quad9", tooltip);
    }

    [Fact]
    public void Tooltip_ForPartlySecuredWithOneRecognizedProvider_SaysByWhom()
    {
        string tooltip = DnsProtectionDescriber.DescribeForTooltip(CreatePartlySecuredEvaluation(providerNames: [Quad9Name]));

        Assert.Equal("DNS Guardian: DNS Partly Secured by Quad9", tooltip);
    }

    [Fact]
    public void Tooltip_ForSeveralProviders_DoesNotSayByWhom()
    {
        string tooltip = DnsProtectionDescriber.DescribeForTooltip(CreateSecuredEvaluation(providerNames: [Quad9Name, CloudflareName]));

        Assert.Equal("DNS Guardian: DNS Secured", tooltip);
    }

    [Fact]
    public void Tooltip_ForAnUnrecognizedProvider_DoesNotSayByWhom()
    {
        string tooltip = DnsProtectionDescriber.DescribeForTooltip(
            CreateSecuredEvaluation(unrecognizedServerAddresses: [UnrecognizedProviderAddress]));

        Assert.Equal("DNS Guardian: DNS Secured", tooltip);
    }

    [Fact]
    public void Tooltip_ForARecognizedProviderNextToAnUnrecognizedOne_DoesNotSayByWhom()
    {
        // Naming only Quad9 would hide that someone else answers lookups too.
        string securedTooltip = DnsProtectionDescriber.DescribeForTooltip(
            CreateSecuredEvaluation(providerNames: [Quad9Name], unrecognizedServerAddresses: [UnrecognizedProviderAddress]));
        string partlySecuredTooltip = DnsProtectionDescriber.DescribeForTooltip(
            CreatePartlySecuredEvaluation(providerNames: [Quad9Name], unrecognizedServerAddresses: [UnrecognizedProviderAddress]));

        Assert.Equal("DNS Guardian: DNS Secured", securedTooltip);
        Assert.Equal("DNS Guardian: DNS Partly Secured", partlySecuredTooltip);
    }

    [Fact]
    public void Tooltip_ForNotSecured_DoesNotSayByWhom_EvenWhenTheProviderIsRecognized()
    {
        // "Not Secured by Quad9" would read as blaming the provider.
        DnsProtectionEvaluation evaluation = CreateNotSecuredEvaluation(ProtectionFindingKind.EncryptionNotConfigured, providerNames: [Quad9Name]);

        Assert.Equal("DNS Guardian: DNS Not Secured", DnsProtectionDescriber.DescribeForTooltip(evaluation));
    }

    [Fact]
    public void Tooltip_ForNoInternet_DoesNotSayByWhom()
    {
        DnsProtectionEvaluation evaluation = CreateNoInternetEvaluation(ProtectionFindingKind.WindowsReportsNoInternet);

        Assert.Equal("DNS Guardian: No Internet", DnsProtectionDescriber.DescribeForTooltip(evaluation));
    }

    // ---- Findings -------------------------------------------------------------------

    [Fact]
    public void EveryFindingKind_HasItsOwnSpecificDescription()
    {
        ProtectionFindingKind[] findingKinds = Enum.GetValues<ProtectionFindingKind>();

        List<string> descriptions = findingKinds
            .Select(findingKind => DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(findingKind, EthernetName, Quad9Address)))
            .ToList();

        Assert.All(descriptions, description => Assert.False(string.IsNullOrWhiteSpace(description)));
        Assert.DoesNotContain(GenericFindingDescription, descriptions);
        Assert.Equal(findingKinds.Length, descriptions.Distinct().Count());
    }

    [Fact]
    public void AFindingKindTheDescriberDoesNotKnow_GetsTheGenericDescription()
    {
        // Confirms the text the test above looks for really is the fallback.
        ProtectionFindingKind undefinedFindingKind = (ProtectionFindingKind)int.MaxValue;

        Assert.Equal(GenericFindingDescription, DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(undefinedFindingKind)));
    }

    [Theory]
    [InlineData(ProtectionFindingKind.EncryptionNotConfigured)]
    [InlineData(ProtectionFindingKind.PlaintextFallbackAllowed)]
    public void AFindingAboutOneServer_NamesTheConnectionAndTheServer(ProtectionFindingKind findingKind)
    {
        string description = DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(findingKind, EthernetName, Quad9Address));

        Assert.StartsWith("Ethernet:", description);
        Assert.Contains("9.9.9.9", description);
    }

    [Theory]
    [InlineData(ProtectionFindingKind.NoDnsServersFound)]
    [InlineData(ProtectionFindingKind.DnsSettingsUnreadable)]
    public void AFindingAboutOneConnection_NamesTheConnection(ProtectionFindingKind findingKind)
    {
        string description = DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(findingKind, "Work VPN"));

        Assert.StartsWith("Work VPN:", description);
    }

    [Theory]
    [InlineData(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, "The VPN or virtual network \"Quad9\" uses")]
    [InlineData(ProtectionFindingKind.OtherConnectionUsesUnencryptedDns, "The other active connection \"Quad9\" uses")]
    [InlineData(ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback, "The connection \"Quad9\" has")]
    public void AFindingAboutAnAdapterDnsGuardianDoesNotManage_IntroducesItsNameByItsKind_InQuotationMarks(ProtectionFindingKind findingKind, string expectedStart)
    {
        // A tunnel can be named like a provider. In a sentence its name must not read as one.
        string description = DnsProtectionDescriber.DescribeFinding(new ProtectionFinding(findingKind, "Quad9"));

        Assert.StartsWith(expectedStart, description, StringComparison.Ordinal);
    }

    [Fact]
    public void AVpnsFinding_SaysWhatWindowsHolds_NotThatItsLookupsAreUnencrypted()
    {
        string description = DnsProtectionDescriber.DescribeFinding(
            new ProtectionFinding(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, "Work VPN"));

        Assert.Contains("Windows holds no encryption setting", description, StringComparison.Ordinal);
        Assert.DoesNotContain("unencrypted", description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnreadableSettings_AreNotDescribedAsUnencrypted()
    {
        // "Could not be read" must not be reported as something DNS Guardian does not know.
        string description = DnsProtectionDescriber.DescribeFinding(
            new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, EthernetName));

        Assert.DoesNotContain("unencrypted", description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("could not be checked", description);
    }

    [Fact]
    public void DescribeFindings_PutsOneFindingOnEachLine_InOrder()
    {
        ProtectionFinding firstFinding = new(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9Address);
        ProtectionFinding secondFinding = new(ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, "Work VPN");
        DnsProtectionEvaluation evaluation = new(
            DnsProtectionState.DnsNotSecured,
            ProviderNames: [Quad9Name],
            UnrecognizedServerAddresses: [],
            [firstFinding, secondFinding],
            EvaluationTime);

        string expectedText =
            DnsProtectionDescriber.DescribeFinding(firstFinding)
            + Environment.NewLine
            + DnsProtectionDescriber.DescribeFinding(secondFinding);

        Assert.Equal(expectedText, DnsProtectionDescriber.DescribeFindings(evaluation));
    }

    [Fact]
    public void DescribeFindings_IsEmptyWhenSecured()
    {
        Assert.Equal(string.Empty, DnsProtectionDescriber.DescribeFindings(CreateSecuredEvaluation(providerNames: [Quad9Name])));
    }

    [Fact]
    public void MissingArguments_AreRejected()
    {
        Assert.Throws<ArgumentNullException>(() => DnsProtectionDescriber.DescribeSummary(null!));
        Assert.Throws<ArgumentNullException>(() => DnsProtectionDescriber.DescribeProviders(null!));
        Assert.Throws<ArgumentNullException>(() => DnsProtectionDescriber.DescribeForTooltip(null!));
        Assert.Throws<ArgumentNullException>(() => DnsProtectionDescriber.DescribeFindings(null!));
        Assert.Throws<ArgumentNullException>(() => DnsProtectionDescriber.DescribeFinding(null!));
    }

    // ---- Helpers --------------------------------------------------------------------

    private static void AssertContainsNoneOf(IEnumerable<string> unwantedWords, string text)
    {
        foreach (string unwantedWord in unwantedWords)
        {
            Assert.DoesNotContain(unwantedWord, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- Providers the status names that DNS Guardian does not set -----------------------

    [Fact]
    public void ProvidersDnsGuardianOffers_GetNoExtraSentence()
    {
        string[] namesInTheList = DnsGuardian.Core.Profiles.DnsProfile.BuiltIn.Select(profile => profile.DisplayName).ToArray();

        Assert.Empty(DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(CreateSecuredEvaluation(["Quad9"]), namesInTheList));
        Assert.Empty(DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(
            CreateSecuredEvaluation([DnsProvider.Quad9WithoutMalwareBlocking.ProviderName]),
            namesInTheList));
    }

    [Fact]
    public void RecognizedProviderDnsGuardianDoesNotSet_IsSaidNotToBeSetByDnsGuardian_WithoutSayingWhoSetIt()
    {
        string sentence = DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(CreateSecuredEvaluation(["AdGuard"]), ["Quad9"]);

        Assert.Equal("AdGuard was not set by DNS Guardian, which sets only Quad9.", sentence);
    }

    [Fact]
    public void SeveralProvidersDnsGuardianDoesNotSet_AreNamedTogether()
    {
        string sentence = DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(
            CreatePartlySecuredEvaluation(["Quad9", "Cloudflare", "Google Public DNS"]),
            ["Quad9"]);

        Assert.Equal("Cloudflare and Google Public DNS were not set by DNS Guardian, which sets only Quad9.", sentence);
    }

    [Fact]
    public void WhenDnsIsNotSecured_NothingIsSaidAboutWhoSetIt_BecauseTheStatusSaysWhoAnswersInstead()
    {
        Assert.Empty(DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(
            CreateNotSecuredEvaluation(ProtectionFindingKind.PlaintextFallbackAllowed, ["Google Public DNS"]),
            ["Quad9"]));
    }

    [Fact]
    public void WithoutInternetAccess_NothingIsSaidAboutWhoSetIt()
    {
        Assert.Empty(DnsProtectionDescriber.DescribeProvidersDnsGuardianDoesNotSet(
            CreateNoInternetEvaluation(ProtectionFindingKind.WindowsReportsNoInternet) with { ProviderNames = ["AdGuard"] },
            ["Quad9"]));
    }

    private static DnsProtectionEvaluation CreateSecuredEvaluation(
        string[]? providerNames = null,
        IPAddress[]? unrecognizedServerAddresses = null)
    {
        return new DnsProtectionEvaluation(
            DnsProtectionState.DnsSecured,
            providerNames ?? [],
            unrecognizedServerAddresses ?? [],
            Findings: [],
            EvaluationTime);
    }

    private static DnsProtectionEvaluation CreatePartlySecuredEvaluation(
        string[]? providerNames = null,
        IPAddress[]? unrecognizedServerAddresses = null)
    {
        return new DnsProtectionEvaluation(
            DnsProtectionState.DnsPartlySecured,
            providerNames ?? [],
            unrecognizedServerAddresses ?? [],
            [new ProtectionFinding(ProtectionFindingKind.PlaintextFallbackAllowed, EthernetName, Quad9Address)],
            EvaluationTime);
    }

    private static DnsProtectionEvaluation CreateNotSecuredEvaluation(
        ProtectionFindingKind findingKind,
        string[]? providerNames = null)
    {
        return new DnsProtectionEvaluation(
            DnsProtectionState.DnsNotSecured,
            providerNames ?? [],
            UnrecognizedServerAddresses: [],
            [new ProtectionFinding(findingKind, EthernetName, Quad9Address)],
            EvaluationTime);
    }

    private static DnsProtectionEvaluation CreateNoInternetEvaluation(ProtectionFindingKind connectivityFindingKind)
    {
        return new DnsProtectionEvaluation(
            DnsProtectionState.NoInternet,
            ProviderNames: [],
            UnrecognizedServerAddresses: [],
            [new ProtectionFinding(connectivityFindingKind)],
            EvaluationTime);
    }
}
