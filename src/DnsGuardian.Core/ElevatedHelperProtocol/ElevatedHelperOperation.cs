namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// The complete, closed list of operations the elevated helper accepts.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: the helper runs with administrator rights. An operation is a fixed
/// enumeration value, never a command line, script, executable path, or registry path. No
/// operation lets the caller choose the adapters to change: the helper chooses them itself.
/// No operation carries a server address: the only servers the helper sets are those of the
/// profiles compiled into it, and those it captured itself before a change. No operation
/// carries an account: where one is needed, the helper asks Windows who is signed in.
/// Adding a value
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
    /// network. The helper captures the previous settings first, then waits for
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

    /// <summary>
    /// Lets the person signed in to this session read the DNS client's lookup events
    /// through one tracing session of DNS Guardian's own, for the notifications about
    /// names Quad9 blocks. It changes no DNS setting.
    /// </summary>
    /// <remarks>
    /// SECURITY BOUNDARY: the request carries nothing for this operation. The helper finds
    /// out by itself, from Windows, who is signed in to the session it runs in; the two
    /// identifiers and the rights are compiled in. What it grants, to whom, and what any
    /// program that triggers it could gain is written at
    /// <c>DnsLookupEventPermission</c> and in docs/store/permissions.md.
    /// </remarks>
    AllowReadingDnsLookupEvents = 7,

    /// <summary>
    /// Takes that permission away again, stops the tracing session if one is left
    /// running, and leaves nothing of it in Windows. It changes no DNS setting.
    /// </summary>
    StopAllowingReadingDnsLookupEvents = 8,
}
