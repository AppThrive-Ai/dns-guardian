namespace DnsGuardian.Core.DnsConfiguration;

/// <summary>
/// Where an adapter's DNS server addresses come from.
/// </summary>
public enum DnsServerSource
{
    /// <summary>The source could not be determined. Never treat this as automatic or manual.</summary>
    Unknown = 0,

    /// <summary>The network supplies the DNS servers (for example through DHCP or router advertisements).</summary>
    AutomaticFromNetwork = 1,

    /// <summary>DNS servers are configured manually on the adapter.</summary>
    ManuallyConfigured = 2,
}
