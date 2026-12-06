namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// The single request the unelevated app sends to the elevated helper.
/// </summary>
/// <param name="ProtocolVersion">Must equal <see cref="ElevatedHelperProtocolConstants.CurrentProtocolVersion"/>.</param>
/// <param name="RequestId">Chosen by the app; echoed in the response so the app can match them.</param>
/// <param name="Operation">Which fixed operation to perform.</param>
public sealed record ElevatedHelperRequest(
    int ProtocolVersion,
    Guid RequestId,
    ElevatedHelperOperation Operation);
