using System.Net;

namespace DnsGuardian.Core.DnsConfiguration;

/// <summary>
/// The DNS-over-HTTPS setting Windows holds for one DNS server address on one adapter.
/// </summary>
/// <remarks>
/// This describes how Windows is <em>configured</em>. It is not evidence that queries are
/// actually encrypted on the wire (PRD section 21: "Configured is not synonymous with Verified").
/// </remarks>
/// <param name="ServerAddress">The DNS server address the setting applies to.</param>
/// <param name="DnsOverHttpsTemplate">The DoH URI template, or null when Windows resolves it from its known-server list.</param>
/// <param name="UsesWindowsKnownServerTemplate">True when Windows is told to upgrade using its own known-server template for this address.</param>
/// <param name="AllowsFallbackToPlaintext">True when Windows may fall back to unencrypted DNS for this server.</param>
public sealed record DnsOverHttpsServerSetting(
    IPAddress ServerAddress,
    string? DnsOverHttpsTemplate,
    bool UsesWindowsKnownServerTemplate,
    bool AllowsFallbackToPlaintext);
