#if DNSGUARDIAN_SCREENSHOT_STATES
using System.Net;
using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Connectivity;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.ManagedEnvironment;
using DnsGuardian.Core.Observation;

namespace DnsGuardian.App;

/// <summary>
/// For taking screenshots of states the PC is not in. NOT PART OF ANY PACKAGE THAT IS
/// GIVEN TO ANYONE: this file compiles to nothing unless the build defines
/// DNSGUARDIAN_SCREENSHOT_STATES, which only a developer's own local build does
/// (docs/architecture.md, "Screenshots of states the PC is not in").
/// </summary>
/// <remarks>
/// The window shows states it does not have only by being handed an observation that
/// was rewritten here; everything it then draws and says comes from the same code as
/// always. Nothing is read from or written to Windows by this class, and the window
/// neither records nor notifies about a rewritten observation.
/// </remarks>
internal static class ScreenshotStates
{
    private const string Quad9Template = "https://dns.quad9.net/dns-query";
    private const string CloudflareTemplate = "https://cloudflare-dns.com/dns-query";

    /// <summary>
    /// Returns the observation rewritten for the state named in the file
    /// "screenshot-state.txt" in the given folder, or unchanged when there is no such
    /// file or it names nothing known.
    /// </summary>
    internal static DnsObservation Replace(DnsObservation observation, string folderPath)
    {
        string filePath = Path.Combine(folderPath, "screenshot-state.txt");
        if (!File.Exists(filePath))
        {
            return observation;
        }

        string[] words = File.ReadAllText(filePath).Split(';').Select(word => word.Trim()).ToArray();
        string stateName = words[0];

        // The fifth word names which connections the pictures show (request 9): one
        // Ethernet or one Wi-Fi connection, alone or with a VPN beside it.
        string connectionsShown = words.Length > 4 ? words[4] : string.Empty;
        observation = ShowConnections(observation, connectionsShown);

        ObservedNetworkAdapter? connection = observation.ManagementCandidates.FirstOrDefault();
        if (connection is null)
        {
            return observation;
        }

        IPAddress router = IPAddress.Parse("192.168.1.1");
        IPAddress cloudflare = IPAddress.Parse("1.1.1.1");
        IPAddress quad9 = IPAddress.Parse("9.9.9.9");

        return stateName switch
        {
            "Secured" => With(observation, connection, connection.Configuration with
            {
                EffectiveIpv4DnsServers = DnsGuardian.Core.Profiles.DnsProfile.Quad9Secure.Ipv4Resolvers.ToArray(),
                EffectiveIpv6DnsServers = DnsGuardian.Core.Profiles.DnsProfile.Quad9Secure.Ipv6Resolvers.ToArray(),
                Ipv4DnsServerSource = DnsServerSource.ManuallyConfigured,
                Ipv6DnsServerSource = DnsServerSource.ManuallyConfigured,
                DnsOverHttpsServerSettings = DnsGuardian.Core.Profiles.DnsProfile.Quad9Secure.AllResolvers
                    .Select(serverAddress => new DnsOverHttpsServerSetting(serverAddress, Quad9Template, false, AllowsFallbackToPlaintext: false))
                    .ToArray(),
            }),
            "PartlySecured" => With(observation, connection, Servers(connection, [cloudflare], DnsServerSource.ManuallyConfigured, new DnsOverHttpsServerSetting(cloudflare, CloudflareTemplate, false, AllowsFallbackToPlaintext: true))),
            "NotSecured" => With(observation, connection, Servers(connection, [router], DnsServerSource.AutomaticFromNetwork)),

            // A connection on Windows defaults whose DDR setting is on, no fallback.
            "NotSecuredDdrOn" => With(observation, connection, Servers(connection, [router], DnsServerSource.AutomaticFromNetwork) with
            {
                DesignatedResolverDiscovery = DesignatedResolverDiscoverySetting.OnWithoutFallback,
            }),

            // Request 17: a provider set by hand without encryption (no stop on the
            // local network), and the second of the app's own choices in use.
            "ProviderUnencrypted" => With(observation, connection, Servers(connection, [cloudflare], DnsServerSource.ManuallyConfigured)),
            "Quad9NoBlocking" => With(observation, connection, connection.Configuration with
            {
                EffectiveIpv4DnsServers = DnsGuardian.Core.Profiles.DnsProfile.Quad9WithoutMalwareBlocking.Ipv4Resolvers.ToArray(),
                EffectiveIpv6DnsServers = DnsGuardian.Core.Profiles.DnsProfile.Quad9WithoutMalwareBlocking.Ipv6Resolvers.ToArray(),
                Ipv4DnsServerSource = DnsServerSource.ManuallyConfigured,
                Ipv6DnsServerSource = DnsServerSource.ManuallyConfigured,
                DnsOverHttpsServerSettings = DnsGuardian.Core.Profiles.DnsProfile.Quad9WithoutMalwareBlocking.AllResolvers
                    .Select(serverAddress => new DnsOverHttpsServerSetting(serverAddress, DnsGuardian.Core.Profiles.DnsProfile.Quad9WithoutMalwareBlocking.DnsOverHttpsTemplate, false, AllowsFallbackToPlaintext: false))
                    .ToArray(),
            }),
            // A DNS server on the network that is not the router (owner, 2026-12-13).
            "LocalDnsServer" => With(observation, connection, Servers(connection, [IPAddress.Parse("192.168.1.53")], DnsServerSource.AutomaticFromNetwork)),
            "NotRecognized" => With(observation, connection, Servers(connection, [IPAddress.Parse("203.0.113.5")], DnsServerSource.ManuallyConfigured)),
            "NotConfirmed" => With(observation, connection, Servers(connection, [], DnsServerSource.AutomaticFromNetwork)),
            "NoInternet" => With(observation, connection, Servers(connection, [router], DnsServerSource.AutomaticFromNetwork)) with
            {
                WindowsConnectivityState = new WindowsConnectivityState(WindowsConnectivityLevel.None, observation.ObservedAtUtc),
            },
            "NoInternetServersSetByHand" => With(observation, connection, Servers(connection, [quad9], DnsServerSource.ManuallyConfigured, new DnsOverHttpsServerSetting(quad9, Quad9Template, false, AllowsFallbackToPlaintext: false))) with
            {
                WindowsConnectivityState = new WindowsConnectivityState(WindowsConnectivityLevel.ConstrainedInternetAccess, observation.ObservedAtUtc),
            },
            "Policy" => observation with { DnsOverHttpsSystemPolicy = DnsOverHttpsSystemPolicy.Prohibited },
            "Vpn" => WithVirtualAdapter(observation, "Work VPN"),
            "LongCaption" => With(observation, connection, Servers(connection, [quad9, router], DnsServerSource.ManuallyConfigured, new DnsOverHttpsServerSetting(quad9, Quad9Template, false, AllowsFallbackToPlaintext: false))),
            _ => observation,
        };
    }

