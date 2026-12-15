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
    public const string StateAboveIsWhatWindowsReports = "The state on Home is what Windows reports now.";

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

    /// <summary>The two sentences that end every kept change's words, before and after Quad9's test.</summary>
    private const string KeptChangeSettingsAreSaved = "Your previous settings are saved. This Windows setting stays if DNS Guardian is closed or removed.";

    /// <summary>
    /// What a kept change says until Quad9's own test has answered (decision 171). The
    /// coordinator returns it as the result's message.
    /// </summary>
    public const string KeptChangeWords = "Internet access works. " + KeptChangeSettingsAreSaved;

    /// <summary>
    /// What a kept change says once Quad9's test found that Quad9 received the lookup
    /// encrypted, by whichever protocol: Home does not name it, Details does.
    /// </summary>
    public const string KeptChangeWordsWhenQuad9ReceivedItEncrypted = "Quad9 answered, encrypted, and Internet access works. " + KeptChangeSettingsAreSaved;

    /// <summary>
    /// The words of a kept change once Quad9's test has answered. When Quad9 received
    /// the lookup encrypted they are <see cref="KeptChangeWordsWhenQuad9ReceivedItEncrypted"/>, with
    /// the sentence that says a device on the way encrypted it when the test added one;
    /// any other answer is added after <see cref="KeptChangeWords"/> as the test words it.
    /// </summary>
    /// <param name="quad9Report">What Quad9's test found.</param>
    public static string DescribeKeptChangeAfterQuad9Test(Quad9TestReport quad9Report)
    {
        ArgumentNullException.ThrowIfNull(quad9Report);

        bool didQuad9ReceiveItEncrypted = quad9Report.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt;
        if (!didQuad9ReceiveItEncrypted)
        {
            return $"{KeptChangeWords} {quad9Report.Sentence}";
        }

        return quad9Report.Sentence.Contains(Quad9ProtocolTest.EncryptedOnTheWaySentence, StringComparison.Ordinal)
            ? $"{KeptChangeWordsWhenQuad9ReceivedItEncrypted} {Quad9ProtocolTest.EncryptedOnTheWaySentence}"
            : KeptChangeWordsWhenQuad9ReceivedItEncrypted;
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
