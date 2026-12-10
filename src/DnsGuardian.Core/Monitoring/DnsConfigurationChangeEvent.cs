using System.Net.Sockets;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Monitoring;

/// <summary>What DNS Guardian can say about who changed DNS settings (PRD section 14B).</summary>
/// <remarks>
/// Windows does not tell an app which program changed DNS settings, so there is no value
/// here that names a program. <see cref="Unknown"/> is a normal answer, not a failure.
/// </remarks>
public enum DnsChangeAttribution
{
    /// <summary>The settings changed and nothing reliable says what changed them.</summary>
    Unknown = 0,

    /// <summary>
    /// The change was seen at the end of a change DNS Guardian itself made at the user's
    /// request, on a connection DNS Guardian changes.
    /// </summary>
    DnsGuardian = 1,

    /// <summary>
    /// The servers were supplied by the network before and after, so the network supplied
    /// different ones, as happens when joining another network. No program is implied.
    /// </summary>
    NetworkContext = 2,

    /// <summary>
    /// Not a change that was seen: a note that DNS Guardian made a change at the user's
    /// request and put the previous settings back, because the connection stopped
    /// working or the provider did not answer. The settings before and after are the
    /// same, so nothing would otherwise show that it happened.
    /// </summary>
    DnsGuardianPutBack = 3,
}

/// <summary>One DNS server as recorded in the change history.</summary>
/// <param name="ServerAddress">The server address as text.</param>
/// <param name="EncryptionConfiguration">How Windows was configured to protect lookups sent to it.</param>
/// <param name="DnsOverHttpsTemplate">The DNS-over-HTTPS address set for it, or null when none was set.</param>
public sealed record RecordedDnsServer(
    string ServerAddress,
    DnsServerEncryptionConfiguration EncryptionConfiguration,
    string? DnsOverHttpsTemplate);

