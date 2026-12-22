using DnsGuardian.Core.Evaluation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>Why a notification is shown.</summary>
public enum ProtectionNotificationKind
{
    /// <summary>DNS was secured or partly secured and is now not secured.</summary>
    DnsNoLongerSecured = 0,

    /// <summary>DNS was secured and is now only partly secured.</summary>
    ProtectionReduced = 1,

    /// <summary>The state is better than it was.</summary>
    ProtectionImproved = 2,

    /// <summary>The state is the same, but something other than DNS Guardian changed who provides DNS.</summary>
    DnsProviderChanged = 3,

    /// <summary>A VPN or virtual network with its own DNS servers was seen for the first time. The state did not change.</summary>
    VpnOrVirtualNetworkConnected = 4,

    /// <summary>
    /// A VPN or virtual network connected and Windows now puts its DNS servers first,
    /// ahead of the person's own connection. The person's settings and the state did
    /// not change.
    /// </summary>
    VpnDnsServersComeFirst = 5,

    // 6 was "a VPN is now asked for some names", removed on the owner's word of
    // 2026-12-10. The number is not used again.

    /// <summary>
    /// A VPN or virtual network is no longer asked first, usually because it
    /// disconnected: the person's own connection comes first again. Said whatever
    /// state follows (owner, 2026-12-10).
    /// </summary>
    VpnNoLongerAskedFirst = 7,

    /// <summary>
    /// A name-resolution rule for every name that leads to no VPN appeared, or its DNS
    /// servers changed: every lookup is now sent there first (request 12).
    /// </summary>
    RuleForEveryNameSet = 8,

    /// <summary>That rule is gone: the person's own connection comes first again.</summary>
    RuleForEveryNameGone = 9,

    /// <summary>
    /// A Wi-Fi network this PC had not been on before has normal Internet access and its
    /// DNS is not secured. Said once for that network; it asks nothing and changes nothing.
    /// </summary>
    NewWifiNetworkNotSecured = 10,
}

/// <summary>One notification to show the user.</summary>
/// <param name="Kind">Why it is shown.</param>
/// <param name="Title">The state or event, in a few words.</param>
/// <param name="Message">One or two plain sentences.</param>
public sealed record ProtectionNotification(ProtectionNotificationKind Kind, string Title, string Message);

/// <summary>
/// Decides when the user is notified (PRD sections 14A and 34): only when protection
/// materially changes, never for an unchanged state, and never for loss of connectivity.
/// </summary>
/// <remarks>
/// A notification only informs. It never changes DNS, and selecting it only opens the app.
/// </remarks>
public static class ProtectionNotificationPolicy
{
    /// <summary>
    /// The notification for a Wi-Fi network seen for the first time while DNS is not
    /// secured. Quad9 applies to one Wi-Fi network at a time, so each new network is
    /// where the person may want to choose it.
    /// </summary>
    public static ProtectionNotification DescribeNewWifiNetworkNotSecured()
    {
        return new ProtectionNotification(
            ProtectionNotificationKind.NewWifiNetworkNotSecured,
            DnsProtectionDescriber.DescribeState(DnsProtectionState.DnsNotSecured),
            "You joined a Wi-Fi network DNS Guardian has not seen before, and its DNS is not secured. Secure my DNS would apply to this network only.");
    }

    /// <summary>Decides whether an evaluation made while Windows reports Internet access calls for a notification.</summary>
    /// <param name="lastStateWithInternet">
    /// The state when Windows last reported Internet access, or null when DNS Guardian has
    /// never evaluated DNS on this PC. Loss of connectivity in between is ignored: what
    /// matters is whether protection came back.
    /// </param>
    /// <param name="lastProviderKey">Who provided DNS then (see <see cref="ComposeProviderKey"/>), or null when DNS was not secured.</param>
    /// <param name="lastProviderDescription">The same, in words for the user.</param>
    /// <param name="evaluation">The evaluation now.</param>
    /// <param name="namesOfAdaptersChangedByOthers">
    /// The connections whose DNS configuration was just seen to change, other than by DNS
    /// Guardian itself. Used only to say what changed.
    /// </param>
    /// <param name="haveDnsServersChanged">
    /// True when the DNS server addresses in use differ from those in use at the last state
    /// with Internet access. A provider is only reported as changed when they do: giving a
    /// name to servers already in use is not a change.
    /// </param>
    /// <param name="sentencesAboutChangedConnections">
    /// One sentence for each of those connections that says how its change came about,
    /// as far as the settings show (<see cref="DescribeChangedConnection"/>), or null.
    /// </param>
    /// <param name="namesOfConnectionsSeenForTheFirstTime">
    /// The connections DNS Guardian just saw for the first time. Nothing on such a
    /// connection was changed, so it is not said to have changed: it is called a new
    /// connection (re-check of build 0.1.1110.0). Used only to say what happened.
    /// </param>
    /// <returns>The notification to show, or null to stay quiet.</returns>
    public static ProtectionNotification? Decide(
        DnsProtectionState? lastStateWithInternet,
        string? lastProviderKey,
        string? lastProviderDescription,
        DnsProtectionEvaluation evaluation,
        IReadOnlyList<string> namesOfAdaptersChangedByOthers,
        bool haveDnsServersChanged,
        IReadOnlyList<string>? namesOfConnectionsSeenForTheFirstTime = null,
        IReadOnlyList<string>? sentencesAboutChangedConnections = null)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(namesOfAdaptersChangedByOthers);
        namesOfConnectionsSeenForTheFirstTime ??= [];

