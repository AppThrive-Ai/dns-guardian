using DnsGuardian.Core.ElevatedHelperProtocol;

namespace DnsGuardian.Windows.ElevatedHelper;

/// <summary>What happened when the app tried to run the elevated helper.</summary>
public enum ElevatedHelperLaunchStatus
{
    /// <summary>The helper ran and returned a response. Inspect the response for the operation outcome.</summary>
    HelperResponded = 0,

    /// <summary>The user declined the Windows elevation (UAC) prompt. Nothing was changed.</summary>
    ElevationDeclinedByUser = 1,

    /// <summary>The helper executable is missing from the installation.</summary>
    HelperExecutableMissing = 2,

    /// <summary>Windows could not start the helper.</summary>
    HelperFailedToStart = 3,

    /// <summary>The helper started but did not complete the exchange in time, or the exchange was malformed.</summary>
    HelperDidNotRespond = 4,

    /// <summary>A process other than the launched helper connected. The exchange was abandoned.</summary>
    UnexpectedPeerRejected = 5,
}

/// <summary>The result of one helper launch.</summary>
/// <param name="Status">How the launch ended.</param>
/// <param name="Response">The helper's response; present only when <paramref name="Status"/> is <see cref="ElevatedHelperLaunchStatus.HelperResponded"/>.</param>
/// <param name="Detail">A diagnostic message.</param>
public sealed record ElevatedHelperLaunchResult(
    ElevatedHelperLaunchStatus Status,
    ElevatedHelperResponse? Response,
    string Detail);
