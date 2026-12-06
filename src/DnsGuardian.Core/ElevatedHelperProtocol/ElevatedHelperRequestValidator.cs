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

        if (request.Operation is ElevatedHelperOperation.ApplyUserAddedDnsProfile or ElevatedHelperOperation.ForgetConfirmedDnsProvider)
        {
            return TryReadUserProfile(request) is null
                ? "The details of the provider are missing or not valid."
                : null;
        }

        if (request.UserProfile is not null)
        {
            return "This operation does not take the details of a provider.";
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
    /// Builds the profile a request for <see cref="ElevatedHelperOperation.ApplyUserAddedDnsProfile"/>
    /// or <see cref="ElevatedHelperOperation.ForgetConfirmedDnsProvider"/> describes, or
    /// returns null when any detail fails the checks.
    /// </summary>
    /// <remarks>
    /// SECURITY BOUNDARY: the details are untrusted text from an unelevated process. They go
    /// through <see cref="DnsProfileValidator"/>, the same checks as when the user typed
    /// them: real server addresses only, at most two per address family, an https address
    /// for DNS over HTTPS, encryption always required, and neither the name nor an address
    /// of a provider DNS Guardian already knows, so the confirmation window can never show
    /// a trusted name over other servers. Passing these checks does not make the provider
    /// trusted. It makes it safe to show to an administrator, who decides.
    /// </remarks>
    public static DnsProfile? TryReadUserProfile(ElevatedHelperRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        ElevatedHelperUserProfile? userProfile = request.UserProfile;
        if (request.ProfileId is null
            || userProfile is null
            || userProfile.Ipv4Servers.Count > DnsProfileValidator.MaximumResolversPerAddressFamily
            || userProfile.Ipv6Servers.Count > DnsProfileValidator.MaximumResolversPerAddressFamily)
        {
            return null;
        }

        return DnsProfileValidator.Validate(
            request.ProfileId,
            userProfile.DisplayName,
            userProfile.Ipv4Servers,
            userProfile.Ipv6Servers,
            userProfile.DnsOverHttpsTemplate,
            DnsProfile.BuiltIn).Profile;
    }

    /// <summary>
    /// Returns the approved profile with the given identifier, or null when there is none.
    /// </summary>
    /// <remarks>
    /// SECURITY BOUNDARY: this is the helper's table of DNS settings it may apply without
    /// asking anyone. It is the list compiled into the product. A provider the user added
    /// is not in it; it takes the separate path of
    /// <see cref="ElevatedHelperOperation.ApplyUserAddedDnsProfile"/>, which needs an
    /// administrator's confirmation (docs/security-model.md).
    /// </remarks>
    public static DnsProfile? FindApprovedProfile(string? profileId)
    {
        if (profileId is null)
        {
            return null;
        }

        return DnsProfile.BuiltIn.FirstOrDefault(profile => string.Equals(profile.ProfileId, profileId, StringComparison.Ordinal));
    }

    /// <summary>True for the two operations that answer the helper's "awaiting decision" response.</summary>
    public static bool IsDecision(ElevatedHelperOperation operation)
    {
        return operation is ElevatedHelperOperation.KeepAppliedChange or ElevatedHelperOperation.RollBackAppliedChange;
    }
}
