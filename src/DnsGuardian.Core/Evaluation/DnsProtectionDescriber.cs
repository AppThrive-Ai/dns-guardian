namespace DnsGuardian.Core.Evaluation;

/// <summary>
/// Turns an evaluation into the plain-language text the app shows.
/// </summary>
/// <remarks>
/// Wording rules: a state is always given as text, never by color alone. A DNS server that
/// is not in the policy is described as exactly that, never as unsafe or malicious. Loss of
/// connectivity is described as a connection matter, not a security incident.
/// </remarks>
public static class DnsProtectionDescriber
{
    /// <summary>The name of the state, exactly as the product defines it.</summary>
    public static string DescribeState(DnsProtectionState state)
    {
        return state switch
        {
            DnsProtectionState.DnsSecured => "DNS Secured",
            DnsProtectionState.DnsNotSecured => "DNS Not Secured",
            _ => "No Internet",
        };
    }

    /// <summary>One sentence saying what the state means for this evaluation.</summary>
    public static string DescribeSummary(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);

        return evaluation.State switch
        {
            DnsProtectionState.DnsSecured =>
                $"Windows is set to send DNS lookups only to {evaluation.PolicyName}, with the encryption the policy requires.",
            DnsProtectionState.DnsNotSecured =>
                $"Your DNS settings do not meet the {evaluation.PolicyName} policy. The reasons are listed below.",
            _ => "Windows does not report normal Internet access, so DNS is not being checked right now.",
        };
    }

    /// <summary>A short status line for the tray icon's tooltip.</summary>
    public static string DescribeForTooltip(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        return $"DNS Guardian - {DescribeState(evaluation.State)}";
    }

    /// <summary>Every reason the state is not Secured, one per line. Empty when it is Secured.</summary>
    public static string DescribeFindings(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        return string.Join(Environment.NewLine, evaluation.Findings.Select(DescribeFinding));
    }

    /// <summary>Describes one finding in a sentence.</summary>
    public static string DescribeFinding(ProtectionFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        string adapterName = finding.AdapterDisplayName ?? "a connection";
        string serverAddress = finding.ServerAddress?.ToString() ?? "a DNS server";

        return finding.Kind switch
        {
            ProtectionFindingKind.WindowsReportsNoInternet =>
                "Windows reports no Internet connection.",
            ProtectionFindingKind.WindowsReportsLimitedInternet =>
                "Windows reports limited Internet access. This network may require you to sign in first, as guest and hotel Wi-Fi often do.",
            ProtectionFindingKind.NoConnectionToEvaluate =>
                "No active Wi-Fi or Ethernet connection was found to check, so DNS Guardian cannot confirm how DNS is set up.",
            ProtectionFindingKind.NoDnsServersFound =>
                $"{adapterName}: no DNS servers were found to check.",
            ProtectionFindingKind.DnsSettingsUnreadable =>
                $"{adapterName}: Windows did not report this connection's DNS settings, so they could not be checked.",
            ProtectionFindingKind.ResolverNotInPolicy =>
                $"{adapterName}: DNS server {serverAddress} is not one of the policy's servers. That does not mean it is unsafe, only that it is not the service this policy expects.",
            ProtectionFindingKind.EncryptionNotConfigured =>
                $"{adapterName}: no encryption is set up for DNS server {serverAddress}, so lookups to it are sent unencrypted.",
            ProtectionFindingKind.PlaintextFallbackAllowed =>
                $"{adapterName}: DNS over HTTPS is set up for {serverAddress}, but Windows is allowed to fall back to unencrypted DNS.",
            ProtectionFindingKind.DnsOverHttpsTemplateNotInPolicy =>
                $"{adapterName}: DNS over HTTPS for {serverAddress} points to a different address than the policy's.",
            ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns =>
                $"{adapterName}: this VPN or virtual network uses its own DNS servers, which do not meet the policy. Some lookups may go through it. This is common and expected with a work VPN.",
            ProtectionFindingKind.OtherConnectionUsesOtherDns =>
                $"{adapterName}: this other active connection uses DNS servers that do not meet the policy, and some lookups may go through it. DNS Guardian only manages Wi-Fi and Ethernet.",
            ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps =>
                "A Windows policy on this PC turns DNS over HTTPS off, so the encryption settings have no effect. An organization or an administrator sets this policy.",
            ProtectionFindingKind.SystemPolicyNotUnderstood =>
                "A Windows policy for DNS over HTTPS is set to a value DNS Guardian does not recognize, so its effect could not be confirmed.",
            _ => "A check could not be completed.",
        };
    }
}
