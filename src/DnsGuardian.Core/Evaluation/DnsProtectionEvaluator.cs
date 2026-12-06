using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Evaluation;

/// <summary>
/// Decides which of the three states an observation amounts to (PRD sections 4 and 21).
/// </summary>
/// <remarks>
/// <para>
/// The rule that shapes this class: <em>Secured must be earned</em>. The state is Secured
/// only when no finding at all was raised. Anything missing, unreadable, or not understood
/// raises a finding, so an inconclusive check can never come out as Secured.
/// </para>
/// <para>
/// What is judged is how Windows is configured. Windows offers no way to observe whether an
/// individual lookup was encrypted. The one configuration that guarantees it is DNS over
/// HTTPS with unencrypted fallback not allowed, because Windows then fails a lookup rather
/// than send it unencrypted. That is what the Encryption Required policy demands.
/// </para>
/// <para>Pure: reads its arguments, changes nothing, and has no access to the system.</para>
/// </remarks>
public static class DnsProtectionEvaluator
{
    /// <summary>Judges one observation against one policy.</summary>
    public static DnsProtectionEvaluation Evaluate(DnsObservation observation, SecureDnsPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(policy);

        // Connectivity decides first, and only Windows decides connectivity. Without normal
        // Internet access DNS is not judged at all (AGENTS.md, "Network-change event rule").
        if (!observation.WindowsConnectivityState.HasNormalInternetAccess)
        {
            ProtectionFindingKind connectivityFinding =
                observation.WindowsConnectivityState.ConnectivityLevel == WindowsConnectivityLevel.ConstrainedInternetAccess
                    ? ProtectionFindingKind.WindowsReportsLimitedInternet
                    : ProtectionFindingKind.WindowsReportsNoInternet;

            return new DnsProtectionEvaluation(
                DnsProtectionState.NoInternet,
                policy.PolicyName,
                [new ProtectionFinding(connectivityFinding)],
                observation.ObservedAtUtc);
        }

        List<ProtectionFinding> findings = [];

        AddSystemPolicyFindings(observation.DnsOverHttpsSystemPolicy, findings);

        List<ObservedNetworkAdapter> connections = observation.ManagementCandidates.ToList();
        if (connections.Count == 0)
        {
            findings.Add(new ProtectionFinding(ProtectionFindingKind.NoConnectionToEvaluate));
        }

        foreach (ObservedNetworkAdapter connection in connections)
        {
            AddConnectionFindings(connection, policy, findings);
        }

        // A VPN or virtual adapter with its own DNS servers may be answering lookups instead
        // of the connections above. If those servers do not satisfy the policy the state
        // cannot honestly be Secured. This says nothing against the VPN (PRD section 17).
        foreach (ObservedNetworkAdapter vpnOrVirtualAdapter in observation.ActiveVpnOrVirtualAdaptersWithDns)
        {
            AddUnmanagedAdapterFinding(vpnOrVirtualAdapter, policy, ProtectionFindingKind.VpnOrVirtualAdapterUsesOtherDns, findings);
        }

        // The same holds for any other active adapter with its own DNS servers, including
        // one Windows could not classify. Ignoring it would let an unknown come out as Secured.
        foreach (ObservedNetworkAdapter otherAdapter in observation.OtherActiveAdaptersWithDns)
        {
            AddUnmanagedAdapterFinding(otherAdapter, policy, ProtectionFindingKind.OtherConnectionUsesOtherDns, findings);
        }

        DnsProtectionState state = findings.Count == 0 ? DnsProtectionState.DnsSecured : DnsProtectionState.DnsNotSecured;
        return new DnsProtectionEvaluation(state, policy.PolicyName, findings, observation.ObservedAtUtc);
    }

    /// <summary>
    /// Adds one finding for an adapter DNS Guardian does not manage when its DNS does not
    /// satisfy the policy. The individual server problems are not listed: the user cannot
    /// act on them, and the adapter's owner (a VPN, a phone) decides its DNS.
    /// </summary>
    private static void AddUnmanagedAdapterFinding(
        ObservedNetworkAdapter adapter,
        SecureDnsPolicy policy,
        ProtectionFindingKind findingKindWhenDnsDoesNotSatisfyPolicy,
        List<ProtectionFinding> findings)
    {
        List<ProtectionFinding> adapterFindings = [];
        AddConnectionFindings(adapter, policy, adapterFindings);
        if (adapterFindings.Count == 0)
        {
            return;
        }

        // "Could not be read" must not be reported as "uses other DNS": that would state
        // something DNS Guardian does not know.
        bool wereSettingsUnreadable = adapterFindings.Any(finding => finding.Kind == ProtectionFindingKind.DnsSettingsUnreadable);
        findings.Add(new ProtectionFinding(
            wereSettingsUnreadable ? ProtectionFindingKind.DnsSettingsUnreadable : findingKindWhenDnsDoesNotSatisfyPolicy,
            adapter.Configuration.AdapterDisplayName));
    }

    private static void AddSystemPolicyFindings(DnsOverHttpsSystemPolicy systemPolicy, List<ProtectionFinding> findings)
    {
        if (systemPolicy == DnsOverHttpsSystemPolicy.Prohibited)
        {
            findings.Add(new ProtectionFinding(ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps));
        }
        else if (systemPolicy == DnsOverHttpsSystemPolicy.NotUnderstood)
        {
            findings.Add(new ProtectionFinding(ProtectionFindingKind.SystemPolicyNotUnderstood));
        }
    }

