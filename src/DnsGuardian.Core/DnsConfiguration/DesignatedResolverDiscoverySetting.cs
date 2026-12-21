namespace DnsGuardian.Core.DnsConfiguration;

/// <summary>
/// Windows' setting for Discovery of Designated Resolvers (DDR, RFC 9462) on one network
/// adapter: whether Windows asks the adapter's unencrypted DNS servers for an encrypted
/// service and, if a service is found and proves it belongs to the server, uses it.
/// </summary>
/// <remarks>
/// <para>
/// This describes how Windows is <em>configured</em>. Windows documents no reading that says
/// whether discovery succeeded or whether a lookup was encrypted, so this setting is never
/// evidence of encryption: a connection with DDR on is still <c>DNS Not Secured</c>
/// (PRD section 6A, docs/security-model.md).
/// </para>
/// <para>
/// <see cref="Flags"/> holds Windows' own value (the <c>EncryptedDnsAdapterFlags</c> member of
/// <c>DNS_INTERFACE_SETTINGS4</c>). The bit values are those of the <c>DNS_DDR_ADAPTER_*</c>
/// constants; a Windows-side test checks that they agree.
/// </para>
/// </remarks>
/// <param name="Flags">The adapter's DDR flags as Windows reports them.</param>
public sealed record DesignatedResolverDiscoverySetting(uint Flags)
{
    /// <summary>DDR is performed on the adapter's unencrypted servers (<c>DNS_DDR_ADAPTER_ENABLE</c>).</summary>
    public const uint EnabledFlag = 1;

    /// <summary>
    /// When the discovered service fails, lookups may fall back to unencrypted DNS
    /// (<c>DNS_DDR_ADAPTER_ENABLE_UDP_FALLBACK</c>). Off by default in Windows.
    /// </summary>
    public const uint AllowsFallbackToPlaintextFlag = 2;

    /// <summary>DDR off, as Windows ships it.</summary>
    public static DesignatedResolverDiscoverySetting Off { get; } = new(0);

    /// <summary>DDR on with Windows' default of no fallback to unencrypted DNS.</summary>
    public static DesignatedResolverDiscoverySetting OnWithoutFallback { get; } = new(EnabledFlag);

    /// <summary>True when Windows performs DDR on the adapter's unencrypted servers.</summary>
    public bool IsOn => (Flags & EnabledFlag) != 0;

    /// <summary>True when Windows may fall back to unencrypted DNS after a failed discovered service.</summary>
    public bool AllowsFallbackToPlaintext => (Flags & AllowsFallbackToPlaintextFlag) != 0;
}
