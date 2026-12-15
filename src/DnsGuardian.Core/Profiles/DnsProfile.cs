using System.Net;
using DnsGuardian.Core.Evaluation;

namespace DnsGuardian.Core.Profiles;

/// <summary>What a profile asks of encryption (PRD section 13).</summary>
public enum ProfileEncryptionBehavior
{
    /// <summary>Lookups must be encrypted. Windows must not fall back to unencrypted DNS.</summary>
    EncryptionRequired = 0,

    /// <summary>
    /// Encryption is preferred and falling back to unencrypted DNS is permitted. A PC set up
    /// this way shows DNS Partly Secured, never DNS Secured.
    /// </summary>
    EncryptionPreferred = 1,
}

/// <summary>
/// A secure DNS provider as DNS Guardian describes it (PRD section 12): who it is, which
/// servers it uses, and how they are reached with encryption.
/// </summary>
/// <remarks>
/// A profile is data. Holding one changes nothing on the PC. Profiles name the provider in
/// use, and one is applied only when the user chooses it, through the transactional change
/// path (<see cref="DnsGuardian.Core.DnsChange.DnsChangeCoordinator"/>).
/// </remarks>
/// <param name="ProfileId">A stable, fixed identifier.</param>
/// <param name="DisplayName">The name shown to the user.</param>
/// <param name="Description">One or two plain-language sentences about the provider.</param>
/// <param name="Ipv4Resolvers">The provider's IPv4 DNS server addresses.</param>
/// <param name="Ipv6Resolvers">The provider's IPv6 DNS server addresses.</param>
/// <param name="DnsOverHttpsTemplate">The https address lookups are sent through.</param>
/// <param name="EncryptionBehavior">What the profile asks of encryption.</param>
/// <param name="FilteringDescription">What the provider states about itself, as one statement: what it keeps, and what it blocks, if anything.</param>
/// <param name="VerificationDescription">What DNS Guardian can and cannot verify about this provider.</param>
/// <param name="DocumentationUrl">The provider's own documentation, or null when none is known.</param>
public sealed record DnsProfile(
    string ProfileId,
    string DisplayName,
    string Description,
    IReadOnlyList<IPAddress> Ipv4Resolvers,
    IReadOnlyList<IPAddress> Ipv6Resolvers,
    string DnsOverHttpsTemplate,
    ProfileEncryptionBehavior EncryptionBehavior,
    string FilteringDescription,
    string VerificationDescription,
    string? DocumentationUrl)
{
    /// <summary>
    /// Quad9 Secure: the provider DNS Guardian recommends and sets (PRD section 12).
    /// </summary>
    public static DnsProfile Quad9Secure { get; } = new(
        ProfileId: "quad9-secure",
        DisplayName: "Quad9",
        Description: "A free DNS service run by a non-profit based in Switzerland.",
        Ipv4Resolvers: DnsProvider.Quad9.ServerAddresses.Where(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToList(),
        Ipv6Resolvers: DnsProvider.Quad9.ServerAddresses.Where(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6).ToList(),
        DnsOverHttpsTemplate: DnsProvider.Quad9.DnsOverHttpsTemplate,
        EncryptionBehavior: ProfileEncryptionBehavior.EncryptionRequired,
        FilteringDescription: "Quad9 states that it does not keep a record of your IP address, that it blocks websites known to spread malware or steal passwords, and that it checks signed answers for tampering (DNSSEC).",
        VerificationDescription: "DNS Guardian verifies that Windows is set to use these servers with encryption. It does not test what the provider blocks.",
        DocumentationUrl: "https://quad9.net/service/service-addresses-and-features/");

    /// <summary>
    /// Quad9's service without malware blocking: the same operator, privacy policy and
    /// encryption as <see cref="Quad9Secure"/>, but no website is blocked. Offered for the
    /// case where Quad9's blocking stops a site the user needs (owner decision). Its name
    /// always says what is missing, so the status never implies blocking.
    /// </summary>
    public static DnsProfile Quad9WithoutMalwareBlocking { get; } = new(
        ProfileId: "quad9-unfiltered",
        DisplayName: DnsProvider.Quad9WithoutMalwareBlocking.ProviderName,
        Description: "The same service from Quad9.",
        Ipv4Resolvers: DnsProvider.Quad9WithoutMalwareBlocking.ServerAddresses.Where(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToList(),
        Ipv6Resolvers: DnsProvider.Quad9WithoutMalwareBlocking.ServerAddresses.Where(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6).ToList(),
        DnsOverHttpsTemplate: DnsProvider.Quad9WithoutMalwareBlocking.DnsOverHttpsTemplate,
        EncryptionBehavior: ProfileEncryptionBehavior.EncryptionRequired,
        FilteringDescription: "Quad9 states that it does not keep a record of your IP address, that this service does not block any websites, including ones known to spread malware or steal passwords, and that it still checks signed answers for tampering (DNSSEC).",
        VerificationDescription: "DNS Guardian verifies that Windows is set to use these servers with encryption. It does not test what the provider blocks.",
        DocumentationUrl: "https://quad9.net/service/service-addresses-and-features/");

    /// <summary>
    /// Every profile DNS Guardian can set: Quad9, and Quad9 without malware blocking.
    /// Quad9 is first and is the one recommended. There is no way to add to this list
    /// (owner decision 80): a user who wants another provider sets it in Windows Settings,
    /// and DNS Guardian reports on it like on any other.
    /// </summary>
    public static IReadOnlyList<DnsProfile> BuiltIn { get; } = [Quad9Secure, Quad9WithoutMalwareBlocking];

    /// <summary>Every resolver address of the profile, IPv4 first.</summary>
    public IEnumerable<IPAddress> AllResolvers => Ipv4Resolvers.Concat(Ipv6Resolvers);
}
