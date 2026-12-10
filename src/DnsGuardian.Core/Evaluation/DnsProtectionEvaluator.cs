using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Evaluation;

/// <summary>
/// Decides which of the four states an observation amounts to, and who provides DNS
/// (PRD sections 4 and 21).
/// </summary>
/// <remarks>
/// <para>
/// The rule that shapes this class: <em>Secured must be earned</em>. The state is Secured
/// only when no finding at all was raised. Anything missing, unreadable, or not understood
/// raises a finding that allows at best Not Secured, so an inconclusive check can never come
/// out as Secured or Partly Secured.
/// </para>
/// <para>
/// One exception, by the owner's decision of 2026-12-09 (PRD sections 4 and 21, revision
/// of that date): the state is the state of the person's own connections. A VPN or
/// virtual network with its own DNS servers is judged by the same rules, but what is
/// found about it is reported apart, in
/// <see cref="DnsProtectionEvaluation.VpnOrVirtualAdapterFindings"/>, and does not lower
/// the state. Lookups to a tunnel's DNS server may be protected by the tunnel itself,
/// which Windows' DNS settings do not show, so "not secured" would say more than is
/// known; and the person cannot act on it here. Any other unmanaged connection, such as
/// a tethered phone or an adapter Windows could not classify, still lowers the state.
/// </para>
/// <para>
/// What is judged is how Windows is configured. Windows offers no way to observe whether an
/// individual lookup was encrypted. The one configuration that guarantees it is DNS over
/// HTTPS with unencrypted fallback not allowed, because Windows then fails a lookup rather
/// than send it unencrypted. That is Secured. With fallback allowed, lookups are normally
/// encrypted but may silently go out unencrypted: that is Partly Secured.
/// </para>
/// <para>
/// Which provider answers does not decide the state. Any provider reached with required
/// encryption is Secured. The provider is named when its addresses are recognized.
/// </para>
/// <para>Pure: reads its arguments, changes nothing, and has no access to the system.</para>
/// </remarks>
public static class DnsProtectionEvaluator
{
    /// <summary>Evaluates one observation.</summary>
    /// <param name="observation">What was read from Windows.</param>
    /// <param name="recognizedProviders">The providers whose addresses can be named.</param>
    public static DnsProtectionEvaluation Evaluate(DnsObservation observation, IReadOnlyList<DnsProvider> recognizedProviders)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(recognizedProviders);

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
                ProviderNames: [],
                UnrecognizedServerAddresses: [],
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

        List<string> providerNames = [];
        List<IPAddress> unrecognizedServerAddresses = [];

        foreach (ObservedNetworkAdapter connection in connections)
        {
            AddConnectionFindings(connection, recognizedProviders, findings);
            IdentifyProviders(connection, recognizedProviders, providerNames, unrecognizedServerAddresses);
        }

        // A VPN or virtual adapter with its own DNS servers is judged by the same rules,
        // and what is found is kept apart: it is shown on that adapter's card and does
        // not lower the state (see the remarks on this class). Its providers are kept
        // apart too, so that "by whom" names who answers on the person's own connections.
        List<ProtectionFinding> vpnOrVirtualAdapterFindings = [];
        List<string> vpnOrVirtualAdapterProviderNames = [];
        List<IPAddress> vpnOrVirtualAdapterUnrecognizedServerAddresses = [];
        foreach (ObservedNetworkAdapter vpnOrVirtualAdapter in observation.ActiveVpnOrVirtualAdaptersWithDns)
        {
            AddUnmanagedAdapterFinding(vpnOrVirtualAdapter, ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns, recognizedProviders, vpnOrVirtualAdapterFindings);
            IdentifyProviders(vpnOrVirtualAdapter, recognizedProviders, vpnOrVirtualAdapterProviderNames, vpnOrVirtualAdapterUnrecognizedServerAddresses);
        }

        // The same holds for any other active adapter with its own DNS servers, including
        // one Windows could not classify. Ignoring it would let an unknown come out as Secured.
        foreach (ObservedNetworkAdapter otherAdapter in observation.OtherActiveAdaptersWithDns)
        {
            AddUnmanagedAdapterFinding(otherAdapter, ProtectionFindingKind.OtherConnectionUsesUnencryptedDns, recognizedProviders, findings);
            IdentifyProviders(otherAdapter, recognizedProviders, providerNames, unrecognizedServerAddresses);
        }

        // The state is the lowest any finding allows. With no findings it is Secured.
        DnsProtectionState state = findings.Count == 0
            ? DnsProtectionState.DnsSecured
            : findings.Min(finding => finding.BestPossibleState);

