namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// A request the unelevated app sends to the elevated helper.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: a request names what to do and, for one operation, which approved
/// profile to use. It has no member that could carry a server address, a DNS-over-HTTPS
/// address, an adapter, a file path, or a command, and unknown members are rejected.
/// </remarks>
/// <param name="ProtocolVersion">Must equal <see cref="ElevatedHelperProtocolConstants.CurrentProtocolVersion"/>.</param>
/// <param name="RequestId">Chosen by the app; echoed in the response so the app can match them.</param>
/// <param name="Operation">Which fixed operation to perform.</param>
/// <param name="ProfileId">
/// The identifier of an approved profile, required for
/// <see cref="ElevatedHelperOperation.ApplyApprovedDnsProfile"/> and forbidden otherwise.
/// </param>
public sealed record ElevatedHelperRequest(
    int ProtocolVersion,
    Guid RequestId,
    ElevatedHelperOperation Operation,
    string? ProfileId = null);
