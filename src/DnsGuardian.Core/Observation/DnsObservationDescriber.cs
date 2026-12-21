using System.Globalization;
using System.Net.Sockets;
using System.Text;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Observation;

/// <summary>
/// Turns an observation into the plain-language text the app shows.
/// </summary>
/// <remarks>
/// The wording follows two rules. It reports configuration, never a claim about what happens
/// on the network ("configured", not "encrypted"). And it describes what Windows reports,
/// never a conclusion Windows did not reach (a constrained network "may require sign-in";
/// it is not called a captive portal).
/// </remarks>
public static class DnsObservationDescriber
{
    /// <summary>Describes the connectivity state Windows reported.</summary>
    public static string DescribeConnectivity(WindowsConnectivityState connectivityState)
    {
        ArgumentNullException.ThrowIfNull(connectivityState);

        return connectivityState.ConnectivityLevel switch
        {
            WindowsConnectivityLevel.InternetAccess => "Connected. Windows reports Internet access.",
            WindowsConnectivityLevel.ConstrainedInternetAccess =>
                "Limited. Windows reports limited Internet access. This network may require you to sign in, as guest and hotel Wi-Fi often do.",
            WindowsConnectivityLevel.LocalAccess => "No Internet. Windows reports a local network connection only.",
            _ => "No Internet. Windows reports no network connection.",
        };
    }

    /// <summary>Says in plain words why an observation was made.</summary>
    public static string DescribeTrigger(ObservationTrigger trigger)
    {
        return trigger switch
        {
            ObservationTrigger.Startup => "made when DNS Guardian started",
            ObservationTrigger.UserRequested => "requested with Check again",
            ObservationTrigger.WindowsNetworkStatusChanged => "made because Windows reported a network change",
            ObservationTrigger.DnsConfigurationChangeSignal => "made because DNS settings may have changed",
            ObservationTrigger.SystemResumed => "made because the PC woke from sleep",
            ObservationTrigger.HeldNotificationDue => "made after a notification was held back",
            ObservationTrigger.OwnDnsChange => "made for a DNS change you chose in DNS Guardian",
            ObservationTrigger.WindowShownAgain => "made when the window was opened again",
            _ => "made for an unknown reason",
        };
    }

    /// <summary>Names the active hardware Wi-Fi and Ethernet connections.</summary>
    public static string DescribeActiveConnections(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<string> connectionDescriptions = observation.ManagementCandidates
            .Select(adapter => $"{adapter.Configuration.AdapterDisplayName} ({DescribeCategory(adapter)})")
            .ToList();

        return connectionDescriptions.Count == 0
            ? "No active Wi-Fi or Ethernet connection."
            : string.Join("; ", connectionDescriptions);
    }

    /// <summary>
    /// Describes the DNS servers of the active Wi-Fi and Ethernet connections for one address
    /// family, with the encryption configured for each server.
    /// </summary>
    /// <param name="observation">The observation to describe.</param>
    /// <param name="addressFamily">IPv4 or IPv6.</param>
    public static string DescribeDnsServers(DnsObservation observation, AddressFamily addressFamily)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<string> adapterDescriptions = [];
        foreach (ObservedNetworkAdapter adapter in observation.ManagementCandidates)
        {
            adapterDescriptions.Add($"{adapter.Configuration.AdapterDisplayName}: {DescribeAdapterDnsServers(adapter, addressFamily)}");
        }