    /// <summary>True when the file names anything, so that the window marks itself "Simulated".</summary>
    internal static bool IsActive(string folderPath)
    {
        return ReadWords(folderPath).Any(word => word.Length > 0 && word != "Real");
    }

    /// <summary>The theme the file's third word asks for: "Light" or "Dark". Otherwise the one Windows is set to.</summary>
    internal static Microsoft.UI.Xaml.ElementTheme FindTheme(string folderPath)
    {
        string[] words = ReadWords(folderPath);
        return (words.Length > 2 ? words[2] : string.Empty) switch
        {
            "Light" => Microsoft.UI.Xaml.ElementTheme.Light,
            "Dark" => Microsoft.UI.Xaml.ElementTheme.Dark,
            _ => Microsoft.UI.Xaml.ElementTheme.Default,
        };
    }

    /// <summary>
    /// The file's fourth word, or nothing. "ResultCard": Home shows the card of a change
    /// that set Quad9. "WaitingForApproval" or "CheckingInternet": Home shows that step
    /// of a running change. "PreviousSettings": the DNS options page shows the row
    /// Your previous settings as after a change that replaced Cloudflare. No change is
    /// run for any of them.
    /// </summary>
    internal static string FindExtra(string folderPath)
    {
        string[] words = ReadWords(folderPath);
        return words.Length > 3 ? words[3] : string.Empty;
    }

