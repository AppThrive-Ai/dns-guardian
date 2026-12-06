namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// The complete, closed list of operations the elevated helper accepts.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: the helper runs with administrator rights. An operation is a fixed
/// enumeration value, never a command line, script, executable path, or registry path. Adding
/// a value here widens what elevated code can be asked to do and requires a security review
/// (PRD section 18, docs/security-model.md).
/// </remarks>
[System.Text.Json.Serialization.JsonConverter(typeof(ElevatedHelperOperationJsonConverter))]
public enum ElevatedHelperOperation
{
    /// <summary>Not a valid operation. Requests carrying this value are rejected.</summary>
    None = 0,

    /// <summary>
    /// Asks the helper to report whether it is running elevated. It changes nothing on the
    /// system. Milestone 0 uses it to prove the elevation and IPC path end to end.
    /// </summary>
    ReportHelperStatus = 1,
}