        return new DnsProtectionEvaluation(state, providerNames, unrecognizedServerAddresses, findings, observation.ObservedAtUtc)
        {
            VpnOrVirtualAdapterFindings = vpnOrVirtualAdapterFindings,
            VpnOrVirtualAdapterProviderNames = vpnOrVirtualAdapterProviderNames,
            NameOfVpnAskedFirst = observation.VpnOrVirtualNetworkAskedFirst?.Configuration.AdapterDisplayName,
            RuleForEveryName = observation.RuleForEveryNameNotThroughAVpn,
        };
    }

    /// <summary>
    /// Adds one finding for an adapter DNS Guardian does not manage when its DNS is not set
    /// up for required encryption. The individual server problems are not listed: the user
    /// cannot act on them, and the adapter's owner (a VPN, a phone) decides its DNS.
    /// </summary>
    private static void AddUnmanagedAdapterFinding(
        ObservedNetworkAdapter adapter,
        ProtectionFindingKind findingKindWhenDnsIsUnencrypted,
        IReadOnlyList<DnsProvider> recognizedProviders,
        List<ProtectionFinding> findings)
    {
        List<ProtectionFinding> adapterFindings = [];
        AddConnectionFindings(adapter, recognizedProviders, adapterFindings);
        if (adapterFindings.Count == 0)
        {
            return;
        }

        // The most serious problem names the finding. "Could not be read" must not be
        // reported as "unencrypted": that would state something DNS Guardian does not know.
        ProtectionFindingKind findingKind;
        if (adapterFindings.Any(finding => finding.Kind == ProtectionFindingKind.DnsSettingsUnreadable))
        {
            findingKind = ProtectionFindingKind.DnsSettingsUnreadable;
        }
        else if (adapterFindings.All(finding => finding.Kind == ProtectionFindingKind.EncryptionCouldNotBeConfirmed))
        {
            findingKind = ProtectionFindingKind.EncryptionCouldNotBeConfirmed;
        }
        else if (adapterFindings.All(finding => finding.Kind == ProtectionFindingKind.PlaintextFallbackAllowed))
        {
            findingKind = ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback;
        }
        else
        {
            findingKind = findingKindWhenDnsIsUnencrypted;
        }

        findings.Add(new ProtectionFinding(findingKind, adapter.Configuration.AdapterDisplayName));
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

    private static void AddConnectionFindings(
        ObservedNetworkAdapter connection,
        IReadOnlyList<DnsProvider> recognizedProviders,
        List<ProtectionFinding> findings)
    {
        NetworkAdapterDnsConfiguration configuration = connection.Configuration;
        string adapterName = configuration.AdapterDisplayName;

        List<ObservedDnsServer> ipv4DnsServers = GetConfiguredDnsServers(connection, AddressFamily.InterNetwork);
        List<ObservedDnsServer> ipv6DnsServers = GetConfiguredDnsServers(connection, AddressFamily.InterNetworkV6);

        // When Windows could not report the settings, the encryption settings are unknown,
        // not absent. Saying "not encrypted" would be a guess, so it is reported as unreadable.
        // An address family with no servers has nothing to judge, so being unable to read
        // its settings matters only when it has servers, or when neither family could be read.
        bool isIpv4Unreadable = configuration.Ipv4DnsServerSource == DnsServerSource.Unknown;
        bool isIpv6Unreadable = configuration.Ipv6DnsServerSource == DnsServerSource.Unknown;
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
        // one unencrypted server is enough for lookups to leave unprotected.
        foreach (ObservedDnsServer dnsServer in dnsServers)
        {
            ProtectionFindingKind? serverFinding = FindServerProblem(dnsServer.ServerAddress, configuration, recognizedProviders);
            if (serverFinding is not null)
            {
                findings.Add(new ProtectionFinding(serverFinding.Value, adapterName, dnsServer.ServerAddress));
            }
        }
    }

    /// <summary>
    /// The DNS servers of one address family, without the Windows placeholder addresses,
    /// which are not servers anyone configured.
    /// </summary>
    private static List<ObservedDnsServer> GetConfiguredDnsServers(ObservedNetworkAdapter adapter, AddressFamily addressFamily)
    {
        return adapter.GetDnsServers(addressFamily)
            .Where(server => !server.IsWindowsPlaceholderAddress)
            .ToList();
    }

    private static ProtectionFindingKind? FindServerProblem(
        IPAddress serverAddress,
        NetworkAdapterDnsConfiguration configuration,
        IReadOnlyList<DnsProvider> recognizedProviders)
    {
        List<DnsOverHttpsServerSetting> dnsOverHttpsSettings = configuration.DnsOverHttpsServerSettings
            .Where(setting => setting.ServerAddress.Equals(serverAddress))
            .ToList();

        if (dnsOverHttpsSettings.Count == 0)
        {
            return ProtectionFindingKind.EncryptionNotConfigured;
        }

        // One setting per server is expected. Should Windows ever report more, every one
        // must pass, because it is not known which one Windows would apply. The more
        // serious problem is looked for first.
        if (dnsOverHttpsSettings.Any(setting => string.IsNullOrWhiteSpace(setting.DnsOverHttpsTemplate) && !setting.UsesWindowsKnownServerTemplate))
        {
            // Neither an address to reach the server through nor Windows' own list: the
            // setting encrypts nothing.
            return ProtectionFindingKind.EncryptionNotConfigured;
        }

        bool isInWindowsKnownServerList = recognizedProviders.Any(provider =>
            provider.IsInWindowsKnownServerList && provider.ServerAddresses.Contains(serverAddress));
        if (dnsOverHttpsSettings.Any(setting => !CanConfirmEncryption(setting, isInWindowsKnownServerList)))
        {
            return ProtectionFindingKind.EncryptionCouldNotBeConfirmed;
        }

        if (dnsOverHttpsSettings.Any(setting => setting.AllowsFallbackToPlaintext))
        {
            return ProtectionFindingKind.PlaintextFallbackAllowed;
        }

        return null;
    }

    /// <summary>
    /// Whether a DNS-over-HTTPS setting can be confirmed to lead to encrypted lookups.
    /// </summary>
    /// <remarks>
    /// A setting that names its DNS-over-HTTPS address is confirmed when that is an absolute
    /// https address. A setting that leaves the address to Windows' own known-server list is
    /// confirmed only for a server of a provider Windows ships settings for: DNS Guardian
    /// does not read that list, so for any other server it cannot tell whether Windows has
    /// an entry at all.
    /// </remarks>
    private static bool CanConfirmEncryption(DnsOverHttpsServerSetting dnsOverHttpsSetting, bool isInWindowsKnownServerList)
    {
        if (string.IsNullOrWhiteSpace(dnsOverHttpsSetting.DnsOverHttpsTemplate))
        {
            return dnsOverHttpsSetting.UsesWindowsKnownServerTemplate && isInWindowsKnownServerList;
        }

        return Uri.TryCreate(dnsOverHttpsSetting.DnsOverHttpsTemplate, UriKind.Absolute, out Uri? templateAddress)
            && templateAddress.Scheme == Uri.UriSchemeHttps;
    }

    /// <summary>
    /// Records who provides each of an adapter's DNS servers. A server counts as a
    /// provider's only when the address is the provider's and, if Windows reports the
    /// DNS-over-HTTPS address in use, that is the provider's too: lookups sent through some
    /// other address go to someone else, whatever the server address suggests.
    /// </summary>
    private static void IdentifyProviders(
        ObservedNetworkAdapter connection,
        IReadOnlyList<DnsProvider> recognizedProviders,
        List<string> providerNames,
        List<IPAddress> unrecognizedServerAddresses)
    {
        IEnumerable<ObservedDnsServer> dnsServers = GetConfiguredDnsServers(connection, AddressFamily.InterNetwork)
            .Concat(GetConfiguredDnsServers(connection, AddressFamily.InterNetworkV6));

        foreach (ObservedDnsServer dnsServer in dnsServers)
        {
            DnsProvider? provider = recognizedProviders.FirstOrDefault(candidate =>
                candidate.ServerAddresses.Contains(dnsServer.ServerAddress)
                && UsesProvidersDnsOverHttpsAddress(dnsServer.ServerAddress, connection.Configuration, candidate));

            if (provider is null)
            {
                if (!unrecognizedServerAddresses.Contains(dnsServer.ServerAddress))
                {
                    unrecognizedServerAddresses.Add(dnsServer.ServerAddress);
                }
            }
            else if (!providerNames.Contains(provider.ProviderName))
            {
                providerNames.Add(provider.ProviderName);
            }
        }
    }

    private static bool UsesProvidersDnsOverHttpsAddress(IPAddress serverAddress, NetworkAdapterDnsConfiguration configuration, DnsProvider provider)
    {
        return configuration.DnsOverHttpsServerSettings
            .Where(setting => setting.ServerAddress.Equals(serverAddress) && setting.DnsOverHttpsTemplate is not null)
            .All(setting => string.Equals(setting.DnsOverHttpsTemplate, provider.DnsOverHttpsTemplate, StringComparison.OrdinalIgnoreCase));
    }
}
