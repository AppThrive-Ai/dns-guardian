using System.Net;

namespace DnsGuardian.Core.Evaluation;

/// <summary>
/// The states the product shows (PRD section 4): four that judge the person's own
/// connections, and <see cref="DnsViaVpn"/>, which judges nothing.
/// </summary>
/// <remarks>
/// The numeric order of the first four is the order of protection, lowest first.
/// <see cref="DnsViaVpn"/> has no place in that order and is never compared with them:
/// it is only ever <see cref="DnsProtectionEvaluation.StateAtTheTop"/>.
/// </remarks>
public enum DnsProtectionState
{
    /// <summary>Windows does not report normal Internet access. Shown gray.</summary>
    NoInternet = 0,

    /// <summary>
    /// Windows reports normal Internet access, but some DNS lookups are sent unencrypted, or
    /// DNS Guardian could not establish that they are not. Shown red.
    /// </summary>
    DnsNotSecured = 1,

    /// <summary>
    /// Encryption is set up for every DNS server, but Windows is allowed to fall back to
    /// unencrypted DNS, so lookups are potentially unsafe. Shown yellow.
    /// </summary>
    DnsPartlySecured = 2,

    /// <summary>
    /// Windows reports normal Internet access and every DNS server is set up for encrypted
    /// lookups with no unencrypted fallback. Shown green.
    /// </summary>
    DnsSecured = 3,

    /// <summary>
    /// Windows asks a VPN or virtual network first for lookups (owner, 2026-12-10,
    /// request 10). Not a verdict: DNS Guardian cannot see inside it. The state of the
    /// person's own connections is still worked out, and shown on their cards. Shown in
    /// a neutral color, with a mark that is not a lock.
    /// </summary>
    DnsViaVpn = 4,

    /// <summary>
    /// A name-resolution rule for every name sends lookups to DNS servers that are not
    /// reached through a VPN or virtual network (owner, 2026-12-10, request 12). Not a
    /// verdict: DNS Guardian cannot see how lookups are handled there. Shown with the
    /// same neutral mark as <see cref="DnsViaVpn"/>, which comes before it.
    /// </summary>
    DnsViaRule = 5,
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

    /// <summary>No encryption is configured for a DNS server.</summary>
    EncryptionNotConfigured = 5,

    /// <summary>Encryption is configured for a DNS server, but Windows may fall back to unencrypted DNS.</summary>
    PlaintextFallbackAllowed = 6,

    /// <summary>
    /// An active VPN or virtual network adapter uses DNS servers for which Windows holds no
    /// encryption setting. Reported for that adapter only; it does not lower the state.
    /// </summary>
    VpnOrVirtualAdapterUsesUnencryptedDns = 7,

    /// <summary>
    /// Another active connection that DNS Guardian does not manage (for example a tethered
    /// phone, or an adapter Windows could not classify) uses DNS servers that are not set up
    /// for encryption.
    /// </summary>
    OtherConnectionUsesUnencryptedDns = 8,

    /// <summary>An adapter DNS Guardian does not manage has encryption set up, but with unencrypted fallback allowed.</summary>
    UnmanagedAdapterAllowsPlaintextFallback = 9,

    /// <summary>A Windows policy setting on this PC forbids DNS over HTTPS, so the encryption settings have no effect.</summary>
    SystemPolicyProhibitsDnsOverHttps = 10,

    /// <summary>A Windows policy setting for DNS over HTTPS has a value DNS Guardian does not recognize.</summary>
    SystemPolicyNotUnderstood = 11,

    /// <summary>
    /// A DNS server has an encryption setting, but DNS Guardian could not confirm that it
    /// leads to encrypted lookups: the DNS-over-HTTPS address is not a valid https address,
    /// or the setting relies on Windows' own known-server list for a server DNS Guardian
    /// does not recognize.
    /// </summary>
    EncryptionCouldNotBeConfirmed = 12,
}