    /// <summary>
    /// The file's sixth word names a result of Quad9's test to show as if the test had
    /// been made: "TestDoh", "TestPlain", "TestOther" (another DNS service answered),
    /// "TestNamed" (the DNS service named itself), or "TestAsking" for a test that is
    /// running. No lookup is made for any of them. Null without such a word.
    /// </summary>
    internal static DnsGuardian.Core.Quad9Test.Quad9TestReport? FindQuad9TestResult(string folderPath, out bool isTestRunning)
    {
        string[] words = ReadWords(folderPath);
        string word = words.Length > 5 ? words[5] : string.Empty;
        isTestRunning = word == "TestAsking";
        DnsGuardian.Core.Quad9Test.Quad9TestOutcome? outcome = word switch
        {
            "TestDoh" => DnsGuardian.Core.Quad9Test.Quad9TestOutcome.AnsweredOverDnsOverHttps,
            "TestPlain" => DnsGuardian.Core.Quad9Test.Quad9TestOutcome.AnsweredOverPlainDns,
            "TestOther" or "TestNamed" => DnsGuardian.Core.Quad9Test.Quad9TestOutcome.AnotherServiceAnswered,
            _ => null,
        };
        if (outcome is null)
        {
            return null;
        }

        DnsGuardian.Core.Quad9Test.Quad9TestReport report = new(
            outcome.Value,
            DnsGuardian.Core.Quad9Test.Quad9ProtocolTest.DescribeOutcome(outcome.Value, null),
            new List<string> { DnsGuardian.Core.Quad9Test.Quad9ProtocolTest.CaptionUnderEveryResult });
        return word == "TestNamed"
            ? report with { NameTheDnsServiceGivesItself = "dns.google", ProviderOfThatName = "Google Public DNS" }
            : report;
    }

    /// <summary>The file's text, or nothing when there is no file. The window reads again when it changes.</summary>
    internal static string ReadFile(string folderPath)
    {
        string filePath = Path.Combine(folderPath, "screenshot-state.txt");
        try
        {
            return File.Exists(filePath) ? File.ReadAllText(filePath) : string.Empty;
        }
        catch (IOException)
        {
            // Being written at this moment. Read again at the next tick.
            return string.Empty;
        }
    }

    private static string[] ReadWords(string folderPath)
    {
        return ReadFile(folderPath).Split(';').Select(word => word.Trim()).ToArray();
    }

    /// <summary>
    /// Returns the signs of an organization rewritten when the file's second word, after
    /// a semicolon, asks for it: "NoOrganization" for a PC with no sign at all, or
    /// "Organization" for a PC joined to a domain. Otherwise unchanged.
    /// </summary>
    internal static ManagedEnvironmentSignals ReplaceSignals(ManagedEnvironmentSignals signals, string folderPath)
    {
        string filePath = Path.Combine(folderPath, "screenshot-state.txt");
        if (!File.Exists(filePath))
        {
            return signals;
        }

        string[] words = File.ReadAllText(filePath).Split(';');
        return (words.Length > 1 ? words[1].Trim() : string.Empty) switch
        {
            "NoOrganization" => new ManagedEnvironmentSignals(DomainJoinState.NotJoined, EntraJoinState.NotJoined, false, 0, 0, false),
            "Organization" => new ManagedEnvironmentSignals(DomainJoinState.Joined, EntraJoinState.NotJoined, false, 0, 0, false),
            _ => signals,
        };
    }

    private static NetworkAdapterDnsConfiguration Servers(
        ObservedNetworkAdapter connection,
        IPAddress[] ipv4Servers,
        DnsServerSource source,
        params DnsOverHttpsServerSetting[] settings)
    {
        return connection.Configuration with
        {
            EffectiveIpv4DnsServers = ipv4Servers,
            EffectiveIpv6DnsServers = Array.Empty<IPAddress>(),
            Ipv4DnsServerSource = source,
            Ipv6DnsServerSource = DnsServerSource.Unknown,
            DnsOverHttpsServerSettings = settings,
        };
    }

    private static DnsObservation With(DnsObservation observation, ObservedNetworkAdapter connection, NetworkAdapterDnsConfiguration newConfiguration)
    {
        return observation with
        {
            Adapters = observation.Adapters
                .Select(adapter => ReferenceEquals(adapter, connection)
                    ? adapter with { Configuration = newConfiguration, Assessment = AdapterPolicy.Assess(newConfiguration) }
                    : adapter)
                .ToList(),
        };
    }

