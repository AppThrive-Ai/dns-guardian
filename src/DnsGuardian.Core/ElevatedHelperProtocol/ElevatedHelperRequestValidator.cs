using DnsGuardian.Core.Profiles;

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

        if (request.Operation == ElevatedHelperOperation.ApplyApprovedDnsProfile)
        {
            return FindApprovedProfile(request.ProfileId) is null
                ? "The request does not name a DNS profile the helper is approved to apply."
                : null;
        }

        if (request.ProfileId is not null)
        {
            return "This operation does not take a DNS profile.";
        }

        return null;
    }

    /// <summary>
    /// Returns the approved profile with the given identifier, or null when there is none.
    /// </summary>
    /// <remarks>
    /// SECURITY BOUNDARY: this is the helper's whole table of DNS providers it may set. It
    /// is the list compiled into the product; nothing can be added to it at run time
    /// (docs/security-model.md).
    /// </remarks>
    public static DnsProfile? FindApprovedProfile(string? profileId)
    {
        if (profileId is null)
        {
            return null;
        }

        return DnsProfile.BuiltIn.FirstOrDefault(profile => string.Equals(profile.ProfileId, profileId, StringComparison.Ordinal));
    }

    /// <summary>
    /// True for the two operations about the permission to read DNS lookup events. They
    /// change no DNS setting and take nothing from the request.
    /// </summary>
    public static bool IsAboutDnsLookupEvents(ElevatedHelperOperation operation)
    {
        return operation is ElevatedHelperOperation.AllowReadingDnsLookupEvents or ElevatedHelperOperation.StopAllowingReadingDnsLookupEvents;
    }

    /// <summary>True for the two operations that answer the helper's "awaiting decision" response.</summary>
    public static bool IsDecision(ElevatedHelperOperation operation)
    {
        return operation is ElevatedHelperOperation.KeepAppliedChange or ElevatedHelperOperation.RollBackAppliedChange;
    }
}
