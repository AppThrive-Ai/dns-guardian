namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// The complete, closed list of operations the elevated helper accepts.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: the helper runs with administrator rights. An operation is a fixed
/// enumeration value, never a command line, script, executable path, or registry path. No
/// operation lets the caller choose the adapters to change: the helper chooses them itself.
/// Server addresses come from the profiles compiled into the helper, with one exception:
/// <see cref="ApplyUserAddedDnsProfile"/> carries the details of a provider the user added,
/// and the helper applies them only after an administrator confirmed exactly those details
/// in a window the helper itself shows. Adding a value here widens what elevated code can
/// be asked to do and requires a security review (PRD section 18, docs/security-model.md).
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
    /// Sets the active Wi-Fi and Ethernet adapters to a provider the user added, whose
    /// details the request carries in <see cref="ElevatedHelperRequest.UserProfile"/>.
    /// The details are untrusted. The helper checks them, and unless an administrator
    /// already approved exactly these servers on this PC, it shows them in its own window
    /// and applies them only when the administrator says yes there. Then it behaves as
    /// <see cref="ApplyApprovedDnsProfile"/> does.
    /// </summary>
    ApplyUserAddedDnsProfile = 7,

    /// <summary>
    /// Empties the list of user-added providers an administrator confirmed on this PC, so
    /// that each is asked about again before it is next used. Changes no DNS setting. The
    /// request carries nothing; the worst a hostile caller achieves is that question.
    /// </summary>
    ForgetConfirmedDnsProviders = 8,

    /// <summary>
    /// Takes one user-added provider, whose details the request carries in
    /// <see cref="ElevatedHelperRequest.UserProfile"/>, out of the list of providers an
    /// administrator confirmed on this PC, so that it is asked about again before it is
    /// next used. Sent when the user removes a provider. Changes no DNS setting. The
    /// details are untrusted and are checked as for <see cref="ApplyUserAddedDnsProfile"/>;
    /// the worst a hostile caller achieves is that question.
    /// </summary>
    ForgetConfirmedDnsProvider = 9,
}