        return adapterDescriptions.Count == 0
            ? "No active Wi-Fi or Ethernet connection."
            : string.Join(Environment.NewLine, adapterDescriptions);
    }

    /// <summary>
    /// Describes whether a VPN or virtual network adapter with its own DNS is active. This is
    /// an indication, worded as one.
    /// </summary>
    public static string DescribeVpnIndication(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        // An adapter can carry any name, also a provider's. In a sentence it is introduced
        // by its kind and set in quotation marks, so that it is not read as anything else.
        List<string> adapterNames = observation.ActiveVpnOrVirtualAdaptersWithDns
            .Select(adapter => $"\"{adapter.Configuration.AdapterDisplayName}\"")
            .ToList();

        return adapterNames.Count == 0
            ? "No VPN or virtual network adapter with its own DNS servers was found. A VPN that directs DNS another way is not detected in this version."
            : $"Possibly in use: the VPN or virtual network {string.Join(" and ", adapterNames)}. A VPN or virtual network with its own DNS servers is active, so some DNS may be handled by it rather than by the connections above.";
    }

    /// <summary>Describes every adapter Windows reported, for the diagnostics section.</summary>
    public static string DescribeAllAdapters(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        StringBuilder description = new();

        foreach (ObservedNetworkAdapter adapter in OrderForReading(observation))
        {
            NetworkAdapterDnsConfiguration configuration = adapter.Configuration;

            // Windows lists many inactive entries, most of them internal layers of a real
            // adapter. They get one line each so the active adapters stay readable.
            if (!configuration.IsOperational)
            {
                description.AppendLine(CultureInfo.CurrentCulture, $"{configuration.AdapterDisplayName}  [{DescribeCategory(adapter)}, not active]  {configuration.AdapterDescription}");
                continue;
            }

            description.AppendLine(CultureInfo.CurrentCulture, $"{configuration.AdapterDisplayName}  [{DescribeCategory(adapter)}, {(configuration.IsOperational ? "active" : "not active")}]");
            description.AppendLine(CultureInfo.CurrentCulture, $"  {adapter.Assessment.Reason}");
            if (HasSource(adapter))
            {
                description.AppendLine(CultureInfo.CurrentCulture, $"  From: {Adapters.AdapterSourceDescriber.Describe(configuration)}");
            }

            description.AppendLine(CultureInfo.CurrentCulture, $"  Device: {configuration.AdapterDescription}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  Adapter ID: {configuration.AdapterId}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  IPv4 DNS: {DescribeAdapterDnsServers(adapter, AddressFamily.InterNetwork)}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  IPv6 DNS: {DescribeAdapterDnsServers(adapter, AddressFamily.InterNetworkV6)}");
            description.AppendLine(CultureInfo.CurrentCulture, $"  {DesignatedResolverDiscoveryDescriber.TechnicalDetailsLabel}: {DesignatedResolverDiscoveryDescriber.DescribeForTechnicalDetails(configuration.DesignatedResolverDiscovery, configuration.IsComputerWideDesignatedResolverDiscoveryOn)}");
            description.AppendLine();
        }

        return description.ToString().TrimEnd();
    }

    /// <summary>
    /// The same facts as <see cref="DescribeAllAdapters"/>, adapter by adapter and fact by
    /// fact, for a page that shows each as a label and a value. The adapters come in the
    /// same order.
    /// </summary>
    public static IReadOnlyList<AdapterFacts> DescribeAdapterFacts(DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);

        List<AdapterFacts> adapters = [];
        foreach (ObservedNetworkAdapter adapter in OrderForReading(observation))
        {
            NetworkAdapterDnsConfiguration configuration = adapter.Configuration;
            List<AdapterFact> facts =
            [
                new("Kind", $"{DescribeCategory(adapter)}, {(configuration.IsOperational ? "active" : "not active")}"),
            ];

            // An adapter that is not active gets its kind and its device, as it gets one
            // line in the text.
            if (configuration.IsOperational)
            {
                // The reason reads "Included: ..." or "Not included: ...": its first
                // words are the label.
                string reason = adapter.Assessment.Reason;
                int endOfLabel = reason.IndexOf(": ", StringComparison.Ordinal);
                facts.Add(endOfLabel > 0
                    ? new AdapterFact(reason[..endOfLabel], reason[(endOfLabel + 2)..])
                    : new AdapterFact("Reason", reason));
            }

            if (HasSource(adapter))
            {
                facts.Add(new AdapterFact("From", Adapters.AdapterSourceDescriber.Describe(configuration)));
            }

            facts.Add(new AdapterFact("Device", configuration.AdapterDescription));
            if (configuration.IsOperational)
            {
                facts.Add(new AdapterFact("Adapter ID", configuration.AdapterId.ToString()));
                facts.Add(new AdapterFact("IPv4 DNS", DescribeAdapterDnsServers(adapter, AddressFamily.InterNetwork)));
                facts.Add(new AdapterFact("IPv6 DNS", DescribeAdapterDnsServers(adapter, AddressFamily.InterNetworkV6)));
                facts.Add(new AdapterFact(
                    DesignatedResolverDiscoveryDescriber.TechnicalDetailsLabel,
                    DesignatedResolverDiscoveryDescriber.DescribeForTechnicalDetails(configuration.DesignatedResolverDiscovery, configuration.IsComputerWideDesignatedResolverDiscoveryOn)));
            }

            adapters.Add(new AdapterFacts(configuration.AdapterDisplayName, facts));
        }

        return adapters;
    }

    /// <summary>
    /// Where an adapter comes from is said for an active VPN or virtual network: for a
    /// hardware adapter the question does not arise.
    /// </summary>
    private static bool HasSource(ObservedNetworkAdapter adapter)
    {
        return adapter.Configuration.IsOperational
            && adapter.Assessment.Category is Adapters.AdapterCategory.VpnOrTunnel or Adapters.AdapterCategory.Virtual;
    }

    // Candidates first, then other active adapters, then the rest: the order a reader cares about.
    private static IOrderedEnumerable<ObservedNetworkAdapter> OrderForReading(DnsObservation observation)
    {
        return observation.Adapters
            .OrderByDescending(adapter => adapter.Assessment.IsManagementCandidate)
            .ThenByDescending(adapter => adapter.Configuration.IsOperational)
            .ThenBy(adapter => adapter.Configuration.AdapterDisplayName, StringComparer.CurrentCultureIgnoreCase);
    }

    private static string DescribeAdapterDnsServers(ObservedNetworkAdapter adapter, AddressFamily addressFamily)
    {
        IReadOnlyList<ObservedDnsServer> dnsServers = adapter.GetDnsServers(addressFamily);
        if (dnsServers.Count == 0)
        {
            return "none";
        }

        DnsServerSource serverSource = addressFamily == AddressFamily.InterNetworkV6
            ? adapter.Configuration.Ipv6DnsServerSource
            : adapter.Configuration.Ipv4DnsServerSource;

        string serverList = string.Join(", ", dnsServers.Select(DescribeServer));
        return $"{serverList}. {DescribeSource(serverSource)}";
    }

    private static string DescribeServer(ObservedDnsServer server)
    {
        return server.IsWindowsPlaceholderAddress
            ? $"{server.ServerAddress} (Windows placeholder, not a configured server)"
            : $"{server.ServerAddress} ({DescribeEncryption(server.EncryptionConfiguration)})";
    }

    internal static string DescribeEncryption(DnsServerEncryptionConfiguration encryptionConfiguration)
    {
        return encryptionConfiguration switch
        {
            DnsServerEncryptionConfiguration.DnsOverHttpsRequired => "DNS over HTTPS required",
            DnsServerEncryptionConfiguration.DnsOverHttpsWithPlaintextFallback => "DNS over HTTPS, unencrypted fallback allowed",
            DnsServerEncryptionConfiguration.NotConfigured => "no encryption",
            _ => "encryption not confirmed",
        };
    }

    internal static string DescribeSource(DnsServerSource serverSource)
    {
        return serverSource switch
        {
            DnsServerSource.ManuallyConfigured => "Set manually on this PC.",
            DnsServerSource.AutomaticFromNetwork => "Provided by the network.",
            _ => "Source unknown.",
        };
    }

    internal static string DescribeCategory(ObservedNetworkAdapter adapter)
    {
        return adapter.Assessment.Category switch
        {
            Adapters.AdapterCategory.PhysicalEthernet => "Ethernet",
            Adapters.AdapterCategory.PhysicalWifi => "Wi-Fi",
            Adapters.AdapterCategory.MobileBroadband => "mobile broadband",
            Adapters.AdapterCategory.Bluetooth => "Bluetooth",
            Adapters.AdapterCategory.VpnOrTunnel => "VPN or tunnel",
            Adapters.AdapterCategory.Virtual => "software or virtual",
            Adapters.AdapterCategory.Loopback => "loopback",
            _ => "unknown kind",
        };
    }
}

/// <summary>One fact about a network adapter, as a label and a value.</summary>
/// <param name="Label">What the fact is, for example "Device".</param>
/// <param name="Value">The fact.</param>
public sealed record AdapterFact(string Label, string Value);

/// <summary>Everything the Technical details page says about one network adapter.</summary>
/// <param name="AdapterName">The adapter's name in Windows.</param>
/// <param name="Facts">Its facts, in the order they are read.</param>
public sealed record AdapterFacts(string AdapterName, IReadOnlyList<AdapterFact> Facts);
