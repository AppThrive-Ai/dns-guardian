namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// The complete, closed list of operations the elevated helper accepts.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: the helper runs with administrator rights. An operation is a fixed
/// enumeration value, never a command line, script, executable path, or registry path. No
/// operation lets the caller choose the adapters to change: the helper chooses them itself.
/// No operation carries a server address: the only servers the helper sets are those of the
/// profiles compiled into it, and those it captured itself before a change. Adding a value
/// here widens what elevated code can be asked to do and requires a security review
/// (PRD section 18, docs/security-model.md).
/// </remarks>
[System.Text.Json.Serialization.JsonConverter(typeof(ElevatedHelperOperationJsonConverter))]
public enum ElevatedHelperOperation
{
    /// <summary>Not a valid operation. Requests carrying this value are rejected.</summary>
    None = 0,

    /// <summary>
    /// Asks the helper to report whether it is running elevated. It changes nothing on the
    /// system.
    /// </summary>
    ReportHelperStatus = 1,

    /// <summary>
    /// Sets the active Wi-Fi and Ethernet adapters to the approved profile the request names
    /// by identifier. The helper captures the previous settings first, then waits for
    /// <see cref="KeepAppliedChange"/> or <see cref="RollBackAppliedChange"/>.
    /// </summary>
    ApplyApprovedDnsProfile = 2,

    /// <summary>
    /// Sets the active Wi-Fi and Ethernet adapters to take their DNS servers from the
    /// network, and, where Windows has DDR, switches DDR on for them with Windows' default of
    /// no fallback to unencrypted DNS. The request carries no DDR value: the operation fixes
    /// it. The helper captures the previous settings first, then waits for
    /// <see cref="KeepAppliedChange"/> or <see cref="RollBackAppliedChange"/>.
    /// </summary>
    UseAutomaticDns = 3,

    /// <summary>
    /// Puts back the settings the helper captured before its most recent change. The
    /// request cannot carry settings: only what the helper itself captured is restored.
    /// </summary>
    RestorePreviousDnsSettings = 4,

    /// <summary>
    /// Second message of a change: keep what was just applied. Accepted only directly after
    /// the helper answered <see cref="ElevatedHelperOutcome.ChangeAppliedAwaitingDecision"/>.
    /// </summary>
    KeepAppliedChange = 5,

    /// <summary>
    /// Second message of a change: put the captured settings back. Accepted only directly
    /// after the helper answered <see cref="ElevatedHelperOutcome.ChangeAppliedAwaitingDecision"/>.
    /// The helper also does this by itself when no decision arrives in time.
    /// </summary>
    RollBackAppliedChange = 6,
}
