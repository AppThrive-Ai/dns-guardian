namespace DnsGuardian.Core.Evaluation;

/// <summary>What a provider's own policy says about logging the IP addresses of the queries it answers.</summary>
public enum IpLoggingVerdict
{
    /// <summary>The policy states that the provider does not log IP addresses.</summary>
    StatesItDoesNotLog = 0,

    /// <summary>The policy states that the provider logs IP addresses, and for how long.</summary>
    StatesItLogs = 1,

    /// <summary>The policy was read and holds nothing about IP addresses.</summary>
    PolicyDoesNotSay = 2,
}

/// <summary>
/// What one provider's own published policy states about logging the IP addresses of the
/// queries it answers, with the policy's words, its page and the day it was read
/// (decision 177). DNS Guardian cannot verify a policy, so every sentence it builds from
/// this says "states"; none is the app's own claim.
/// </summary>
/// <remarks>
/// Variants of one service (Quad9 with ECS, Cloudflare's filtered servers) share their
/// service's statement. <c>docs/dns-providers.md</c> owns the words, the page and the
/// date: <c>ProviderLoggingStatementTests</c> fails when the code and that document differ,
/// or when a recognized provider has no statement.
/// </remarks>
/// <param name="Speaker">The service the policy belongs to, as the sentence names it.</param>
/// <param name="Verdict">What the policy states.</param>
/// <param name="Quote">
/// The policy's words, as written on the page. Two passages of one page are joined by
/// " … ".
/// </param>
/// <param name="PrivacyPage">The page the quote was read from.</param>
/// <param name="DateRead">The day the page was read, as <c>docs/dns-providers.md</c> writes it, such as "December 21, 2026".</param>
/// <param name="WhatIsLogged">With <see cref="IpLoggingVerdict.StatesItLogs"/>: what is logged, such as "a shortened IP address".</param>
/// <param name="HowLongItIsKept">With <see cref="IpLoggingVerdict.StatesItLogs"/>: for how long, such as "up to 25 hours".</param>
public sealed record ProviderLoggingStatement(
    string Speaker,
    IpLoggingVerdict Verdict,
    string Quote,
    Uri PrivacyPage,
    string DateRead,
    string WhatIsLogged = "",
    string HowLongItIsKept = "")
{
    /// <summary>The day every statement below was read, from the provider's own page.</summary>
    private const string ReadOn = "December 21, 2026";

    /// <summary>
    /// The line Home and Details show: "Quad9 states it does not log your IP address."
    /// </summary>
    public string Sentence => Verdict switch
    {
        IpLoggingVerdict.StatesItDoesNotLog => $"{Speaker} states it does not log your IP address.",
        IpLoggingVerdict.StatesItLogs => $"{Speaker} states it logs {WhatIsLogged} for {HowLongItIsKept}.",
        _ => $"{Speaker}'s policy does not say whether it logs IP addresses.",
    };

    /// <summary>Quad9's statement, shared by its four services.</summary>
    public static ProviderLoggingStatement Quad9 { get; } = new(
        "Quad9",
        IpLoggingVerdict.StatesItDoesNotLog,
        "Quad9 does not collect or record user IP addresses, nor does it collect or hold any proxy for or representation of user IP addresses, nor does it collect or hold any other unique identifier of individuals in lieu of IP addresses.",
        new Uri("https://quad9.net/privacy/policy/"),
        ReadOn);

    /// <summary>Cloudflare's statement, shared by its three services.</summary>
    public static ProviderLoggingStatement Cloudflare { get; } = new(
        "Cloudflare",
        IpLoggingVerdict.StatesItLogs,
        "Cloudflare will anonymize source IP addresses via IP truncation methods (last octet for IPv4 and last 80 bits for IPv6). Cloudflare will delete the truncated IP address within 25 hours.",
        new Uri("https://developers.cloudflare.com/1.1.1.1/privacy/public-dns-resolver/"),
        ReadOn,
        WhatIsLogged: "a shortened IP address",
        HowLongItIsKept: "up to 25 hours");

    /// <summary>Google Public DNS's statement.</summary>
    public static ProviderLoggingStatement Google { get; } = new(
        "Google Public DNS",
        IpLoggingVerdict.StatesItLogs,
        "Temporary logs are the only logs that store both your IP address and your DNS query. … These logs are subject to our deletion processes within 24-48 hours.",
        new Uri("https://developers.google.com/speed/public-dns/privacy"),
        ReadOn,
        WhatIsLogged: "your full IP address",
        HowLongItIsKept: "24 to 48 hours");

    /// <summary>AdGuard's statement, shared by its three public services.</summary>
    public static ProviderLoggingStatement AdGuard { get; } = new(
        "AdGuard",
        IpLoggingVerdict.PolicyDoesNotSay,
        "We keep and store an anonymous database of domains requested in the last 24 hours. There is no information whatsoever that could link any of these domain names to the original user who sent the request.",
        new Uri("https://adguard-dns.io/en/privacy.html"),
        ReadOn);

    /// <summary>One statement for each service, in the order <c>docs/dns-providers.md</c> lists them.</summary>
    public static IReadOnlyList<ProviderLoggingStatement> All { get; } = [Quad9, Cloudflare, Google, AdGuard];
}
