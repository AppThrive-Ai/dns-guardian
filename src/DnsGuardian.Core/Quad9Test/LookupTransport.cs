namespace DnsGuardian.Core.Quad9Test;

/// <summary>
/// How Windows reports that a lookup left this PC (the protocol field of the result of
/// <c>DnsQueryRaw</c>). A report about the lookups the app already makes, one at a time;
/// it says nothing about any other lookup and never decides a state.
/// </summary>
public enum LookupTransport
{
    /// <summary>
    /// Windows reported nothing: the function is missing on this Windows, the lookup got
    /// no answer, the answer was made inside Windows, or the value was one this build
    /// does not know. Nothing is said about how the lookup left.
    /// </summary>
    NotReported = 0,

    /// <summary>Unencrypted, over UDP.</summary>
    PlainUdp = 1,

    /// <summary>Unencrypted, over TCP.</summary>
    PlainTcp = 2,

    /// <summary>Encrypted, over DNS over HTTPS.</summary>
    DnsOverHttps = 3,

    /// <summary>Encrypted, over DNS over TLS.</summary>
    DnsOverTls = 4,

    /// <summary>
    /// Windows reported how the lookup left, but a VPN was asked first, so it went into the
    /// VPN's tunnel. DNS Guardian never sets this from Windows' own value, and says nothing
    /// about how the lookup left this PC or travelled on from the tunnel.
    /// </summary>
    IntoVpnTunnel = 5,
}

/// <summary>The words for how a lookup left this PC.</summary>
public static class LookupTransportDescriber
{
    /// <summary>True when Windows reported the lookup as unencrypted.</summary>
    public static bool IsUnencrypted(LookupTransport transport) => transport is LookupTransport.PlainUdp or LookupTransport.PlainTcp;

    /// <summary>
    /// The sentence after the result on "Checked with Quad9": it left unencrypted or
    /// encrypted, or null when Windows reported nothing.
    /// </summary>
    public static string? DescribeOnCheckedWithQuad9(LookupTransport transport) => transport switch
    {
        LookupTransport.PlainUdp or LookupTransport.PlainTcp => "It left this PC unencrypted.",
        LookupTransport.DnsOverHttps => "It left this PC encrypted, over DNS over HTTPS.",
        LookupTransport.DnsOverTls => "It left this PC encrypted, over DNS over TLS.",
        _ => null,
    };

    /// <summary>The value of the test lookup's row on Technical details.</summary>
    public static string DescribeOnTechnicalDetails(LookupTransport transport, bool hasTestLookupBeenMade) => transport switch
    {
        LookupTransport.PlainUdp => "Unencrypted (UDP), as Windows reported it.",
        LookupTransport.PlainTcp => "Unencrypted (TCP), as Windows reported it.",
        LookupTransport.DnsOverHttps => "Encrypted (DNS over HTTPS), as Windows reported it.",
        LookupTransport.DnsOverTls => "Encrypted (DNS over TLS), as Windows reported it.",
        LookupTransport.IntoVpnTunnel => "The lookup went into a VPN's tunnel. How it travelled from there is not known.",
        _ => hasTestLookupBeenMade
            ? "Not reported by Windows for this lookup."
            : "No test lookup has been made yet.",
    };

    /// <summary>
    /// The sentence about the test lookup on a connection's DDR line on Details, or null
    /// when Windows reported nothing.
    /// </summary>
    internal static string? DescribeOnDiscoveryLine(LookupTransport transport) => transport switch
    {
        LookupTransport.PlainUdp or LookupTransport.PlainTcp => "The last test lookup left this PC unencrypted.",
        LookupTransport.DnsOverHttps => "The last test lookup left this PC encrypted, over DNS over HTTPS.",
        LookupTransport.DnsOverTls => "The last test lookup left this PC encrypted, over DNS over TLS.",
        _ => null,
    };
}
