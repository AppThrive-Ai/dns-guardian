using System.Net;

namespace DnsGuardian.Core.Evaluation;

/// <summary>Whether a policy tolerates unencrypted DNS (PRD section 13).</summary>
public enum EncryptionRequirement
{
    /// <summary>Encryption is required. A setting that lets Windows fall back to unencrypted DNS does not satisfy the policy.</summary>
    Required = 0,

    /// <summary>Encryption is preferred, and falling back to unencrypted DNS is explicitly permitted.</summary>
    Preferred = 1,
}

/// <summary>
/// The secure-DNS policy that the observed configuration is judged against.
/// </summary>
/// <remarks>
/// Milestone 2 evaluates against one built-in policy. The full provider profile model
/// (PRD section 12) arrives in Milestone 4 and will supply these values from data.
/// </remarks>
/// <param name="PolicyName">The name shown to the user, for example "Quad9 Secure".</param>
/// <param name="ApprovedIpv4Resolvers">The IPv4 DNS server addresses the policy accepts.</param>
/// <param name="ApprovedIpv6Resolvers">The IPv6 DNS server addresses the policy accepts.</param>
/// <param name="DnsOverHttpsTemplate">The DNS-over-HTTPS address the policy's servers must be reached through.</param>
/// <param name="EncryptionRequirement">Whether unencrypted fallback is tolerated.</param>
public sealed record SecureDnsPolicy(
    string PolicyName,
    IReadOnlyList<IPAddress> ApprovedIpv4Resolvers,
    IReadOnlyList<IPAddress> ApprovedIpv6Resolvers,
    string DnsOverHttpsTemplate,
    EncryptionRequirement EncryptionRequirement)
{
    /// <summary>
    /// Quad9's malware-blocking, DNSSEC-validating service, with encryption required.
    /// Addresses and template are the ones Quad9 publishes for its "Secure" service.
    /// </summary>
    public static SecureDnsPolicy Quad9Secure { get; } = new(
        "Quad9 Secure",
        [IPAddress.Parse("9.9.9.9"), IPAddress.Parse("149.112.112.112")],
        [IPAddress.Parse("2620:fe::fe"), IPAddress.Parse("2620:fe::9")],
        "https://dns.quad9.net/dns-query",
        EncryptionRequirement.Required);

    /// <summary>True when the address is one of the policy's servers.</summary>
    public bool IsApprovedResolver(IPAddress serverAddress)
    {
        ArgumentNullException.ThrowIfNull(serverAddress);
        return ApprovedIpv4Resolvers.Contains(serverAddress) || ApprovedIpv6Resolvers.Contains(serverAddress);
    }
}
