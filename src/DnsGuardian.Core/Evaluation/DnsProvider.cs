using System.Net;

namespace DnsGuardian.Core.Evaluation;

/// <summary>
/// A DNS provider DNS Guardian can recognize by its server addresses, so that the app can
/// say who is answering DNS lookups.
/// </summary>
/// <remarks>
/// Recognizing a provider only gives it a name. It is not an endorsement, and an address
/// that is not recognized is not treated as unsafe.
/// </remarks>
/// <param name="ProviderName">The name shown to the user, for example "Quad9".</param>
/// <param name="ServerAddresses">The IPv4 and IPv6 DNS server addresses the provider publishes.</param>
/// <param name="DnsOverHttpsTemplate">The DNS-over-HTTPS address the provider publishes for those servers.</param>
/// <param name="IsInWindowsKnownServerList">
/// True only for the providers Windows itself ships DNS-over-HTTPS settings for. For these,
/// a connection set to "use Windows' own list" does lead to encrypted lookups. For any
/// other server Windows has no entry, so that setting would encrypt nothing.
/// </param>
public sealed record DnsProvider(
    string ProviderName,
    IReadOnlyList<IPAddress> ServerAddresses,
    string DnsOverHttpsTemplate,
    bool IsInWindowsKnownServerList = false)
{
    /// <summary>
    /// The host names the provider publishes for its encrypted DNS service (DNS over
    /// HTTPS, DNS over TLS), such as "dns.quad9.net". A DNS service that is asked to
    /// name itself answers with such a name (request 15), and the name is matched
    /// against these. Each was read from the operator's own page; where and when is
    /// recorded in docs/dns-providers.md.
    /// </summary>
    public IReadOnlyList<string> EncryptedDnsHostNames { get; init; } = [];

    /// <summary>
    /// What the provider's own policy states about logging IP addresses, which Home and
    /// Details show wherever the provider is named (decision 178). Every provider in
    /// <see cref="BuiltIn"/> has one; a provider added by hand has none.
    /// </summary>
    public ProviderLoggingStatement? LoggingStatement { get; init; }

    /// <summary>
    /// Quad9's malware-blocking, DNSSEC-validating service. The provider DNS Guardian offers
    /// by default.
    /// </summary>
    public static DnsProvider Quad9 { get; } = new(
        "Quad9",
        ParseAddresses("9.9.9.9", "149.112.112.112", "2620:fe::fe", "2620:fe::9"),
        "https://dns.quad9.net/dns-query",
        IsInWindowsKnownServerList: true)
    {
        EncryptedDnsHostNames = ["dns.quad9.net"],
        LoggingStatement = ProviderLoggingStatement.Quad9,
    };

    /// <summary>
    /// Quad9's service without malware blocking, which Quad9 publishes for experts. Same
    /// operator and privacy policy as <see cref="Quad9"/>, and DNSSEC validation, but
    /// malicious sites are not blocked. DNS Guardian offers it as a second choice next to
    /// Quad9. Windows does not carry it in its own list.
    /// </summary>
    public static DnsProvider Quad9WithoutMalwareBlocking { get; } = new(
        "Quad9 (no malware blocking)",
        ParseAddresses("9.9.9.10", "149.112.112.10", "2620:fe::10", "2620:fe::fe:10"),
        "https://dns10.quad9.net/dns-query")
    {
        EncryptedDnsHostNames = ["dns10.quad9.net"],
        LoggingStatement = ProviderLoggingStatement.Quad9,
    };

    /// <summary>
    /// The providers DNS Guardian can name when Windows is set to them, or when a DNS
    /// service names itself with one of their host names: the well-known public DNS
    /// services whose addresses and names could be read from the operator's own page
    /// (docs/dns-providers.md). Only the two Quad9 services can be set by DNS Guardian;
    /// the others are named, never offered. These are the addresses and names people
    /// configure, which change rarely. The address ranges a service uses to fetch
    /// answers are deliberately not here: they change, and a stale copy would name the
    /// wrong provider.
    /// </summary>
    public static IReadOnlyList<DnsProvider> BuiltIn { get; } =
    [
        Quad9,
        new DnsProvider(
            "Cloudflare",
            ParseAddresses("1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001"),
            "https://cloudflare-dns.com/dns-query",
            IsInWindowsKnownServerList: true)
        {
            EncryptedDnsHostNames = ["cloudflare-dns.com", "one.one.one.one"],
            LoggingStatement = ProviderLoggingStatement.Cloudflare,
        },
        new DnsProvider(
            "Google Public DNS",
            ParseAddresses("8.8.8.8", "8.8.4.4", "2001:4860:4860::8888", "2001:4860:4860::8844"),
            "https://dns.google/dns-query",
            IsInWindowsKnownServerList: true)
        {
            EncryptedDnsHostNames = ["dns.google"],
            LoggingStatement = ProviderLoggingStatement.Google,
        },
        Quad9WithoutMalwareBlocking,

        // AdGuard DNS's default service, with the details AdGuard publishes. Windows does
        // not carry it in its own list. Named when in use; never offered (owner decision).
        new DnsProvider(
            "AdGuard",
            ParseAddresses("94.140.14.14", "94.140.15.15", "2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff"),
            "https://dns.adguard-dns.com/dns-query")
        {
            EncryptedDnsHostNames = ["dns.adguard-dns.com"],
            LoggingStatement = ProviderLoggingStatement.AdGuard,
        },

        // Added 2026-12-10 (request 15). Named when in use; never offered.
        new DnsProvider(
            "Quad9 (with ECS)",
            ParseAddresses("9.9.9.11", "149.112.112.11", "2620:fe::11", "2620:fe::fe:11"),
            "https://dns11.quad9.net/dns-query")
        {
            EncryptedDnsHostNames = ["dns11.quad9.net"],
            LoggingStatement = ProviderLoggingStatement.Quad9,
        },
        new DnsProvider(
            "Quad9 (no malware blocking, with ECS)",
            ParseAddresses("9.9.9.12", "149.112.112.12", "2620:fe::12", "2620:fe::fe:12"),
            "https://dns12.quad9.net/dns-query")
        {
            EncryptedDnsHostNames = ["dns12.quad9.net"],
            LoggingStatement = ProviderLoggingStatement.Quad9,
        },
        new DnsProvider(
            "Cloudflare (malware blocking)",
            ParseAddresses("1.1.1.2", "1.0.0.2", "2606:4700:4700::1112", "2606:4700:4700::1002"),
            "https://security.cloudflare-dns.com/dns-query")
        {
            EncryptedDnsHostNames = ["security.cloudflare-dns.com"],
            LoggingStatement = ProviderLoggingStatement.Cloudflare,
        },
        new DnsProvider(
            "Cloudflare (malware and adult content blocking)",
            ParseAddresses("1.1.1.3", "1.0.0.3", "2606:4700:4700::1113", "2606:4700:4700::1003"),
            "https://family.cloudflare-dns.com/dns-query")
        {
            EncryptedDnsHostNames = ["family.cloudflare-dns.com"],
            LoggingStatement = ProviderLoggingStatement.Cloudflare,
        },
        new DnsProvider(
            "AdGuard (family protection)",
            ParseAddresses("94.140.14.15", "94.140.15.16", "2a10:50c0::bad1:ff", "2a10:50c0::bad2:ff"),
            "https://family.adguard-dns.com/dns-query")
        {
            EncryptedDnsHostNames = ["family.adguard-dns.com"],
            LoggingStatement = ProviderLoggingStatement.AdGuard,
        },
        new DnsProvider(
            "AdGuard (no filtering)",
            ParseAddresses("94.140.14.140", "94.140.14.141", "2a10:50c0::1:ff", "2a10:50c0::2:ff"),
            "https://unfiltered.adguard-dns.com/dns-query")
        {
            EncryptedDnsHostNames = ["unfiltered.adguard-dns.com"],
            LoggingStatement = ProviderLoggingStatement.AdGuard,
        },
    ];

    /// <summary>
    /// The provider that publishes this host name for its encrypted DNS service, or null
    /// when the name is on no provider's list. Host names are not case-sensitive.
    /// </summary>
    public static DnsProvider? FindByEncryptedDnsHostName(string hostName, IReadOnlyList<DnsProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(hostName);
        ArgumentNullException.ThrowIfNull(providers);

        string name = hostName.Trim().TrimEnd('.');
        return providers.FirstOrDefault(provider => provider.EncryptedDnsHostNames.Contains(name, StringComparer.OrdinalIgnoreCase));
    }

    private static List<IPAddress> ParseAddresses(params string[] addressTexts)
    {
        return addressTexts.Select(IPAddress.Parse).ToList();
    }
}
