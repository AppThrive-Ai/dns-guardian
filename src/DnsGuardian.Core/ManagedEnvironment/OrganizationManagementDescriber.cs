namespace DnsGuardian.Core.ManagedEnvironment;

/// <summary>The card Home shows when signs of an organization or a VPN were found.</summary>
/// <param name="Title">What was found, in one line.</param>
/// <param name="Message">What it may mean for changing DNS.</param>
public sealed record OrganizationHomeCard(string Title, string Message);

/// <summary>Turns an <see cref="OrganizationManagementAssessment"/> into plain-language text.</summary>
/// <remarks>
/// Wording rules: the text says what was found and what could go wrong. It never says that
/// an organization does manage DNS, only that it may, and it never calls a DNS server or a
/// VPN unsafe (PRD section 17).
/// </remarks>
public static class OrganizationManagementDescriber
{
    /// <summary>One or two sentences for the main page.</summary>
    public static string DescribeSummary(OrganizationManagementAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);

        return assessment.Likelihood switch
        {
            OrganizationManagementLikelihood.Likely =>
                "This PC appears to be run by an organization, or has DNS settings made by policy. Its DNS may be set up for work resources. DNS Guardian will ask you to confirm before it sets Quad9.",
            OrganizationManagementLikelihood.Possible =>
                "A VPN, a work account or DNS rules were found on this PC. They may depend on the current DNS settings. DNS Guardian will ask you to confirm before it sets Quad9.",
            _ => "No sign was found that an organization or a VPN manages DNS on this PC.",
        };
    }

    /// <summary>
    /// The card for Home, or null when Home shows none (docs/ux-brief.md, section 6,
    /// decisions 4 and 24). The card links to the Details page, where every sign is listed.
    /// </summary>
    /// <remarks>
    /// The stronger signs, of an organization running the PC, are shown in every state.
    /// The weaker ones (a VPN, a work account, DNS rules) are common on personal PCs, so
    /// they are shown only when Home offers the change they are about. This decides what
    /// Home shows and nothing else: the Details page lists the signs either way, and the
    /// confirmation before a change does not depend on this card.
    /// </remarks>
    /// <param name="assessment">What the signs found on this PC amount to.</param>
    /// <param name="homeOffersUseQuad9">Whether Home offers <c>Use Quad9</c> now.</param>
    public static OrganizationHomeCard? DescribeHomeCard(OrganizationManagementAssessment assessment, bool homeOffersUseQuad9)
    {
        ArgumentNullException.ThrowIfNull(assessment);

        return assessment.Likelihood switch
        {
            OrganizationManagementLikelihood.Likely => new OrganizationHomeCard(
                "An organization appears to run this PC",
                "It may need this PC's DNS left as it is. Ask your IT administrator before changing it."),
            OrganizationManagementLikelihood.Possible when homeOffersUseQuad9 => new OrganizationHomeCard(
                "A VPN, a work account or DNS rules were found",
                "They may depend on the current DNS settings. DNS Guardian asks you to confirm before it sets Quad9."),
            _ => null,
        };
    }

    /// <summary>Every sign found, one per line. Empty when there is none.</summary>
    public static string DescribeFindings(OrganizationManagementAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        return string.Join(Environment.NewLine, assessment.Findings.Select(DescribeFinding));
    }

    /// <summary>Describes one sign in a sentence.</summary>
    public static string DescribeFinding(ManagedEnvironmentFindingKind finding)
    {
        return finding switch
        {
            ManagedEnvironmentFindingKind.DomainJoined =>
                "This PC is joined to an organization's domain.",
            ManagedEnvironmentFindingKind.EntraDeviceJoined =>
                "This PC is joined to an organization's Microsoft Entra ID.",
            ManagedEnvironmentFindingKind.EnrolledInDeviceManagement =>
                "This PC is enrolled in device management, such as Microsoft Intune.",
            ManagedEnvironmentFindingKind.PolicyNameResolutionRules =>
                "A policy on this PC sends lookups for certain names to certain DNS servers.",
            ManagedEnvironmentFindingKind.PolicyDnsClientSettings =>
                "A policy on this PC sets DNS servers or DNS suffixes.",
            ManagedEnvironmentFindingKind.DnsOverHttpsPolicySet =>
                "A policy on this PC sets how DNS over HTTPS is used.",
            ManagedEnvironmentFindingKind.WorkAccountRegistered =>
                "A work or school account was added to this PC. This is common on personal PCs too.",
            ManagedEnvironmentFindingKind.LocalNameResolutionRules =>
                "Rules on this PC send lookups for certain names to certain DNS servers. VPN products often add such rules.",
            ManagedEnvironmentFindingKind.VpnOrVirtualAdapterWithDns =>
                "A VPN or virtual network with its own DNS servers is active.",
            _ => "Another sign of managed DNS was found.",
        };
    }

    /// <summary>
    /// The text shown before DNS Guardian sets a public DNS provider at the user's request,
    /// or null when no warning is called for.
    /// </summary>
    /// <param name="assessment">The current assessment.</param>
    /// <param name="providerName">The provider the user chose.</param>
    public static string? ComposeWarningBeforeUsingProvider(OrganizationManagementAssessment assessment, string providerName)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);

        if (assessment.Likelihood == OrganizationManagementLikelihood.NoIndication)
        {
            return null;
        }

        string risk = assessment.Likelihood == OrganizationManagementLikelihood.Likely
            ? $"This PC appears to be run by an organization, or has DNS settings made by policy. Organizations often need their own DNS servers so that work websites, file shares and sign-in keep working. Changing to {providerName} could stop those from working, and may be against your organization's rules. If in doubt, ask your IT support first."
            : $"A VPN, a work account or DNS rules were found on this PC. A VPN usually uses its own DNS servers for the names it protects. DNS Guardian changes your Wi-Fi and Ethernet connections only, so lookups that go through the VPN keep using the VPN's DNS, and names that only your VPN or workplace knows could stop working over Wi-Fi or Ethernet.";

        return risk
            + Environment.NewLine + Environment.NewLine
            + "What was found:" + Environment.NewLine
            + DescribeFindings(assessment)
            + Environment.NewLine + Environment.NewLine
            + "Your current settings are saved first, and Restore previous settings puts them back.";
    }
}
