using System.Net;
using System.Net.Sockets;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Observation;

/// <summary>Why DNS Guardian looked at the system.</summary>
public enum ObservationTrigger
{
    /// <summary>The first observation after the app started.</summary>
    Startup = 0,

    /// <summary>The user asked to verify now.</summary>
    UserRequested = 1,

    /// <summary>Windows reported that network status changed.</summary>
    WindowsNetworkStatusChanged = 2,

    /// <summary>Windows DNS configuration may have changed.</summary>
    DnsConfigurationChangeSignal = 3,
}

/// <summary>How Windows is configured to protect queries sent to one DNS server.</summary>
/// <remarks>
/// This is configuration, not proof of what happens on the network (PRD section 21).
/// </remarks>
public enum DnsServerEncryptionConfiguration
{
    /// <summary>No encryption is configured. Queries to this server are sent unencrypted.</summary>
    NotConfigured = 0,

    /// <summary>DNS over HTTPS is configured, but Windows may fall back to unencrypted DNS.</summary>
    DnsOverHttpsWithPlaintextFallback = 1,

    /// <summary>DNS over HTTPS is configured and Windows may not fall back to unencrypted DNS.</summary>
    DnsOverHttpsRequired = 2,
}

/// <summary>One DNS server an adapter uses, with its configured encryption.</summary>
/// <param name="ServerAddress">The DNS server address.</param>
/// <param name="EncryptionConfiguration">How Windows is configured to protect queries to it.</param>
public sealed record ObservedDnsServer(
    IPAddress ServerAddress,
    DnsServerEncryptionConfiguration EncryptionConfiguration)
{
    private static readonly IPAddress[] WindowsPlaceholderAddresses =
    [
        IPAddress.Parse("fec0:0:0:ffff::1"),
        IPAddress.Parse("fec0:0:0:ffff::2"),
        IPAddress.Parse("fec0:0:0:ffff::3"),
    ];

    /// <summary>
    /// True for the three fixed IPv6 addresses Windows lists as DNS servers on an adapter
    /// that was given no IPv6 DNS server. They are leftovers of a withdrawn standard and
    /// are not servers anyone configured, so they are not evidence that an adapter has its
    /// own DNS.
    /// </summary>
    public bool IsWindowsPlaceholderAddress => WindowsPlaceholderAddresses.Contains(ServerAddress);
}

/// <summary>One adapter as observed: its DNS configuration and DNS Guardian's assessment of it.</summary>
/// <param name="Configuration">What Windows reported.</param>
/// <param name="Assessment">Whether DNS Guardian considers it a management candidate, and why.</param>
public sealed record ObservedNetworkAdapter(
    NetworkAdapterDnsConfiguration Configuration,
    AdapterManagementAssessment Assessment)
{
    /// <summary>
    /// The DNS servers this adapter uses for one address family, each paired with the
    /// encryption Windows is configured to use for it.
    /// </summary>
    /// <param name="addressFamily">IPv4 or IPv6.</param>
    public IReadOnlyList<ObservedDnsServer> GetDnsServers(AddressFamily addressFamily)
    {
        IReadOnlyList<IPAddress> serverAddresses = addressFamily == AddressFamily.InterNetworkV6
            ? Configuration.EffectiveIpv6DnsServers
            : Configuration.EffectiveIpv4DnsServers;

        List<ObservedDnsServer> observedServers = [];
        foreach (IPAddress serverAddress in serverAddresses)
        {
            observedServers.Add(new ObservedDnsServer(serverAddress, DetermineEncryptionConfiguration(serverAddress)));
        }

        return observedServers;
    }

    private DnsServerEncryptionConfiguration DetermineEncryptionConfiguration(IPAddress serverAddress)
    {
        DnsOverHttpsServerSetting? matchingSetting = Configuration.DnsOverHttpsServerSettings
            .FirstOrDefault(setting => setting.ServerAddress.Equals(serverAddress));

        if (matchingSetting is null)
        {
            return DnsServerEncryptionConfiguration.NotConfigured;
        }

        return matchingSetting.AllowsFallbackToPlaintext
            ? DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback
            : DnsServerEncryptionConfiguration.DnsOverHttpsRequired;
    }
}

/// <summary>
/// Everything DNS Guardian read from Windows at one moment. Read-only facts: no verdict.
/// </summary>
/// <param name="ObservedAtUtc">When the observation was made.</param>
/// <param name="Trigger">Why the observation was made.</param>
/// <param name="WindowsConnectivityState">The connectivity state Windows reported.</param>
/// <param name="Adapters">Every adapter Windows reported, with DNS Guardian's assessment.</param>
public sealed record DnsObservation(
    DateTimeOffset ObservedAtUtc,
    ObservationTrigger Trigger,
    WindowsConnectivityState WindowsConnectivityState,
    IReadOnlyList<ObservedNetworkAdapter> Adapters)
{
    /// <summary>The active hardware Wi-Fi and Ethernet adapters.</summary>
    public IEnumerable<ObservedNetworkAdapter> ManagementCandidates =>
        Adapters.Where(adapter => adapter.Assessment.IsManagementCandidate);

    /// <summary>
    /// Active VPN, tunnel, or virtual adapters that have their own DNS servers. While one is
    /// present DNS Guardian must not assume it owns DNS (PRD section 17). This is an
    /// indication only: it does not prove a VPN is in use, and a VPN that directs DNS some
    /// other way (for example through Windows name-resolution policy) is not found by it.
    /// </summary>
    public IEnumerable<ObservedNetworkAdapter> ActiveVpnOrVirtualAdaptersWithDns =>
        Adapters.Where(adapter =>
            adapter.Configuration.IsOperational
            && adapter.Assessment.Category is AdapterCategory.VpnOrTunnel or AdapterCategory.Virtual
            && HasConfiguredDnsServer(adapter));

    private static bool HasConfiguredDnsServer(ObservedNetworkAdapter adapter)
    {
        return adapter.GetDnsServers(AddressFamily.InterNetwork)
            .Concat(adapter.GetDnsServers(AddressFamily.InterNetworkV6))
            .Any(server => !server.IsWindowsPlaceholderAddress);
    }
}
