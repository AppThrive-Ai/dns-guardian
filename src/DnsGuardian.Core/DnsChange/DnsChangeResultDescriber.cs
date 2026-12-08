using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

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
        "Windows is asking whether DNS Guardian may change DNS settings. Nothing changes until you choose Yes.");

    /// <summary>Shown while the connection is watched after going back to automatic DNS.</summary>
    public static DnsChangeProgress WatchingAfterAutomaticDns { get; } = DescribeWatching("DNS now comes from the network");

    /// <summary>Shown while the connection is watched after a provider was set.</summary>
    /// <param name="profile">The profile that was set.</param>
    /// <param name="observation">An observation made after the change was applied.</param>
    public static DnsChangeProgress DescribeWatchingAfter(DnsProfile profile, DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(observation);

        return DescribeWatching($"{profile.DisplayName} is set on {DescribeConnections(observation)}");
    }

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

    private static DnsChangeProgress DescribeWatching(string whatWasSet)
    {
        return new DnsChangeProgress(
            $"{whatWasSet}. Watching your connection",
            "If Windows stops reporting Internet access, your previous settings are put back. This takes up to 30 seconds.");
    }
}