/// <summary>
/// The DNS configuration of one adapter as DNS Guardian last saw it, kept for comparison
/// and for the change history.
/// </summary>
/// <remarks>
/// Configuration only: an adapter, its DNS server addresses and their encryption settings.
/// Never DNS lookups, websites, or the names of networks (PRD section 23). This record is
/// only ever shown and compared. Nothing sets DNS from it.
/// </remarks>
/// <param name="AdapterId">The adapter's interface GUID: its stable identity.</param>
/// <param name="AdapterDisplayName">The connection name at the time, for display only.</param>
/// <param name="Ipv4Servers">The IPv4 DNS servers, in the order Windows uses them.</param>
/// <param name="Ipv6Servers">The IPv6 DNS servers, in order, without the Windows placeholder addresses.</param>
/// <param name="Ipv4DnsServerSource">Whether the IPv4 servers were set manually or supplied by the network.</param>
/// <param name="Ipv6DnsServerSource">Whether the IPv6 servers were set manually or supplied by the network.</param>
public sealed record RecordedAdapterDnsConfiguration(
    Guid AdapterId,
    string AdapterDisplayName,
    IReadOnlyList<RecordedDnsServer> Ipv4Servers,
    IReadOnlyList<RecordedDnsServer> Ipv6Servers,
    DnsServerSource Ipv4DnsServerSource,
    DnsServerSource Ipv6DnsServerSource)
{
    /// <summary>The longest text kept for a name or a DNS-over-HTTPS address.</summary>
    public const int MaximumTextLength = 512;

    /// <summary>
    /// True when the adapter was a VPN or virtual network when this was recorded. A DNS
    /// server at a private address on such an adapter is the far end of the tunnel, not
    /// the person's router, and History must not call it that. False in entries recorded
    /// before this was kept. Not part of what is compared: it is not a DNS setting.
    /// </summary>
    public bool IsVpnOrVirtualNetwork { get; init; }

    /// <summary>True when the adapter has at least one DNS server.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasDnsServers => Ipv4Servers.Count > 0 || Ipv6Servers.Count > 0;

    /// <summary>Records what was observed for one adapter.</summary>
    public static RecordedAdapterDnsConfiguration FromObservedAdapter(ObservedNetworkAdapter observedAdapter)
    {
        ArgumentNullException.ThrowIfNull(observedAdapter);

        return new RecordedAdapterDnsConfiguration(
            observedAdapter.Configuration.AdapterId,
            Truncate(observedAdapter.Configuration.AdapterDisplayName),
            RecordServers(observedAdapter, AddressFamily.InterNetwork),
            RecordServers(observedAdapter, AddressFamily.InterNetworkV6),
            observedAdapter.Configuration.Ipv4DnsServerSource,
            observedAdapter.Configuration.Ipv6DnsServerSource)
        {
            IsVpnOrVirtualNetwork = observedAdapter.Assessment.Category is Adapters.AdapterCategory.VpnOrTunnel or Adapters.AdapterCategory.Virtual,
        };
    }

    /// <summary>
    /// True when the other record has the same DNS servers, encryption settings and
    /// sources. The connection name is not part of the DNS configuration. A source Windows
    /// could not report is not counted as a difference, because it says nothing either way.
    /// </summary>
    public bool HasSameDnsConfigurationAs(RecordedAdapterDnsConfiguration other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return Ipv4Servers.SequenceEqual(other.Ipv4Servers)
            && Ipv6Servers.SequenceEqual(other.Ipv6Servers)
            && !IsSourceDifferent(Ipv4DnsServerSource, other.Ipv4DnsServerSource)
            && !IsSourceDifferent(Ipv6DnsServerSource, other.Ipv6DnsServerSource);
    }

    /// <summary>Compares every member, including the server lists item by item.</summary>
    public bool Equals(RecordedAdapterDnsConfiguration? other)
    {
        return other is not null
            && AdapterId == other.AdapterId
            && AdapterDisplayName == other.AdapterDisplayName
            && Ipv4Servers.SequenceEqual(other.Ipv4Servers)
            && Ipv6Servers.SequenceEqual(other.Ipv6Servers)
            && Ipv4DnsServerSource == other.Ipv4DnsServerSource
            && Ipv6DnsServerSource == other.Ipv6DnsServerSource;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(AdapterId, AdapterDisplayName, Ipv4Servers.Count, Ipv6Servers.Count, Ipv4DnsServerSource, Ipv6DnsServerSource);
    }

    internal static bool IsSourceDifferent(DnsServerSource firstSource, DnsServerSource secondSource)
    {
        return firstSource != secondSource
            && firstSource != DnsServerSource.Unknown
            && secondSource != DnsServerSource.Unknown;
    }

    private static List<RecordedDnsServer> RecordServers(ObservedNetworkAdapter observedAdapter, AddressFamily addressFamily)
    {
        List<RecordedDnsServer> recordedServers = [];
        foreach (ObservedDnsServer observedServer in observedAdapter.GetDnsServers(addressFamily))
        {
            // The placeholder addresses are not servers anyone configured. Windows adds and
            // removes them by itself, which is not a change worth recording.
            if (observedServer.IsWindowsPlaceholderAddress)
            {
                continue;
            }

            string? dnsOverHttpsTemplate = observedAdapter.Configuration.DnsOverHttpsServerSettings
                .Where(setting => setting.ServerAddress.Equals(observedServer.ServerAddress))
                .Select(setting => setting.DnsOverHttpsTemplate)
                .FirstOrDefault(template => !string.IsNullOrWhiteSpace(template));

            recordedServers.Add(new RecordedDnsServer(
                observedServer.ServerAddress.ToString(),
                observedServer.EncryptionConfiguration,
                dnsOverHttpsTemplate is null ? null : Truncate(dnsOverHttpsTemplate)));
        }

        return recordedServers;
    }

    private static string Truncate(string text)
    {
        return text.Length <= MaximumTextLength ? text : text[..MaximumTextLength];
    }
}

/// <summary>
/// One observed change of an adapter's DNS configuration (PRD section 14B). An entry of the
/// local change history.
/// </summary>
/// <param name="ObservedAtUtc">When DNS Guardian saw the new configuration. The change happened at or before this time.</param>
/// <param name="PreviousConfiguration">What the adapter had when last seen, or null for an adapter DNS Guardian had not seen before.</param>
/// <param name="NewConfiguration">What the adapter has now. Carries the adapter's identity and name.</param>
/// <param name="Trigger">Why DNS Guardian looked when it saw the change.</param>
/// <param name="Attribution">What can reliably be said about who made the change.</param>
public sealed record DnsConfigurationChangeEvent(
    DateTimeOffset ObservedAtUtc,
    RecordedAdapterDnsConfiguration? PreviousConfiguration,
    RecordedAdapterDnsConfiguration NewConfiguration,
    ObservationTrigger Trigger,
    DnsChangeAttribution Attribution);
