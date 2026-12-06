using DnsGuardian.Core.DnsConfiguration;

namespace DnsGuardian.Core.Adapters;

/// <summary>
/// What kind of adapter DNS Guardian believes it is looking at.
/// </summary>
public enum AdapterCategory
{
    /// <summary>Windows did not report enough to classify the adapter.</summary>
    Unknown = 0,

    /// <summary>A hardware wired Ethernet adapter.</summary>
    PhysicalEthernet = 1,

    /// <summary>A hardware Wi-Fi adapter.</summary>
    PhysicalWifi = 2,

    /// <summary>A cellular mobile broadband adapter.</summary>
    MobileBroadband = 3,

    /// <summary>A Bluetooth network adapter.</summary>
    Bluetooth = 4,

    /// <summary>A point-to-point or tunnel adapter, as VPN connections commonly use.</summary>
    VpnOrTunnel = 5,

    /// <summary>A software adapter, such as one created by a VPN, Hyper-V, WSL, or a virtual machine product.</summary>
    Virtual = 6,

    /// <summary>The loopback interface.</summary>
    Loopback = 7,
}

/// <summary>
/// DNS Guardian's assessment of one adapter: what it is, and whether it is one of the
/// adapters DNS Guardian would consider managing.
/// </summary>
/// <param name="Category">What kind of adapter this is.</param>
/// <param name="IsManagementCandidate">
/// True only for an active hardware Wi-Fi or Ethernet adapter. Being a candidate is not
/// permission to change anything: every DNS change remains an explicit user action.
/// </param>
/// <param name="Reason">A plain-language reason for the decision, shown in diagnostics.</param>
public sealed record AdapterManagementAssessment(
    AdapterCategory Category,
    bool IsManagementCandidate,
    string Reason);

/// <summary>
/// Decides which adapters are management candidates (PRD section 15).
/// </summary>
/// <remarks>
/// The policy is deliberately conservative. Only an adapter that Windows positively reports
/// as active hardware Wi-Fi or Ethernet is a candidate. Anything virtual, tunneled,
/// unclassifiable, or inactive is left alone, because changing DNS on a VPN or virtual
/// adapter can break the product that owns it.
/// </remarks>
public static class AdapterPolicy
{
    /// <summary>Assesses one adapter from the facts Windows reported about it.</summary>
    public static AdapterManagementAssessment Assess(NetworkAdapterDnsConfiguration adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        if (adapter.HardwareFacts is null)
        {
            return new AdapterManagementAssessment(
                AdapterCategory.Unknown,
                IsManagementCandidate: false,
                "Left alone: Windows did not report what kind of adapter this is.");
        }

        AdapterCategory category = Categorize(adapter.HardwareFacts);

        if (category is not (AdapterCategory.PhysicalEthernet or AdapterCategory.PhysicalWifi))
        {
            return new AdapterManagementAssessment(category, IsManagementCandidate: false, DescribeExclusion(category));
        }

        if (!adapter.IsOperational)
        {
            return new AdapterManagementAssessment(
                category,
                IsManagementCandidate: false,
                "Not in use: this adapter is disconnected or disabled.");
        }

        string adapterKindText = category == AdapterCategory.PhysicalWifi ? "Wi-Fi" : "Ethernet";
        return new AdapterManagementAssessment(
            category,
            IsManagementCandidate: true,
            $"Included: an active hardware {adapterKindText} adapter.");
    }

    private static AdapterCategory Categorize(NetworkAdapterHardwareFacts hardwareFacts)
    {
        // Order matters. The most specific and most conservative answers come first, so that
        // for example a Bluetooth adapter that presents itself as Ethernet is not treated
        // as wired Ethernet.
        if (hardwareFacts.InterfaceKind == AdapterInterfaceKind.Loopback)
        {
            return AdapterCategory.Loopback;
        }

        if (hardwareFacts.InterfaceKind is AdapterInterfaceKind.Tunnel or AdapterInterfaceKind.PointToPoint)
        {
            return AdapterCategory.VpnOrTunnel;
        }

        if (hardwareFacts.UsesBluetoothMedium)
        {
            return AdapterCategory.Bluetooth;
        }

        if (hardwareFacts.InterfaceKind == AdapterInterfaceKind.MobileBroadband)
        {
            return AdapterCategory.MobileBroadband;
        }

        // Hyper-V, WSL, VPN clients and virtual machine products create software adapters
        // that call themselves Ethernet. The driver's own "hardware" and "connector" flags
        // tell them apart from a real network card.
        bool isRealHardware = hardwareFacts.IsHardwareInterface && hardwareFacts.HasPhysicalConnector;
        if (!isRealHardware)
        {
            return AdapterCategory.Virtual;
        }

        return hardwareFacts.InterfaceKind switch
        {
            AdapterInterfaceKind.Ethernet => AdapterCategory.PhysicalEthernet,
            AdapterInterfaceKind.Wifi => AdapterCategory.PhysicalWifi,
            _ => AdapterCategory.Unknown,
        };
    }

    private static string DescribeExclusion(AdapterCategory category)
    {
        return category switch
        {
            AdapterCategory.Loopback => "Left alone: the loopback adapter only reaches this computer.",
            AdapterCategory.VpnOrTunnel => "Left alone: a VPN or tunnel adapter. Its DNS belongs to the VPN.",
            AdapterCategory.Bluetooth => "Left alone: a Bluetooth network adapter.",
            AdapterCategory.MobileBroadband => "Left alone: a mobile broadband adapter. Only Wi-Fi and Ethernet are managed.",
            AdapterCategory.Virtual => "Left alone: Windows does not report this as a hardware adapter. It may be created by a VPN, Hyper-V, or WSL.",
            _ => "Left alone: this adapter is not a kind DNS Guardian recognizes.",
        };
    }
}
