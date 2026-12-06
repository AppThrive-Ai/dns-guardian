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

    /// <summary>The operation was attempted and failed.</summary>
    Failed = 4,
}

/// <summary>
/// The single response the elevated helper sends back before it exits.
/// </summary>
/// <param name="RequestId">The identifier of the request being answered.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="IsHelperProcessElevated">Whether the helper's process token is elevated.</param>
/// <param name="Detail">A human-readable diagnostic message. Never contains DNS queries or domain names.</param>
public sealed record ElevatedHelperResponse(
    Guid RequestId,
    ElevatedHelperOutcome Outcome,
    bool IsHelperProcessElevated,
    string Detail);
