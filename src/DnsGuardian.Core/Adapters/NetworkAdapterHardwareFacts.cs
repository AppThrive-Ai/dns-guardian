namespace DnsGuardian.Core.Adapters;

/// <summary>
/// The kind of network interface Windows reports for an adapter.
/// </summary>
public enum AdapterInterfaceKind
{
    /// <summary>Windows reported a kind DNS Guardian does not classify.</summary>
    Other = 0,

    /// <summary>Wired Ethernet. Many virtual adapters also present themselves as Ethernet.</summary>
    Ethernet = 1,

    /// <summary>Wi-Fi (IEEE 802.11).</summary>
    Wifi = 2,

    /// <summary>Cellular mobile broadband.</summary>
    MobileBroadband = 3,

    /// <summary>A point-to-point link, as used by dial-up and many VPN connections.</summary>
    PointToPoint = 4,

    /// <summary>A tunnel that carries traffic inside another connection.</summary>
    Tunnel = 5,

    /// <summary>The loopback interface, which only reaches this computer.</summary>
    Loopback = 6,
}

/// <summary>
/// Facts Windows reports about what an adapter physically is.
/// </summary>
/// <remarks>
/// These come from the network driver, not from the adapter's display name, which a user or
/// any program can change (PRD section 15: "Do not identify adapters solely by display name").
/// </remarks>
/// <param name="InterfaceKind">The kind of interface.</param>
/// <param name="IsHardwareInterface">True when the driver says the adapter is backed by real hardware rather than software.</param>
/// <param name="HasPhysicalConnector">True when the driver says the adapter has a physical connection point (a socket or a radio).</param>
/// <param name="UsesBluetoothMedium">True when the adapter communicates over Bluetooth.</param>
public sealed record NetworkAdapterHardwareFacts(
    AdapterInterfaceKind InterfaceKind,
    bool IsHardwareInterface,
    bool HasPhysicalConnector,
    bool UsesBluetoothMedium);
