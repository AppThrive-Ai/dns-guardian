using System.Net;

namespace DnsGuardian.Core.Evaluation;

/// <summary>The three states the product shows (PRD section 4). There are exactly three.</summary>
public enum DnsProtectionState
{
    /// <summary>Windows does not report normal Internet access.</summary>
    NoInternet = 0,

    /// <summary>
    /// Windows reports normal Internet access, but the DNS configuration does not satisfy
    /// the policy, or DNS Guardian could not establish that it does.
    /// </summary>
    DnsNotSecured = 1,

    /// <summary>Windows reports normal Internet access and the DNS configuration satisfies the policy.</summary>
    DnsSecured = 2,
}

/// <summary>One reason the state is not <see cref="DnsProtectionState.DnsSecured"/>.</summary>
public enum ProtectionFindingKind
{
    /// <summary>Windows reports no connection, or a local network only.</summary>
    WindowsReportsNoInternet = 0,

    /// <summary>Windows reports limited Internet access, as on a network that requires sign-in.</summary>
    WindowsReportsLimitedInternet = 1,

    /// <summary>There is no active Wi-Fi or Ethernet connection to evaluate, so nothing could be established.</summary>
    NoConnectionToEvaluate = 2,

    /// <summary>A connection has no DNS servers that could be evaluated.</summary>
    NoDnsServersFound = 3,

    /// <summary>Windows could not report a connection's DNS settings.</summary>
    DnsSettingsUnreadable = 4,

    /// <summary>A DNS server in use is not one of the policy's servers. This is not a claim that it is harmful.</summary>
    ResolverNotInPolicy = 5,

    /// <summary>No encryption is configured for a DNS server.</summary>
    EncryptionNotConfigured = 6,

    /// <summary>Encryption is configured, but Windows may fall back to unencrypted DNS, which the policy does not allow.</summary>
    PlaintextFallbackAllowed = 7,

    /// <summary>Encryption is configured through a different DNS-over-HTTPS address than the policy's.</summary>
    DnsOverHttpsTemplateNotInPolicy = 8,

    /// <summary>An active VPN or virtual network adapter uses DNS servers that do not satisfy the policy.</summary>
    VpnOrVirtualAdapterUsesOtherDns = 9,

    /// <summary>
    /// Another active connection that DNS Guardian does not manage (for example a tethered
    /// phone, or an adapter Windows could not classify) uses DNS servers that do not satisfy
    /// the policy.
    /// </summary>
    OtherConnectionUsesOtherDns = 12,

    /// <summary>A Windows policy setting on this PC forbids DNS over HTTPS, so the encryption settings have no effect.</summary>
    SystemPolicyProhibitsDnsOverHttps = 10,

    /// <summary>A Windows policy setting for DNS over HTTPS has a value DNS Guardian does not recognize.</summary>
    SystemPolicyNotUnderstood = 11,
}

/// <summary>One finding, with the connection and server it concerns when there is one.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="AdapterDisplayName">The connection concerned, or null when the finding is not about one connection.</param>
/// <param name="ServerAddress">The DNS server concerned, or null when the finding is not about one server.</param>
public sealed record ProtectionFinding(
    ProtectionFindingKind Kind,
    string? AdapterDisplayName = null,
    IPAddress? ServerAddress = null);

/// <summary>
/// The result of judging one observation against a policy: one of the three states, and
/// every reason the state is not Secured.
/// </summary>
/// <param name="State">The state to show.</param>
/// <param name="PolicyName">The policy the configuration was judged against.</param>
/// <param name="Findings">Every reason the state is not Secured. Empty exactly when the state is Secured.</param>
/// <param name="EvaluatedAtUtc">When the underlying observation was made.</param>
public sealed record DnsProtectionEvaluation(
    DnsProtectionState State,
    string PolicyName,
    IReadOnlyList<ProtectionFinding> Findings,
    DateTimeOffset EvaluatedAtUtc);