    private static void AddConnectionFindings(ObservedNetworkAdapter connection, SecureDnsPolicy policy, List<ProtectionFinding> findings)
    {
        NetworkAdapterDnsConfiguration configuration = connection.Configuration;
        string adapterName = configuration.AdapterDisplayName;

        // When Windows could not report the settings, the encryption settings are unknown,
        // not absent. Saying "not encrypted" would be a guess, so it is reported as unreadable.
        // An address family with no servers has nothing to judge, so being unable to read
        // its settings matters only when it has servers, or when neither family could be read.
        bool isIpv4Unreadable = configuration.Ipv4DnsServerSource == DnsServerSource.Unknown;
        bool isIpv6Unreadable = configuration.Ipv6DnsServerSource == DnsServerSource.Unknown;
        // The Windows placeholder addresses are not servers anyone configured, so they do
        // not count as servers here either.
        List<ObservedDnsServer> ipv4DnsServers = connection.GetDnsServers(AddressFamily.InterNetwork)
            .Where(server => !server.IsWindowsPlaceholderAddress)
            .ToList();
        List<ObservedDnsServer> ipv6DnsServers = connection.GetDnsServers(AddressFamily.InterNetworkV6)
            .Where(server => !server.IsWindowsPlaceholderAddress)
            .ToList();

        bool areServerSettingsUnreadable =
            (isIpv4Unreadable && ipv4DnsServers.Count > 0)
            || (isIpv6Unreadable && ipv6DnsServers.Count > 0)
            || (isIpv4Unreadable && isIpv6Unreadable);
        if (areServerSettingsUnreadable)
        {
            findings.Add(new ProtectionFinding(ProtectionFindingKind.DnsSettingsUnreadable, adapterName));
            return;
        }

        List<ObservedDnsServer> dnsServers = [.. ipv4DnsServers, .. ipv6DnsServers];

        if (dnsServers.Count == 0)
        {
            findings.Add(new ProtectionFinding(ProtectionFindingKind.NoDnsServersFound, adapterName));
            return;
        }

        // Every server must pass. Windows may send a lookup to any server on the list, so
        // one unapproved or unencrypted server is enough for lookups to leave unprotected.
        foreach (ObservedDnsServer dnsServer in dnsServers)
        {
            ProtectionFindingKind? serverFinding = FindServerProblem(dnsServer.ServerAddress, configuration, policy);
            if (serverFinding is not null)
            {
                findings.Add(new ProtectionFinding(serverFinding.Value, adapterName, dnsServer.ServerAddress));
            }
        }
    }

    private static ProtectionFindingKind? FindServerProblem(IPAddress serverAddress, NetworkAdapterDnsConfiguration configuration, SecureDnsPolicy policy)
    {
        if (!policy.IsApprovedResolver(serverAddress))
        {
            return ProtectionFindingKind.ResolverNotInPolicy;
        }

        List<DnsOverHttpsServerSetting> dnsOverHttpsSettings = configuration.DnsOverHttpsServerSettings
            .Where(setting => setting.ServerAddress.Equals(serverAddress))
            .ToList();

        if (dnsOverHttpsSettings.Count == 0)
        {
            return ProtectionFindingKind.EncryptionNotConfigured;
        }

        // One setting per server is expected. Should Windows ever report more, every one
        // must pass: it is not known which one Windows would apply.
        foreach (DnsOverHttpsServerSetting dnsOverHttpsSetting in dnsOverHttpsSettings)
        {
            ProtectionFindingKind? settingProblem = FindDnsOverHttpsSettingProblem(dnsOverHttpsSetting, policy);
            if (settingProblem is not null)
            {
                return settingProblem;
            }
        }

        return null;
    }

    private static ProtectionFindingKind? FindDnsOverHttpsSettingProblem(DnsOverHttpsServerSetting dnsOverHttpsSetting, SecureDnsPolicy policy)
    {

        // With "use the Windows known-server list" Windows supplies the address itself for a
        // server it knows, and Quad9's servers are on that list. An explicitly configured
        // address must be the policy's own: a different one sends lookups somewhere else.
        // Whenever Windows does report an address, it must be the policy's.
        bool isTemplateThePolicyTemplate =
            string.Equals(dnsOverHttpsSetting.DnsOverHttpsTemplate, policy.DnsOverHttpsTemplate, StringComparison.OrdinalIgnoreCase);
        bool usesPolicyTemplate = dnsOverHttpsSetting.DnsOverHttpsTemplate is null
            ? dnsOverHttpsSetting.UsesWindowsKnownServerTemplate
            : isTemplateThePolicyTemplate;
        if (!usesPolicyTemplate)
        {
            return ProtectionFindingKind.DnsOverHttpsTemplateNotInPolicy;
        }

        if (dnsOverHttpsSetting.AllowsFallbackToPlaintext && policy.EncryptionRequirement == EncryptionRequirement.Required)
        {
            return ProtectionFindingKind.PlaintextFallbackAllowed;
        }

        return null;
    }
}
