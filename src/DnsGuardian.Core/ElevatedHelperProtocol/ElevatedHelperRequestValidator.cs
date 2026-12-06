namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// Decides whether the elevated helper may act on a request.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: the request arrives from an unelevated process and is untrusted input.
/// Everything not explicitly allowed here is rejected.
/// </remarks>
public static class ElevatedHelperRequestValidator
{
    /// <summary>
    /// Returns null when the request is acceptable, otherwise the reason it is rejected.
    /// </summary>
    public static string? FindRejectionReason(ElevatedHelperRequest? request)
    {
        if (request is null)
        {
            return "The request is missing.";
        }

        if (request.ProtocolVersion != ElevatedHelperProtocolConstants.CurrentProtocolVersion)
        {
            return $"Unsupported protocol version {request.ProtocolVersion}.";
        }

        if (request.RequestId == Guid.Empty)
        {
            return "The request identifier is missing.";
        }

        // Enum.IsDefined rejects numeric values that are not a named operation, so a caller
        // cannot smuggle in an operation the helper was never built to perform.
        if (request.Operation == ElevatedHelperOperation.None || !Enum.IsDefined(request.Operation))
        {
            return "The requested operation is not one the helper supports.";
        }

        return null;
    }
}
