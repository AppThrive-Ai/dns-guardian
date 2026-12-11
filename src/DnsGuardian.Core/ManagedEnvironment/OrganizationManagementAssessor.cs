using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.ManagedEnvironment;

/// <summary>How likely it is that an organization or a VPN needs this PC's DNS left as it is.</summary>
public enum OrganizationManagementLikelihood
{
    /// <summary>Nothing was found that points to it.</summary>
    NoIndication = 0,

    /// <summary>Only signs that also appear on personal PCs were found.</summary>
    Possible = 1,

    /// <summary>A sign was found that an organization runs this PC or sets its DNS.</summary>
    Likely = 2,
}

/// <summary>One sign that an organization or a VPN may manage DNS on this PC.</summary>
public enum ManagedEnvironmentFindingKind
{
    /// <summary>The PC is joined to an Active Directory domain.</summary>
    DomainJoined = 0,

    /// <summary>The PC is joined to Microsoft Entra ID.</summary>
    EntraDeviceJoined = 1,

    /// <summary>The PC is enrolled in device management.</summary>
    EnrolledInDeviceManagement = 2,

    /// <summary>Policy sets name-resolution rules.</summary>
    PolicyNameResolutionRules = 3,

    /// <summary>Policy sets DNS servers or DNS suffixes.</summary>
    PolicyDnsClientSettings = 4,

    /// <summary>Policy sets how DNS over HTTPS is used.</summary>
    DnsOverHttpsPolicySet = 5,

    /// <summary>A work or school account was added to this PC.</summary>
    WorkAccountRegistered = 6,

    /// <summary>Name-resolution rules are set on this PC, not by policy.</summary>
    LocalNameResolutionRules = 7,

    /// <summary>A VPN or virtual network adapter with its own DNS servers is active.</summary>
    VpnOrVirtualAdapterWithDns = 8,
}

/// <summary>The result of weighing the signals.</summary>
/// <param name="Likelihood">The overall assessment.</param>
/// <param name="Findings">Every sign found, strongest first. Empty exactly when there is no indication.</param>
public sealed record OrganizationManagementAssessment(
    OrganizationManagementLikelihood Likelihood,
    IReadOnlyList<ManagedEnvironmentFindingKind> Findings)
{
    /// <summary>No sign of an organization or VPN.</summary>
    public static OrganizationManagementAssessment NoIndication { get; } = new(OrganizationManagementLikelihood.NoIndication, []);
}

/// <summary>
/// Weighs the signs that an organization or a VPN may need this PC's DNS left as it is
/// (PRD sections 16 and 17).
/// </summary>
/// <remarks>
/// <para>
/// The assessment is deliberately conservative in both directions. A sign that also appears
/// on personal PCs (a work account, a VPN, locally set name-resolution rules) never gives
/// more than <see cref="OrganizationManagementLikelihood.Possible"/>, however many of them
/// there are. A signal Windows could not report counts for nothing.
/// </para>
/// <para>
/// The assessment only informs the user before a change they asked for. It never changes
/// DNS, never blocks restoring network DNS, and never calls a DNS server unsafe.
/// </para>
/// </remarks>
public static class OrganizationManagementAssessor
{
    /// <summary>Weighs the signals read from Windows together with what was observed.</summary>
    public static OrganizationManagementAssessment Assess(ManagedEnvironmentSignals signals, DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(signals);
        ArgumentNullException.ThrowIfNull(observation);

        List<ManagedEnvironmentFindingKind> signsOfAnOrganization = [];
        if (signals.DomainJoinState == DomainJoinState.Joined)
        {
            signsOfAnOrganization.Add(ManagedEnvironmentFindingKind.DomainJoined);
        }

        if (signals.EntraJoinState == EntraJoinState.DeviceJoined)
        {
            signsOfAnOrganization.Add(ManagedEnvironmentFindingKind.EntraDeviceJoined);
        }

        if (signals.IsEnrolledInDeviceManagement == true)
        {
            signsOfAnOrganization.Add(ManagedEnvironmentFindingKind.EnrolledInDeviceManagement);
        }

        if (signals.PolicyNameResolutionRuleCount > 0)
        {
            signsOfAnOrganization.Add(ManagedEnvironmentFindingKind.PolicyNameResolutionRules);
        }

        if (signals.HasPolicyDnsClientSettings)
        {
            signsOfAnOrganization.Add(ManagedEnvironmentFindingKind.PolicyDnsClientSettings);
        }

        if (observation.DnsOverHttpsSystemPolicy != DnsOverHttpsSystemPolicy.NotConfigured)
        {
            signsOfAnOrganization.Add(ManagedEnvironmentFindingKind.DnsOverHttpsPolicySet);
        }

        // These also appear on personal PCs, so they never amount to "likely".
        List<ManagedEnvironmentFindingKind> ambiguousSigns = [];
        if (signals.EntraJoinState == EntraJoinState.WorkAccountRegistered)
        {
            ambiguousSigns.Add(ManagedEnvironmentFindingKind.WorkAccountRegistered);
        }

        // Rules stored under the name Windows gives rules it makes for its own use are
        // not a sign of a VPN or an organization: Windows 11 was seen to hold one on a
        // PC where nobody had set a rule (acceptance run on build 0.1.1143.0), and the
        // card on Home then lost Recommended and every change to Quad9 asked first.
        // Every other local rule counts as before. The two numbers are read a moment
        // apart; if they disagree, the rule counts.
        int rulesWindowsOwnByTheirName = observation.NameResolutionRules.Count(rule => rule.IsWindowsOwnByItsName);
        if (signals.LocalNameResolutionRuleCount > rulesWindowsOwnByTheirName)
        {
            ambiguousSigns.Add(ManagedEnvironmentFindingKind.LocalNameResolutionRules);
        }

        if (observation.ActiveVpnOrVirtualAdaptersWithDns.Any())
        {
            ambiguousSigns.Add(ManagedEnvironmentFindingKind.VpnOrVirtualAdapterWithDns);
        }

        OrganizationManagementLikelihood likelihood =
            signsOfAnOrganization.Count > 0 ? OrganizationManagementLikelihood.Likely
            : ambiguousSigns.Count > 0 ? OrganizationManagementLikelihood.Possible
            : OrganizationManagementLikelihood.NoIndication;

        return new OrganizationManagementAssessment(likelihood, [.. signsOfAnOrganization, .. ambiguousSigns]);
    }
}
