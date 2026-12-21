using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Observation;

/// <summary>
/// Says in plain words how Windows is set to discover an encrypted DNS service on a
/// connection (DDR), and what DNS Guardian can and cannot confirm about it.
/// </summary>
/// <remarks>
/// The words describe a setting. Windows documents no reading that says whether discovery
/// worked or whether a lookup was encrypted, so nothing here may read as a result, and the
/// state of a connection never depends on this setting (PRD section 6A).
/// </remarks>
public static class DesignatedResolverDiscoveryDescriber
{
    /// <summary>The label of the row on a connection's card on Details.</summary>
    public const string DetailsLabel = "Encrypted DNS discovery";

    /// <summary>The label of the row in a connection's entry on Technical details.</summary>
    public const string TechnicalDetailsLabel = "DDR";

    private const string WhatWindowsDoes =
        "Windows is set to ask this network's DNS server for an encrypted service, and to use it only when that service proves it belongs to the server.";

    private const string WhatDnsGuardianCannotConfirm =
        "DNS Guardian cannot see whether this worked or whether any lookup was encrypted, so it still counts this connection as not secured.";

    /// <summary>
    /// The statement for a connection's card on Details, or null when there is nothing to
    /// say: DDR is off, Windows reports none, or every server of the connection already
    /// has its own encryption setting, which DDR does not touch.
    /// </summary>
    /// <param name="setting">The connection's DDR setting, or null when Windows reports none.</param>
    /// <param name="hasUnencryptedServer">True when at least one of the connection's DNS servers has no encryption setting.</param>
    public static string? DescribeForDetails(DesignatedResolverDiscoverySetting? setting, bool hasUnencryptedServer)
    {
        if (setting is not { IsOn: true } || !hasUnencryptedServer)
        {
            return null;
        }

        string fallbackSentence = setting.AllowsFallbackToPlaintext
            ? " Windows may also fall back to unencrypted DNS when that service does not answer."
            : string.Empty;
        return $"{WhatWindowsDoes}{fallbackSentence} {WhatDnsGuardianCannotConfirm}";
    }

    /// <summary>The value of the DDR row for one connection on Technical details.</summary>
    public static string DescribeForTechnicalDetails(DesignatedResolverDiscoverySetting? setting)
    {
        if (setting is null)
        {
            return "Not reported by this version of Windows.";
        }

        if (!setting.IsOn)
        {
            return "Off.";
        }

        string fallback = setting.AllowsFallbackToPlaintext
            ? "fallback to unencrypted DNS allowed"
            : "no fallback to unencrypted DNS";
        return $"On, {fallback}. This is Windows' setting. DNS Guardian cannot see whether discovery worked.";
    }
}