        // No Internet access is a connection matter, not a security event, and a first
        // evaluation is not a change.
        if (evaluation.State == DnsProtectionState.NoInternet || lastStateWithInternet is null)
        {
            return null;
        }

        string stateName = DnsProtectionDescriber.DescribeState(evaluation.State);
        string providers = DnsProtectionDescriber.DescribeProviders(evaluation);

        // The title is the state's name, exactly as the window shows it. The body is the
        // cause, when a connection was seen to change other than by DNS Guardian or was
        // seen for the first time, and one fact (docs/ux-brief.md, "Notifications"). It
        // asks nothing of the reader.
        // When the caller knows how each change came about (request 14), its sentences
        // stand in place of the plain "changed".
        string cause = sentencesAboutChangedConnections is { Count: > 0 } ? string.Join(" ", sentencesAboutChangedConnections) + " "
            : namesOfAdaptersChangedByOthers.Count == 0 ? string.Empty
            : $"The DNS settings of {string.Join(" and ", namesOfAdaptersChangedByOthers)} changed. ";
        cause += namesOfConnectionsSeenForTheFirstTime.Count switch
        {
            0 => string.Empty,
            1 => $"{namesOfConnectionsSeenForTheFirstTime[0]} is a new connection. ",
            _ => $"{string.Join(" and ", namesOfConnectionsSeenForTheFirstTime)} are new connections. ",
        };

        if (evaluation.State < lastStateWithInternet)
        {
            return evaluation.State == DnsProtectionState.DnsNotSecured
                ? new ProtectionNotification(
                    ProtectionNotificationKind.DnsNoLongerSecured,
                    stateName,
                    $"{cause}DNS was {(lastStateWithInternet == DnsProtectionState.DnsSecured ? "secured" : "partly secured")} before.")
                : new ProtectionNotification(
                    ProtectionNotificationKind.ProtectionReduced,
                    stateName,
                    $"{cause}Windows may now fall back to unencrypted DNS.");
        }

        if (evaluation.State > lastStateWithInternet)
        {
            return evaluation.State == DnsProtectionState.DnsSecured
                ? new ProtectionNotification(
                    ProtectionNotificationKind.ProtectionImproved,
                    stateName,
                    $"{cause}DNS is provided by {providers}.")
                : new ProtectionNotification(
                    ProtectionNotificationKind.ProtectionImproved,
                    stateName,
                    $"{cause}DNS is provided by {providers}, but Windows may fall back to unencrypted DNS.");
        }

        // Same state. While DNS is not secured there is nothing more to say. While it is
        // secured, a different provider is worth knowing about: the state alone would not
        // show it. The caller does not ask when DNS Guardian itself made the change. The
        // message does not say who did: that is only ever known for DNS Guardian's own
        // completed changes.
        bool isEncrypted = evaluation.State is DnsProtectionState.DnsSecured or DnsProtectionState.DnsPartlySecured;
        if (isEncrypted
            && haveDnsServersChanged
            && lastProviderKey is not null
            && lastProviderKey != ComposeProviderKey(evaluation))
        {
            string before = lastProviderDescription is null ? string.Empty : $" Before, it was {lastProviderDescription}.";
            return new ProtectionNotification(
                ProtectionNotificationKind.DnsProviderChanged,
                "DNS provider changed",
                $"{cause}DNS is now provided by {providers}.{before}");
        }

        return null;
    }

    /// <summary>
    /// The sentence a notification gives for one connection whose DNS settings changed
    /// other than by DNS Guardian: how it came about, as far as the settings show, and
    /// never which program did it.
    /// </summary>
    public static string DescribeChangedConnection(DnsConfigurationChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);

        string name = change.NewConfiguration.AdapterDisplayName;
        string how = DnsConfigurationChangeDescriber.DescribeHowItCameAbout(change);
        const string encryptionSettingChanged = "encryption setting changed ";
        return how.StartsWith("how it changed", StringComparison.Ordinal) ? $"The DNS settings of {name} changed."
            : how.StartsWith(encryptionSettingChanged, StringComparison.Ordinal) ? $"The encryption setting of {name} was changed {how[encryptionSettingChanged.Length..]}."
            : $"The DNS settings of {name} were {how}.";
    }

    /// <summary>
    /// Identifies who provides DNS in an evaluation, independent of the order in which
    /// Windows lists adapters.
    /// </summary>
    public static string ComposeProviderKey(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);

        IEnumerable<string> providerNames = evaluation.ProviderNames.Order(StringComparer.Ordinal);
        IEnumerable<string> serverAddresses = evaluation.UnrecognizedServerAddresses
            .Select(serverAddress => serverAddress.ToString())
            .Order(StringComparer.Ordinal);

        return string.Join("|", providerNames) + "||" + string.Join("|", serverAddresses);
    }
}
