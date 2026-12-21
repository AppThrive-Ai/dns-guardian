using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Core.Observation;

/// <summary>
/// Says in plain words how Windows is set to discover an encrypted DNS service on a
/// connection (DDR), and what DNS Guardian can and cannot confirm about it.
/// </summary>
/// <remarks>
/// The words describe a setting. Windows documents no reading that says whether discovery
/// worked, so nothing here may read as a result; the one thing Windows does report is how
/// a lookup DNS Guardian already makes left this PC, and that is said as exactly that.
/// The state of a connection never depends on this setting or on that report (PRD section 6A).
/// </remarks>
public static class DesignatedResolverDiscoveryDescriber
{
    /// <summary>The label of the row on a connection's card on Details.</summary>
    public const string DetailsLabel = "Encrypted DNS discovery";

    /// <summary>The label of the row in a connection's entry on Technical details.</summary>
    public const string TechnicalDetailsLabel = "DDR";

    private const string WhatWindowsDoes =
        "Windows is set to ask this network's DNS server for an encrypted service, and to use it only when that service proves it belongs to the server.";

    // Measured on Windows 11 build 26300 in a disposable guest: with no fallback, 0 of 4 lookups
    // resolved at a DNS server that offers no encrypted service, where all 4 resolved with DDR off.
    private const string WhatHappensWithoutFallback =
        "Where the server offers no encrypted service, lookups fail.";

    // Measured in the same guest: with the connection's setting on, no fallback and the
    // computer-wide setting off, Windows sent no lookups, 0 of 4, even to a server that offers one.
    private const string WhatHappensWithTheComputerWideSettingOff =
        "Windows' computer-wide DDR setting is off, so Windows sends no lookups on this connection: 0 of 4 resolved in a measurement.";

    private const string StillNotSecured = "DNS Guardian still counts this connection as not secured.";

    private const string WhatDnsGuardianCannotConfirm =
        "DNS Guardian cannot see whether this worked or whether any lookup was encrypted, so it still counts this connection as not secured.";

    /// <summary>
    /// The statement for a connection's card on Details, or null when there is nothing to
    /// say: DDR is off or Windows reports none. The caller also says nothing when every
    /// server of the connection already has its own encryption setting, which DDR does not touch.
    /// </summary>
    /// <param name="setting">The connection's DDR setting, or null when Windows reports none.</param>
    /// <param name="isComputerWideSettingOn">Windows' computer-wide DDR setting, or null when it could not be read.</param>
    /// <param name="testLookupTransport">
    /// How Windows reported that the last test lookup left this PC. When it reported
    /// anything, the statement says so and drops the words that DNS Guardian cannot see
    /// how a lookup left; those words stay only where Windows reports nothing.
    /// </param>
    public static string? DescribeForDetails(
        DesignatedResolverDiscoverySetting? setting,
        bool? isComputerWideSettingOn = null,
        LookupTransport testLookupTransport = LookupTransport.NotReported)
    {
        if (setting is not { IsOn: true })
        {
            return null;
        }

        string fallbackSentence = setting.AllowsFallbackToPlaintext
            ? " Windows may also fall back to unencrypted DNS when that service does not answer."
            : isComputerWideSettingOn == false
                ? $" {WhatHappensWithTheComputerWideSettingOff}"
                : $" {WhatHappensWithoutFallback}";
        string? testLookupSentence = LookupTransportDescriber.DescribeOnDiscoveryLine(testLookupTransport);
        string ending = testLookupSentence is null
            ? WhatDnsGuardianCannotConfirm
            : $"{testLookupSentence} One lookup, not every lookup. {StillNotSecured}";
        return $"{WhatWindowsDoes}{fallbackSentence} {ending}";
    }

    /// <summary>The value of the DDR row for one connection on Technical details.</summary>
    /// <param name="setting">The connection's DDR setting, or null when Windows reports none.</param>
    /// <param name="isComputerWideSettingOn">Windows' computer-wide DDR setting, or null when it could not be read.</param>
    public static string DescribeForTechnicalDetails(DesignatedResolverDiscoverySetting? setting, bool? isComputerWideSettingOn = null)
    {
        if (setting is null)
        {
            return "Not reported by this version of Windows.";
        }

        string computerWide = isComputerWideSettingOn switch
        {
            true => " Windows' computer-wide DDR setting is on.",
            false => " Windows' computer-wide DDR setting is off.",
            null => string.Empty,
        };

        if (!setting.IsOn)
        {
            return $"Off.{computerWide}";
        }

        string fallback = setting.AllowsFallbackToPlaintext
            ? "fallback to unencrypted DNS allowed"
            : "no fallback to unencrypted DNS";

        // Measured on Windows 11 build 26300 in a disposable guest: with the connection's setting
        // on, no fallback and the computer-wide setting off, 0 of 4 lookups resolved. It was not
        // measured with fallback allowed, so nothing is claimed there.
        string whatThenHappens = isComputerWideSettingOn == false && !setting.AllowsFallbackToPlaintext
            ? " With the computer-wide setting off, Windows sent no lookups in a measurement: 0 of 4 resolved."
            : string.Empty;
        return $"On, {fallback}.{computerWide}{whatThenHappens} This is Windows' setting. DNS Guardian cannot see whether discovery worked.";
    }
}
