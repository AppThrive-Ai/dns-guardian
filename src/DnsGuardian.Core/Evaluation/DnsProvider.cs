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
/// a connection set to "use Windows' own list" does lead to encrypted lookups. It is never
/// true for a provider the user added: Windows has no entry for such a server, so that
/// setting would encrypt nothing.
/// </param>
public sealed record DnsProvider(
    string ProviderName,
    IReadOnlyList<IPAddress> ServerAddresses,
    string DnsOverHttpsTemplate,
    bool IsInWindowsKnownServerList = false)
{
    /// <summary>
    /// Quad9's malware-blocking, DNSSEC-validating service. The provider DNS Guardian offers
    /// by default.
    /// </summary>
    public static DnsProvider Quad9 { get; } = new(
        "Quad9",
        ParseAddresses("9.9.9.9", "149.112.112.112", "2620:fe::fe", "2620:fe::9"),
        "https://dns.quad9.net/dns-query",
        IsInWindowsKnownServerList: true);

    /// <summary>
    /// Quad9's service without malware blocking, which Quad9 publishes for experts. Same
    /// operator and privacy policy as <see cref="Quad9"/>, and DNSSEC validation, but
    /// malicious sites are not blocked. It is named, never offered: a user may add it
    /// through "Add a provider". Windows does not carry it in its own list.
    /// </summary>
    public static DnsProvider Quad9WithoutMalwareBlocking { get; } = new(
        "Quad9 (no malware blocking)",
        ParseAddresses("9.9.9.10", "149.112.112.10", "2620:fe::10", "2620:fe::fe:10"),
        "https://dns10.quad9.net/dns-query");

    /// <summary>
    /// The providers recognized without the user adding anything: Quad9, the two other
    /// services Windows itself ships DNS-over-HTTPS settings for, and Quad9's service
    /// without malware blocking. Providers the user adds are supplied alongside these
    /// (Milestone 4).
    /// </summary>
    public static IReadOnlyList<DnsProvider> BuiltIn { get; } =
    [
        Quad9,
        new DnsProvider(
            "Cloudflare",
            ParseAddresses("1.1.1.1", "1.0.0.1", "2606:4700:4700::1111", "2606:4700:4700::1001"),
            "https://cloudflare-dns.com/dns-query",
            IsInWindowsKnownServerList: true),
        new DnsProvider(
            "Google Public DNS",
            ParseAddresses("8.8.8.8", "8.8.4.4", "2001:4860:4860::8888", "2001:4860:4860::8844"),
            "https://dns.google/dns-query",
            IsInWindowsKnownServerList: true),
        Quad9WithoutMalwareBlocking,
    ];

    private static List<IPAddress> ParseAddresses(params string[] addressTexts)
    {
        return addressTexts.Select(IPAddress.Parse).ToList();
    }
}
