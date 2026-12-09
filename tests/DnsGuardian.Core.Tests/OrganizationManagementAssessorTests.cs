using System.Net;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ManagedEnvironment;
using DnsGuardian.Core.Monitoring;
using DnsGuardian.Core.Observation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect (PRD sections 16 and 17): signs that an organization or a
/// VPN may need DNS left as it is lead to a warning before a change the user asked for;
/// a sign that also appears on personal PCs is never taken as proof; a signal Windows could
/// not report counts for nothing; and neither the assessment nor anything that watches DNS
/// ever changes DNS by itself.
/// </summary>
public sealed class OrganizationManagementAssessorTests
{
    private static readonly ManagedEnvironmentSignals PersonalPc =
        new(DomainJoinState.NotJoined, EntraJoinState.NotJoined, IsEnrolledInDeviceManagement: false, 0, 0, HasPolicyDnsClientSettings: false);

    private static DnsObservation ObserveEthernetOnly(DnsOverHttpsSystemPolicy systemPolicy = DnsOverHttpsSystemPolicy.NotConfigured)
    {
        return MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns()) with { DnsOverHttpsSystemPolicy = systemPolicy };
    }

    private static NetworkAdapterDnsConfiguration CreateVpnAdapter(string dnsServerAddress = "10.8.0.1")
    {
        return TestAdapters.Create(
            isOperational: true,
            TestAdapters.SoftwareEthernet,
            displayName: "Work VPN",
            ipv4DnsServers: [IPAddress.Parse(dnsServerAddress)],
            ipv4DnsServerSource: DnsServerSource.ManuallyConfigured);
    }

    public static TheoryData<ManagedEnvironmentSignals, ManagedEnvironmentFindingKind> SignsOfAnOrganization => new()
    {
        { PersonalPc with { DomainJoinState = DomainJoinState.Joined }, ManagedEnvironmentFindingKind.DomainJoined },
        { PersonalPc with { EntraJoinState = EntraJoinState.DeviceJoined }, ManagedEnvironmentFindingKind.EntraDeviceJoined },
        { PersonalPc with { IsEnrolledInDeviceManagement = true }, ManagedEnvironmentFindingKind.EnrolledInDeviceManagement },
        { PersonalPc with { PolicyNameResolutionRuleCount = 2 }, ManagedEnvironmentFindingKind.PolicyNameResolutionRules },
        { PersonalPc with { HasPolicyDnsClientSettings = true }, ManagedEnvironmentFindingKind.PolicyDnsClientSettings },
    };

    public static TheoryData<ManagedEnvironmentSignals, ManagedEnvironmentFindingKind> SignsThatPersonalPcsAlsoShow => new()
    {
        { PersonalPc with { EntraJoinState = EntraJoinState.WorkAccountRegistered }, ManagedEnvironmentFindingKind.WorkAccountRegistered },
        { PersonalPc with { LocalNameResolutionRuleCount = 3 }, ManagedEnvironmentFindingKind.LocalNameResolutionRules },
    };

    [Fact]
    public void APersonalPcWithoutVpn_ShowsNoIndication_AndGetsNoWarning()
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(PersonalPc, ObserveEthernetOnly());

        Assert.Equal(OrganizationManagementLikelihood.NoIndication, assessment.Likelihood);
        Assert.Empty(assessment.Findings);
        Assert.Null(OrganizationManagementDescriber.ComposeWarningBeforeUsingProvider(assessment, "Quad9"));
    }

    [Theory]
    [MemberData(nameof(SignsOfAnOrganization))]
    public void ASignThatAnOrganizationRunsThePcOrItsDns_MakesItLikely(ManagedEnvironmentSignals signals, ManagedEnvironmentFindingKind expectedFinding)
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(signals, ObserveEthernetOnly());

        Assert.Equal(OrganizationManagementLikelihood.Likely, assessment.Likelihood);
        Assert.Equal([expectedFinding], assessment.Findings);
    }

    [Theory]
    [InlineData(DnsOverHttpsSystemPolicy.Prohibited)]
    [InlineData(DnsOverHttpsSystemPolicy.Allowed)]
    [InlineData(DnsOverHttpsSystemPolicy.Required)]
    [InlineData(DnsOverHttpsSystemPolicy.NotUnderstood)]
    public void ADnsOverHttpsPolicy_MakesItLikely(DnsOverHttpsSystemPolicy systemPolicy)
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(PersonalPc, ObserveEthernetOnly(systemPolicy));

        Assert.Equal(OrganizationManagementLikelihood.Likely, assessment.Likelihood);
        Assert.Equal([ManagedEnvironmentFindingKind.DnsOverHttpsPolicySet], assessment.Findings);
    }

    [Theory]
    [MemberData(nameof(SignsThatPersonalPcsAlsoShow))]
    public void ASignThatPersonalPcsAlsoShow_IsOnlyEverAPossibility(ManagedEnvironmentSignals signals, ManagedEnvironmentFindingKind expectedFinding)
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(signals, ObserveEthernetOnly());

        Assert.Equal(OrganizationManagementLikelihood.Possible, assessment.Likelihood);
        Assert.Equal([expectedFinding], assessment.Findings);
    }

    [Fact]
    public void EverySignThatPersonalPcsAlsoShow_Together_IsStillOnlyAPossibility()
    {
        // PRD section 16: no ambiguous signal is treated as definitive. Several are not either.
        ManagedEnvironmentSignals signals = PersonalPc with { EntraJoinState = EntraJoinState.WorkAccountRegistered, LocalNameResolutionRuleCount = 5 };
        DnsObservation observationWithVpn = MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns(), CreateVpnAdapter());

        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(signals, observationWithVpn);

        Assert.Equal(OrganizationManagementLikelihood.Possible, assessment.Likelihood);
        Assert.Equal(3, assessment.Findings.Count);
    }

    [Fact]
    public void AnActiveVpnWithItsOwnDns_IsAPossibility_AndIsNeverCalledUnsafe()
    {
        DnsObservation observationWithVpn = MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns(), CreateVpnAdapter());

        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(PersonalPc, observationWithVpn);
        string? warning = OrganizationManagementDescriber.ComposeWarningBeforeUsingProvider(assessment, "Quad9");

        Assert.Equal(OrganizationManagementLikelihood.Possible, assessment.Likelihood);
        Assert.Equal([ManagedEnvironmentFindingKind.VpnOrVirtualAdapterWithDns], assessment.Findings);
        Assert.NotNull(warning);
        foreach (string accusation in new[] { "unsafe", "malicious", "suspicious", "dangerous", "hijack" })
        {
            Assert.DoesNotContain(accusation, warning, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void SignalsWindowsCouldNotReport_CountForNothing()
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(ManagedEnvironmentSignals.NothingKnown, ObserveEthernetOnly());

        Assert.Equal(OrganizationManagementLikelihood.NoIndication, assessment.Likelihood);
    }

    [Fact]
    public void SignsOfAnOrganization_AreListedBeforeTheAmbiguousOnes()
    {
        ManagedEnvironmentSignals signals = PersonalPc with { DomainJoinState = DomainJoinState.Joined, LocalNameResolutionRuleCount = 1 };

        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(signals, ObserveEthernetOnly());

        Assert.Equal([ManagedEnvironmentFindingKind.DomainJoined, ManagedEnvironmentFindingKind.LocalNameResolutionRules], assessment.Findings);
    }

    // ---- The warning -----------------------------------------------------------------

    [Fact]
    public void WhenAnOrganizationIsLikely_TheWarningExplainsTheRisk_ListsWhatWasFound_AndSaysHowToGoBack()
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(
            PersonalPc with { DomainJoinState = DomainJoinState.Joined }, ObserveEthernetOnly());

        string? warning = OrganizationManagementDescriber.ComposeWarningBeforeUsingProvider(assessment, "Quad9");

        Assert.NotNull(warning);
        Assert.Contains("Changing to Quad9 could stop those from working", warning, StringComparison.Ordinal);
        Assert.Contains("This PC is joined to an organization's domain.", warning, StringComparison.Ordinal);
        Assert.Contains("Restore previous settings", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCardOnHome_IsShownOnlyWhenSignsWereFound_AndSaysAppearsAndMay()
    {
        OrganizationHomeCard? cardWhenLikely = OrganizationManagementDescriber.DescribeHomeCard(
            OrganizationManagementAssessor.Assess(PersonalPc with { DomainJoinState = DomainJoinState.Joined }, ObserveEthernetOnly()),
            homeOffersUseQuad9: true);
        OrganizationHomeCard? cardWhenPossible = OrganizationManagementDescriber.DescribeHomeCard(
            OrganizationManagementAssessor.Assess(PersonalPc, MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns(), CreateVpnAdapter())),
            homeOffersUseQuad9: true);

        Assert.Null(OrganizationManagementDescriber.DescribeHomeCard(OrganizationManagementAssessor.Assess(PersonalPc, ObserveEthernetOnly()), homeOffersUseQuad9: true));
        Assert.Equal("An organization appears to run this PC", cardWhenLikely?.Title);
        Assert.Equal("It may need this PC's DNS left as it is. Ask your IT administrator before changing it.", cardWhenLikely?.Message);
        Assert.Equal("A VPN, a work account or DNS rules were found", cardWhenPossible?.Title);
        Assert.Equal("They may depend on the current DNS settings. DNS Guardian asks you to confirm before it sets Quad9.", cardWhenPossible?.Message);
    }

    [Fact]
    public void WhenHomeDoesNotOfferUseQuad9_TheWeakerSignsShowNoCard_AndAnOrganizationStillDoes()
    {
        OrganizationManagementAssessment possible = OrganizationManagementAssessor.Assess(
            PersonalPc, MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns(), CreateVpnAdapter()));
        OrganizationManagementAssessment likely = OrganizationManagementAssessor.Assess(
            PersonalPc with { DomainJoinState = DomainJoinState.Joined }, ObserveEthernetOnly());

        Assert.Equal(OrganizationManagementLikelihood.Possible, possible.Likelihood);
        Assert.Null(OrganizationManagementDescriber.DescribeHomeCard(possible, homeOffersUseQuad9: false));
        Assert.Equal(
            "An organization appears to run this PC",
            OrganizationManagementDescriber.DescribeHomeCard(likely, homeOffersUseQuad9: false)?.Title);
    }

    [Fact]
    public void TheWording_SaysAnOrganizationMayManageDns_NeverThatItDoes()
    {
        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(
            PersonalPc with { EntraJoinState = EntraJoinState.DeviceJoined }, ObserveEthernetOnly());

        string summary = OrganizationManagementDescriber.DescribeSummary(assessment);

        Assert.Contains("appears to be", summary, StringComparison.Ordinal);
        Assert.Contains("may be", summary, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryFinding_HasItsOwnDescription()
    {
        List<string> descriptions = Enum.GetValues<ManagedEnvironmentFindingKind>()
            .Select(OrganizationManagementDescriber.DescribeFinding)
            .ToList();

        Assert.Equal(descriptions.Count, descriptions.Distinct().Count());
        Assert.DoesNotContain("Another sign of managed DNS was found.", descriptions);
    }

    // ---- Never automatic (the scenario names of PRD section 31) -------------------------

    [Fact]
    public void CorporateDnsConfiguration_IsNotAutomaticallyReplaced()
    {
        // On a PC an organization runs, everything that watches DNS still only reports.
        // The assessment yields a warning for the user to answer. Watching DNS over a change
        // of the organization's servers yields a history entry and, at most, a notification.
        // Neither result type has a member through which a DNS change could be asked for.
        ManagedEnvironmentSignals organizationPc = PersonalPc with { DomainJoinState = DomainJoinState.Joined, HasPolicyDnsClientSettings = true };
        DnsObservation withOrganizationDns = MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns("10.1.1.10"));
        DnsObservation withOtherOrganizationDns = MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithNetworkDns("10.1.1.11"));

        OrganizationManagementAssessment assessment = OrganizationManagementAssessor.Assess(organizationPc, withOrganizationDns);
        DnsMonitoringStep firstStep = DnsProtectionWatch.Advance(
            DnsMonitoringState.Empty, withOrganizationDns, MonitoringTestData.Evaluate(withOrganizationDns), wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);
        DnsMonitoringStep secondStep = DnsProtectionWatch.Advance(
            firstStep.NewState, withOtherOrganizationDns, MonitoringTestData.Evaluate(withOtherOrganizationDns), wasChangeMadeByDnsGuardian: false, isResultOfUsersOwnChange: false);

        Assert.Equal(OrganizationManagementLikelihood.Likely, assessment.Likelihood);
        Assert.NotNull(OrganizationManagementDescriber.ComposeWarningBeforeUsingProvider(assessment, "Quad9"));
        Assert.Single(secondStep.NewChanges);
        Assert.Null(secondStep.Notification);
    }

    [Fact]
    public void VpnManagedAdapter_IsNotAutomaticallyModified()
    {
        // A VPN adapter is never one of the adapters DNS Guardian changes, whatever its DNS
        // is, and its DNS changing is recorded without being attributed to DNS Guardian.
        NetworkAdapterDnsConfiguration vpnAdapter = CreateVpnAdapter("10.8.0.1");
        DnsObservation observation = MonitoringTestData.ObserveOnline(MonitoringTestData.EthernetWithQuad9(), vpnAdapter);
        DnsObservation observationAfterVpnChange = MonitoringTestData.ObserveOnline(
            MonitoringTestData.EthernetWithQuad9(), vpnAdapter with { EffectiveIpv4DnsServers = [IPAddress.Parse("10.8.0.2")] });

        DriftDetectionResult baseline = DnsConfigurationDriftDetector.FindChanges([], hasObservedBefore: false, observation, wasChangeMadeByDnsGuardian: false);
        DriftDetectionResult afterVpnChange = DnsConfigurationDriftDetector.FindChanges(
            baseline.LastObservedAdapters, hasObservedBefore: true, observationAfterVpnChange, wasChangeMadeByDnsGuardian: true);

        Assert.DoesNotContain(observation.ManagementCandidates, adapter => adapter.Configuration.AdapterId == vpnAdapter.AdapterId);
        Assert.Contains(observation.ActiveVpnOrVirtualAdaptersWithDns, adapter => adapter.Configuration.AdapterId == vpnAdapter.AdapterId);
        Assert.Equal(DnsChangeAttribution.Unknown, Assert.Single(afterVpnChange.Changes).Attribution);
    }
}
