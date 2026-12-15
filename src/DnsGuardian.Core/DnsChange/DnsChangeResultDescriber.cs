using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Core.DnsChange;

/// <summary>Where a DNS change stands while it runs, in words for the user.</summary>
/// <param name="Title">The step the change is at.</param>
/// <param name="Message">What happens at this step.</param>
public sealed record DnsChangeProgress(string Title, string Message);

/// <summary>
/// Words about a DNS change that need what Windows reports: the names of the connections
/// that were changed, and whether Windows shows the change (docs/ux-brief.md, "Result
/// card"). Reads nothing and changes nothing.
/// </summary>
public static class DnsChangeResultDescriber
{
    /// <summary>Said in place of connection names when they cannot be read.</summary>
    public const string AllManagedConnections = "your Wi-Fi and Ethernet connections";

    /// <summary>Said whenever a result cannot vouch for the settings itself.</summary>
    public const string StateAboveIsWhatWindowsReports = "The state above is what Windows reports now.";

    /// <summary>Shown from the moment a change is asked for until the helper has applied it.</summary>
    public static DnsChangeProgress WaitingForApproval { get; } = new(
        "Waiting for your approval",
        "Windows is asking whether DNS Guardian may change DNS settings. Nothing changes until you approve.");

    /// <summary>
    /// Shown after approval, while the helper watches whether Windows still reports
    /// Internet access. What was set is not repeated here: Home shows, above these
    /// words, the state Windows reports.
    /// </summary>
    public static DnsChangeProgress CheckingInternetStillWorks { get; } = new(
        "Checking that the Internet still works",
        "Less than a minute. If it stops, your previous settings are put back.");

    /// <summary>
    /// The result of setting a provider, checked against what Windows reports afterwards
    /// (PRD section 21: configured is not the same as verified). A change the helper
    /// reported as made is named with the connections Windows shows it on, or, when
    /// Windows does not show it, reported as made but not confirmed. A helper's answer
    /// that the provider was set already is checked in the same way: the card states how
    /// the settings stand, so it rests on what Windows reports to this app and not on the
    /// helper's word alone. Any other result is returned as it is.
    /// </summary>
    /// <param name="changeResult">The result the coordinator returned.</param>
    /// <param name="profile">The profile that was applied.</param>
    /// <param name="observationAfterChange">An observation made after the change.</param>
    public static DnsChangeResult DescribeProfileAfterChange(DnsChangeResult changeResult, DnsProfile profile, DnsObservation observationAfterChange)
    {
        ArgumentNullException.ThrowIfNull(changeResult);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(observationAfterChange);

        if (changeResult.Outcome is not (DnsChangeOutcome.Completed or DnsChangeOutcome.NoChangeNeeded))
        {
            return changeResult;
        }

        string? verificationProblem = DnsChangeCoordinator.FindProfileVerificationProblem(observationAfterChange, profile);
        if (changeResult.Outcome == DnsChangeOutcome.NoChangeNeeded)
        {
            return verificationProblem is null
                ? changeResult
                : changeResult with
                {
                    Severity = DnsChangeResultSeverity.Warning,
                    Title = $"Nothing was changed, but {profile.DisplayName} could not be confirmed",
                    Message = verificationProblem,
                };
        }

        return verificationProblem is null
            ? changeResult with { Title = $"{profile.DisplayName} is set on {DescribeConnections(observationAfterChange)}" }
            : changeResult with
            {
                Severity = DnsChangeResultSeverity.Warning,
                Title = "The change was made, but could not be confirmed",
                Message = verificationProblem,
            };
    }

    /// <summary>What a kept change's card says before Quad9's own test has answered.</summary>
    public const string KeptChangeStartsWith = "Internet access works.";

    /// <summary>
    /// The words of a kept change's card once Quad9's test has answered (docs/product-decisions.md,
    /// plain words on Home). Home does not name the protocol: when Quad9 received the
    /// lookup encrypted, whichever way, the first sentence says so in plain words and
    /// the protocol stays on Details. Any other answer is added as the test words it.
    /// </summary>
    /// <param name="keptMessage">The card's words before the test answered.</param>
    /// <param name="quad9Report">What Quad9's test found.</param>
    public static string DescribeKeptChangeAfterQuad9Test(string keptMessage, Quad9TestReport quad9Report)
    {
        ArgumentNullException.ThrowIfNull(keptMessage);
        ArgumentNullException.ThrowIfNull(quad9Report);

        bool didQuad9ReceiveItEncrypted = quad9Report.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt;
        if (!didQuad9ReceiveItEncrypted || !keptMessage.StartsWith(KeptChangeStartsWith, StringComparison.Ordinal))
        {
            return $"{keptMessage} {quad9Report.Sentence}".Trim();
        }

        string message = "Quad9 answered, encrypted, and Internet access works." + keptMessage[KeptChangeStartsWith.Length..];
        return quad9Report.Sentence.Contains(Quad9ProtocolTest.EncryptedOnTheWaySentence, StringComparison.Ordinal)
            ? $"{message} {Quad9ProtocolTest.EncryptedOnTheWaySentence}"
            : message;
    }

    /// <summary>
    /// The names of the connections DNS Guardian changes, such as "Wi-Fi" or "Wi-Fi and
    /// Ethernet", or <see cref="AllManagedConnections"/> when Windows reports none.
    /// </summary>
    public static string DescribeConnections(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<string> connectionNames = observation.ManagementCandidates
            .Select(connection => connection.Configuration.AdapterDisplayName)
            .ToList();

        return connectionNames.Count switch
        {
            0 => AllManagedConnections,
            1 => connectionNames[0],
            _ => $"{string.Join(", ", connectionNames.Take(connectionNames.Count - 1))} and {connectionNames[^1]}",
        };
    }
}