    /// <summary>
    /// Leaves one of the person's own connections, shown as Ethernet or as Wi-Fi, takes
    /// away every VPN or virtual network the PC really has, and adds one when the word
    /// asks for it: "Ethernet", "Wifi", "EthernetVpn", "WifiVpn", and "EthernetVpnQuad9"
    /// or "WifiVpnQuad9" for a tunnel named like a provider. "First" in the word makes
    /// Windows prefer the tunnel ("EthernetVpnFirstQuad9"), so that the state is DNS via
    /// VPN; "Names" adds a virtual network that rules send some names to
    /// ("EthernetNames", "EthernetVpnFirstNamesQuad9"). Any other word changes nothing.
    /// </summary>
    private static DnsObservation ShowConnections(DnsObservation observation, string connectionsShown)
    {
        if (!connectionsShown.StartsWith("Ethernet", StringComparison.Ordinal) && !connectionsShown.StartsWith("Wifi", StringComparison.Ordinal))
        {
            return observation;
        }

        ObservedNetworkAdapter? connection = observation.ManagementCandidates.FirstOrDefault();
        if (connection is null)
        {
            return observation;
        }

        bool isWifi = connectionsShown.StartsWith("Wifi", StringComparison.Ordinal);
        NetworkAdapterDnsConfiguration configurationShown = connection.Configuration with
        {
            Ipv4InterfaceMetric = 25,
            Ipv6InterfaceMetric = 25,
            AdapterDisplayName = isWifi ? "Wi-Fi" : "Ethernet",

            // Details names the device; this PC's own is not for a picture.
            AdapterDescription = isWifi ? "Intel(R) Wi-Fi 6E AX211" : "Intel(R) Ethernet Controller I225-V",

            // The router of the pictures, never this PC's own gateway. "NoGateway" in
            // the word shows a connection Windows holds no gateway for.
            Ipv4DefaultGateways = connectionsShown.Contains("NoGateway", StringComparison.Ordinal) ? Array.Empty<IPAddress>() : new[] { IPAddress.Parse("192.168.1.1") },
            Ipv6DefaultGateways = Array.Empty<IPAddress>(),
            HardwareFacts = new NetworkAdapterHardwareFacts(
                isWifi ? AdapterInterfaceKind.Wifi : AdapterInterfaceKind.Ethernet,
                IsHardwareInterface: true,
                HasPhysicalConnector: true,
                UsesBluetoothMedium: false),
        };

        DnsObservation withOneConnection = observation with
        {
            Adapters = new List<ObservedNetworkAdapter>
            {
                connection with
                {
                    Configuration = configurationShown,
                    Assessment = AdapterPolicy.Assess(configurationShown),
                    InternetAccess = AdapterInternetAccess.InternetAccess,
                    IsPreferredByWindows = true,
                },
            },
            // The PC's real rules point to adapters that were just taken away.
            NameResolutionRules = new List<NameResolutionRule>(),
        };

        // "AndWifi": a Wi-Fi connection beside the first one, with a higher interface
        // metric, so that Home numbers three rows by metric ("EthernetAndWifiVpnFirst").
        if (connectionsShown.Contains("AndWifi", StringComparison.Ordinal))
        {
            NetworkAdapterDnsConfiguration wifiShown = configurationShown with
            {
                AdapterId = Guid.Parse("77777777-7777-7777-7777-777777777777"),
                AdapterDisplayName = "Wi-Fi",
                AdapterDescription = "Intel(R) Wi-Fi 6E AX211",
                Ipv4InterfaceMetric = 35,
                Ipv6InterfaceMetric = 35,
                HardwareFacts = new NetworkAdapterHardwareFacts(AdapterInterfaceKind.Wifi, IsHardwareInterface: true, HasPhysicalConnector: true, UsesBluetoothMedium: false),
            };
            withOneConnection = withOneConnection with
            {
                Adapters = withOneConnection.Adapters.Append(new ObservedNetworkAdapter(wifiShown, AdapterPolicy.Assess(wifiShown)) { InternetAccess = AdapterInternetAccess.InternetAccess }).ToList(),
            };
        }

        if (connectionsShown.Contains("Names", StringComparison.Ordinal))
        {
            withOneConnection = WithVirtualNetworkAskedForSomeNames(withOneConnection);
        }

        // "Rule": a rule for every name that sends lookups to a program on this PC,
        // and a rule for two names that leads to no VPN ("EthernetRule").
        if (connectionsShown.Contains("Rule", StringComparison.Ordinal))
        {
            List<NameResolutionRule> rules = new(withOneConnection.NameResolutionRules)
            {
                new(new List<string> { "." }, new List<IPAddress> { IPAddress.Parse("127.0.0.1") }, null),
                new(new List<string> { ".corp.example", ".intranet.example" }, new List<IPAddress> { IPAddress.Parse("10.20.0.53") }, null),
            };
            withOneConnection = withOneConnection with { NameResolutionRules = rules };
        }

        if (!connectionsShown.Contains("Vpn", StringComparison.Ordinal))
        {
            return withOneConnection;
        }

        DnsObservation withTunnel = WithVirtualAdapter(
            withOneConnection,
            connectionsShown.EndsWith("Quad9", StringComparison.Ordinal) ? "Quad9" : "Work VPN",
            interfaceMetric: connectionsShown.Contains("First", StringComparison.Ordinal) ? 5u : 50u);

        // "Twin": a second tunnel of the same product, so that the two rows on Home
        // must be told apart by the adapters' names ("EthernetVpnFirstTwinQuad9").
        return connectionsShown.Contains("Twin", StringComparison.Ordinal)
            ? WithVirtualAdapter(withTunnel, "Office", interfaceMetric: 60, adapterId: "88888888-8888-8888-8888-888888888888", dnsServer: "10.9.0.1")
            : withTunnel;
    }

