namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>How the elevated helper answered a request.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(ElevatedHelperOutcomeJsonConverter))]
public enum ElevatedHelperOutcome
{
    /// <summary>Not a valid outcome. A response carrying this value must be treated as a failure.</summary>
    Unknown = 0,

    /// <summary>The helper performed the requested operation.</summary>
    Succeeded = 1,

    /// <summary>The helper refused the request because it failed validation. Nothing was changed.</summary>
    RejectedInvalidRequest = 2,

    /// <summary>The helper is not running with administrator rights. Nothing was changed.</summary>
    RejectedNotElevated = 3,

    /// <summary>
    /// The operation was attempted and failed. The detail says what state the settings were
    /// left in. The app must re-read the configuration from Windows.
    /// </summary>
    Failed = 4,

    /// <summary>
    /// The settings were changed. The helper now waits for the app to send
    /// <see cref="ElevatedHelperOperation.KeepAppliedChange"/> or
    /// <see cref="ElevatedHelperOperation.RollBackAppliedChange"/>, and puts the previous
    /// settings back by itself if neither arrives in time.
    /// </summary>
    ChangeAppliedAwaitingDecision = 5,

    /// <summary>The settings were already as requested, or there was nothing to restore. Nothing was changed.</summary>
    NoChangeNeeded = 6,

    /// <summary>The previous settings were put back, and the helper read them back to confirm it.</summary>
    RolledBack = 7,

    /// <summary>
    /// The helper tried to put the previous settings back and could not confirm that it
    /// worked. This is the most serious outcome: the app must tell the user plainly.
    /// </summary>
    RollbackFailed = 8,

    /// <summary>
    /// This copy of the helper is not allowed to change DNS: it was not built the protected
    /// way, or it is not running from the installed app's folder. Nothing was changed.
    /// </summary>
    RejectedUnsafeHelper = 9,

    /// <summary>
    /// Restoring left a Wi-Fi adapter's saved setting for one network unwritten because
    /// another network is connected. What could be put back was; the saved setting is kept
    /// for the network it belongs to.
    /// </summary>
    RestoreWaitsForTheOtherNetwork = 10,
}

/// <summary>
/// A response the elevated helper sends to the app.
/// </summary>
/// <remarks>
/// The app never reports success because of a response alone. It re-reads the configuration
/// from Windows and reports what it observes (docs/security-model.md).
/// </remarks>
/// <param name="RequestId">The identifier of the request being answered.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="IsHelperProcessElevated">Whether the helper's process token is elevated.</param>
/// <param name="Detail">A human-readable diagnostic message. Never contains DNS queries or domain names.</param>
/// <param name="WaitingForNetworkName">
/// With <see cref="ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork"/> only: the saved
/// name of the Wi-Fi network the waiting setting belongs to, found among the networks
/// Windows keeps, or null when Windows keeps no such network or more than one is waiting.
/// Shown once in the result and never stored by DNS Guardian.
/// </param>
public sealed record ElevatedHelperResponse(
    Guid RequestId,
    ElevatedHelperOutcome Outcome,
    bool IsHelperProcessElevated,
    string Detail,
    string? WaitingForNetworkName = null);
