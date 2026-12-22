using DnsGuardian.Core.Evaluation;

namespace DnsGuardian.Core.Home;

/// <summary>
/// The one statement Details gives under a connection's DNS servers: what Windows does
/// with them now (lesson C of the Mac app's, as decision 178). Which statement holds depends
/// on who is asked first as much as on the servers themselves, so the first match wins:
/// a VPN asked first, a rule for every name, then the connection's own setting.
/// </summary>
/// <remarks>
/// It restates what Windows holds and detects nothing. Where the setting could not be
/// confirmed it says nothing, because any sentence would claim more than is known.
/// </remarks>
public static class ConnectionDnsStatement
{
    /// <summary>The sentence a sign-in network needs after a setting that encrypts and never falls back, where the setting covers every Wi-Fi network or is not Wi-Fi's.</summary>
    public const string SignInPageMayNotOpen = "On Wi-Fi that asks you to sign in, the sign-in page may then not open. Use Windows Defaults lets you sign in.";

    /// <summary>The same for a Wi-Fi connection set for its network only: other networks keep their own DNS, unless the person set encrypted DNS on them too.</summary>
    public const string SignInPageOfOtherNetworksStillOpens = "This is set for this Wi-Fi network only: other Wi-Fi networks use their own DNS, so their sign-in pages still open unless you set encrypted DNS on them too. If this network asks you to sign in and its page will not open, Use Windows Defaults lets you sign in.";

    /// <summary>What Windows does with a connection set to Quad9 with encryption required.</summary>
    public const string Quad9OnLookupsFailRatherThanFallBack = "Windows sends this connection's lookups to Quad9, encrypted. If Quad9 cannot be reached, lookups fail rather than go out unencrypted.";

    /// <summary>What Windows does with a connection set to Quad9 where fallback is allowed.</summary>
    public const string Quad9WithFallback = "Windows sends this connection's lookups to Quad9, encrypted when it can. If that fails, Windows may send them to these servers unencrypted.";

    /// <summary>What Windows does with servers set without encryption, where Home offers <c>Secure my DNS</c>.</summary>
    public const string UnencryptedUseQuad9Sends = "Windows sends this connection's lookups to these servers, unencrypted. Secure my DNS sends them to Quad9, encrypted, instead.";

    /// <summary>What Windows does with servers set without encryption.</summary>
    public const string Unencrypted = "Windows sends this connection's lookups to these servers, unencrypted.";

    /// <summary>
    /// Servers set without encryption on a connection whose DDR is on: Windows asks them for an
    /// encrypted service, so "sends unencrypted" would be untrue. The offer of <c>Secure my DNS</c> stays.
    /// </summary>
    private static string DescribeWhereWindowsLooksForEncryption(HomeSummary homeSummary, HomeEvidenceRow row, DnsConfiguration.DesignatedResolverDiscoverySetting discovery)
    {
        string whatHappens = discovery.AllowsFallbackToPlaintext
            ? "Windows asks these servers for an encrypted service and uses it only where they offer one. Where they offer none, Windows may send lookups to them unencrypted."
            : row.IsComputerWideDiscoveryOn == false
                ? "Windows is set to ask these servers for an encrypted service, but its computer-wide DDR setting is off, so Windows sends no lookups on this connection."
                : "Windows asks these servers for an encrypted service and uses it only where they offer one. Where they offer none, lookups fail.";
        return homeSummary.OffersUseQuad9 ? $"{whatHappens} Secure my DNS sends them to Quad9, encrypted, instead." : whatHappens;
    }

    /// <summary>The statement for a connection's card on Details, or empty where there is none to make.</summary>
    /// <param name="homeSummary">What Home says about the observation.</param>
    /// <param name="row">The connection's row.</param>
    public static string Describe(HomeSummary homeSummary, HomeEvidenceRow row)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);
        ArgumentNullException.ThrowIfNull(row);

        // A VPN's own card: the tunnel's servers are not what Windows asks for ordinary names.
        if (row.Group != HomeConnectionGroup.WifiAndEthernet
            || row.LineKind is EvidenceLineKind.NotConfirmed or EvidenceLineKind.NotReached)
        {
            return string.Empty;
        }

        HomeEvidenceRow? vpnAskedFirst = homeSummary.EvidenceRows.FirstOrDefault(other => other.LookupsTag == HomeEvidenceRow.AskedFirstTag);
        if (homeSummary.StateAtTheTop == DnsProtectionState.DnsViaVpn && vpnAskedFirst is not null)
        {
            return $"{homeSummary.DescribeVpnOnHome(vpnAskedFirst)} is asked first, before these servers.";
        }

        if (homeSummary.StateAtTheTop == DnsProtectionState.DnsViaRule && homeSummary.WhereTheRuleForEveryNameSends is string whereTheRuleSends)
        {
            return $"A rule for every name is asked first, and it sends lookups to {whereTheRuleSends}, before these servers.";
        }

        bool isQuad9 = row.ProviderLabel.StartsWith("Quad9", StringComparison.Ordinal);
        string signInSentence = row.IsSetForThisWifiNetworkOnly ? SignInPageOfOtherNetworksStillOpens : SignInPageMayNotOpen;
        string whereTheyGo = row.DestinationKind == HomeDestinationKind.DnsProvider ? row.ProviderLabel : "these servers";
        return row.LineKind switch
        {
            EvidenceLineKind.EncryptionRequired when isQuad9 => $"{Quad9OnLookupsFailRatherThanFallBack} {signInSentence}",
            EvidenceLineKind.EncryptionRequired =>
                $"Windows sends this connection's lookups to {whereTheyGo}, encrypted. If {(whereTheyGo == "these servers" ? "they" : whereTheyGo)} cannot be reached, lookups fail rather than go out unencrypted. {signInSentence}",
            EvidenceLineKind.FallbackAllowed when isQuad9 => Quad9WithFallback,
            EvidenceLineKind.FallbackAllowed =>
                $"Windows sends this connection's lookups to {whereTheyGo}, encrypted when it can. If that fails, Windows may send them unencrypted to {(whereTheyGo == "these servers" ? "them" : "these servers")}.",
            EvidenceLineKind.NotEncrypted when row.DiscoveryOnForUnencryptedServers is { } discovery => DescribeWhereWindowsLooksForEncryption(homeSummary, row, discovery),
            EvidenceLineKind.NotEncrypted => homeSummary.OffersUseQuad9 ? UnencryptedUseQuad9Sends : Unencrypted,
            _ => string.Empty,
        };
    }
}
