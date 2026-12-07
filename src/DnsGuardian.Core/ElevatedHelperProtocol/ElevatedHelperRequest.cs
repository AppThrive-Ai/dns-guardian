namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// A request the unelevated app sends to the elevated helper.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: a request names what to do and, for one operation, which approved
/// profile to use. It has no member that could carry an adapter, a file path, or a command,
/// and unknown members are rejected. Server addresses can arrive only in
/// <see cref="UserProfile"/>, for the one operation that takes them, and the helper shows
/// them to an administrator before it uses them (owner decision of 2026-12-06).
/// </remarks>
/// <param name="ProtocolVersion">Must equal <see cref="ElevatedHelperProtocolConstants.CurrentProtocolVersion"/>.</param>
/// <param name="RequestId">Chosen by the app; echoed in the response so the app can match them.</param>
/// <param name="Operation">Which fixed operation to perform.</param>
/// <param name="ProfileId">
/// The identifier of an approved profile, required for
/// <see cref="ElevatedHelperOperation.ApplyApprovedDnsProfile"/> and forbidden otherwise.
/// </param>
/// <param name="UserProfile">
/// The details of a provider the user added, required for
/// <see cref="ElevatedHelperOperation.ApplyUserAddedDnsProfile"/> and forbidden otherwise.
/// </param>
public sealed record ElevatedHelperRequest(
    int ProtocolVersion,
    Guid RequestId,
    ElevatedHelperOperation Operation,
    string? ProfileId = null,
    ElevatedHelperUserProfile? UserProfile = null);

/// <summary>
/// The details of a provider the user added, as text, exactly as the unelevated app holds them.
/// </summary>
/// <remarks>
/// SECURITY: untrusted. The helper turns this into a profile only through
/// <see cref="ElevatedHelperRequestValidator.TryReadUserProfile"/>, which applies the same
/// checks as when the user typed the details, and never uses it without an administrator's
/// confirmation of the resulting servers.
/// </remarks>
/// <param name="DisplayName">The provider's name.</param>
/// <param name="Ipv4Servers">IPv4 DNS server addresses.</param>
/// <param name="Ipv6Servers">IPv6 DNS server addresses.</param>
/// <param name="DnsOverHttpsTemplate">The https address lookups are sent through.</param>
public sealed record ElevatedHelperUserProfile(
    string DisplayName,
    List<string> Ipv4Servers,
    List<string> Ipv6Servers,
    string DnsOverHttpsTemplate)
{
    /// <summary>The text form of a profile the user added.</summary>
    public static ElevatedHelperUserProfile FromProfile(Profiles.DnsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new ElevatedHelperUserProfile(
            profile.DisplayName,
            profile.Ipv4Resolvers.Select(address => address.ToString()).ToList(),
            profile.Ipv6Resolvers.Select(address => address.ToString()).ToList(),
            profile.DnsOverHttpsTemplate);
    }
}