/// <summary>One finding, with the connection and server it concerns when there is one.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="AdapterDisplayName">The connection concerned, or null when the finding is not about one connection.</param>
/// <param name="ServerAddress">The DNS server concerned, or null when the finding is not about one server.</param>
public sealed record ProtectionFinding(
    ProtectionFindingKind Kind,
    string? AdapterDisplayName = null,
    IPAddress? ServerAddress = null)
{
    /// <summary>
    /// The best state possible while this finding stands. Only the two fallback findings
    /// leave lookups encrypted in the normal case, so only they allow Partly Secured.
    /// Everything else, including everything that could not be established, is Not Secured.
    /// </summary>
    public DnsProtectionState BestPossibleState => Kind switch
    {
        ProtectionFindingKind.WindowsReportsNoInternet or ProtectionFindingKind.WindowsReportsLimitedInternet
            => DnsProtectionState.NoInternet,
        ProtectionFindingKind.PlaintextFallbackAllowed or ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback
            => DnsProtectionState.DnsPartlySecured,
        _ => DnsProtectionState.DnsNotSecured,
    };
}

/// <summary>
/// The result of evaluating one observation: one of the four states, who provides DNS when
/// that could be told, and every reason the state is not Secured.
/// </summary>
/// <param name="State">The state to show.</param>
/// <param name="ProviderNames">
/// The recognized providers of the DNS servers on the user's connections and on any other
/// active adapter that counts towards the state, without duplicates. A VPN or virtual
/// network is not among them: see <see cref="VpnOrVirtualAdapterProviderNames"/>.
/// Empty when none was recognized or when DNS was not evaluated.
/// </param>
/// <param name="UnrecognizedServerAddresses">DNS servers on those adapters that belong to no recognized provider.</param>
/// <param name="Findings">Every reason the state is not Secured. Empty exactly when the state is Secured.</param>
/// <param name="EvaluatedAtUtc">When the underlying observation was made.</param>
public sealed record DnsProtectionEvaluation(
    DnsProtectionState State,
    IReadOnlyList<string> ProviderNames,
    IReadOnlyList<IPAddress> UnrecognizedServerAddresses,
    IReadOnlyList<ProtectionFinding> Findings,
    DateTimeOffset EvaluatedAtUtc)
{
    /// <summary>
    /// What was found about each active VPN or virtual network with its own DNS servers,
    /// at most one finding per adapter. Information for that adapter's card: these do not
    /// lower <see cref="State"/> (owner's decision of 2026-12-09). An adapter with required
    /// encryption has no entry.
    /// </summary>
    public IReadOnlyList<ProtectionFinding> VpnOrVirtualAdapterFindings { get; init; } = [];

    /// <summary>The recognized providers of the DNS servers on those adapters, without duplicates.</summary>
    public IReadOnlyList<string> VpnOrVirtualAdapterProviderNames { get; init; } = [];

    /// <summary>
    /// The name of the VPN or virtual network Windows asks first for lookups
    /// (<see cref="Observation.DnsObservation.VpnOrVirtualNetworkAskedFirst"/>), or null
    /// when there is none.
    /// </summary>
    public string? NameOfVpnAskedFirst { get; init; }

    /// <summary>
    /// The state shown at the top of Home, in the notification area and in the window's
    /// title: <see cref="DnsProtectionState.DnsViaVpn"/> while a VPN or virtual network
    /// is asked first, whatever the state of the person's own connections;
    /// <see cref="DnsProtectionState.DnsViaRule"/> while a rule for every name sends
    /// lookups elsewhere; and otherwise <see cref="State"/>. No Internet comes first.
    /// </summary>
    /// <remarks>
    /// <see cref="State"/> stays the verdict on the person's own connections. Everything
    /// that decides something from the state (what is offered, what is compared and
    /// notified) goes by <see cref="State"/>; this one only names what is shown.
    /// </remarks>
    public DnsProtectionState StateAtTheTop =>
        State == DnsProtectionState.NoInternet ? State
        : NameOfVpnAskedFirst is not null ? DnsProtectionState.DnsViaVpn
        : RuleForEveryName is not null ? DnsProtectionState.DnsViaRule
        : State;

    /// <summary>
    /// The name-resolution rule for every name that does not lead to a VPN or virtual
    /// network (<see cref="Observation.DnsObservation.RuleForEveryNameNotThroughAVpn"/>),
    /// or null when there is none.
    /// </summary>
    public Observation.NameResolutionRule? RuleForEveryName { get; init; }
}