    /// <summary>
    /// Adds a virtual network without DNS servers of its own and rules that send 67
    /// names to servers reached through it, as Tailscale does on the development PC.
    /// </summary>
    private static DnsObservation WithVirtualNetworkAskedForSomeNames(DnsObservation observation)
    {
        NetworkAdapterDnsConfiguration virtualNetwork = new(
            Guid.Parse("88888888-8888-8888-8888-888888888888"),
            "Tailscale",
            "Tailscale Tunnel",
            "Ethernet",
            IsOperational: true,
            Array.Empty<IPAddress>(),
            Array.Empty<IPAddress>(),
            DnsServerSource.Unknown,
            DnsServerSource.Unknown,
            Array.Empty<DnsOverHttpsServerSetting>(),
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.Ethernet, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false))
        {
            Ipv4InterfaceMetric = 5,
            Ipv6InterfaceMetric = 5,
        };

        List<string> names = new() { ".ts.net", ".tail0a1b2c.ts.net" };
        for (int zone = 64; zone < 129; zone++)
        {
            names.Add($".{zone}.100.in-addr.arpa");
        }

        return observation with
        {
            Adapters = observation.Adapters
                .Append(new ObservedNetworkAdapter(virtualNetwork, AdapterPolicy.Assess(virtualNetwork), AdapterInternetAccess.NoInternetAccess))
                .ToList(),
            NameResolutionRules = new List<NameResolutionRule>
            {
                new(names, new List<IPAddress> { IPAddress.Parse("100.100.100.100"), IPAddress.Parse("fd7a:115c:a1e0::53") }, virtualNetwork.AdapterId),
            },
        };
    }

    /// <summary>Adds a virtual adapter with an unencrypted DNS server of its own.</summary>
    private static DnsObservation WithVirtualAdapter(
        DnsObservation observation,
        string adapterName,
        uint interfaceMetric = 50,
        string adapterId = "99999999-9999-9999-9999-999999999999",
        string dnsServer = "10.8.0.1")
    {
        // Described as Windows describes a VPN's adapter: Ethernet in kind, without
        // hardware behind it.
        NetworkAdapterDnsConfiguration virtualAdapter = new(
            Guid.Parse(adapterId),
            adapterName,
            adapterName == "Work VPN" ? "Work VPN Adapter" : "WireGuard Tunnel",
            "Ethernet",
            IsOperational: true,
            new[] { IPAddress.Parse(dnsServer) },
            Array.Empty<IPAddress>(),
            DnsServerSource.ManuallyConfigured,
            DnsServerSource.Unknown,
            Array.Empty<DnsOverHttpsServerSetting>(),
            new NetworkAdapterHardwareFacts(AdapterInterfaceKind.Ethernet, IsHardwareInterface: false, HasPhysicalConnector: false, UsesBluetoothMedium: false))
        {
            Ipv4InterfaceMetric = interfaceMetric,
            Ipv6InterfaceMetric = interfaceMetric,

            // A tunnel named like a provider is shown as WireGuard's own, the other
            // ("Work VPN") as a VPN the app knows nothing more about.
            IsMadeByWireGuardDriver = adapterName != "Work VPN",
        };

        return observation with
        {
            // Windows reports a WireGuard tunnel as a connection without Internet access
            // of its own (seen on the development PC, 2026-12-10).
            Adapters = observation.Adapters
                .Append(new ObservedNetworkAdapter(virtualAdapter, AdapterPolicy.Assess(virtualAdapter), AdapterInternetAccess.NoInternetAccess))
                .ToList(),
        };
    }
}
#endif
