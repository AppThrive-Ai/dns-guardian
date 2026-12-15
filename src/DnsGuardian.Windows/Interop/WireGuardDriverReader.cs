using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;
using Windows.Win32.Devices.Properties;

namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Tells whether Windows reports that an adapter's device is run by WireGuard's own
/// kernel driver, using the documented configuration manager functions
/// <c>CM_Locate_DevNodeW</c> and <c>CM_Get_DevNode_PropertyW</c>. Read-only; needs no
/// elevation.
/// </summary>
/// <remarks>
/// <para>
/// Why it is read (request 16): a tunnel made by that driver cannot carry anything
/// unencrypted. WireGuard's transport packets are always sealed with ChaCha20-Poly1305
/// and the protocol has no message for unencrypted data
/// (https://www.wireguard.com/protocol/). So Home may draw such a tunnel's stretch as
/// encrypted. Nothing else follows from it: DNS Guardian still cannot see what happens
/// beyond the tunnel.
/// </para>
/// <para>
/// What is read: the driver service of the device <c>SWD\WireGuard\{adapter GUID}</c>,
/// which is where WireGuard's driver (WireGuardNT, <c>wireguard.sys</c>) creates its
/// adapters, under the interface GUID (seen on the development PC, 2026-12-10). The
/// service must be <c>WireGuard</c>. This is the driver, not a product name and not the
/// driver's publisher: Wintun (<c>wintun.sys</c>, service <c>wintun</c>), a general
/// tunnel driver from the same publisher that Tailscale and others use, only hands
/// packets to a program and encrypts nothing itself (https://www.wintun.net/), and is
/// not accepted.
/// </para>
/// <para>
/// A driver can be installed only with administrator rights, so the name of a driver
/// service is not something an ordinary program can fake. It informs a drawing and
/// never a decision about DNS.
/// </para>
/// </remarks>
internal static class WireGuardDriverReader
{
    /// <summary>The service name of WireGuard's kernel driver for Windows.</summary>
    internal const string WireGuardDriverService = "WireGuard";

    /// <summary>Tells whether the adapter's device is run by WireGuard's kernel driver.</summary>
    /// <param name="adapterId">The adapter's interface GUID.</param>
    /// <returns>True only when Windows reports exactly that. False for every other adapter and whenever Windows reports nothing.</returns>
    internal static unsafe bool IsMadeByWireGuardDriver(Guid adapterId)
    {
        string deviceInstanceId = $@"SWD\WireGuard\{adapterId:B}";
        uint deviceNode;
        fixed (char* deviceInstanceIdPointer = deviceInstanceId)
        {
            if (PInvoke.CM_Locate_DevNode(out deviceNode, deviceInstanceIdPointer, CM_LOCATE_DEVNODE_FLAGS.CM_LOCATE_DEVNODE_NORMAL) != CONFIGRET.CR_SUCCESS)
            {
                return false;
            }
        }

        // A service name is short. A longer one is not the one looked for.
        const int MostCharacters = 64;
        Span<byte> serviceNameBytes = stackalloc byte[MostCharacters * sizeof(char)];
        uint sizeInBytes = (uint)serviceNameBytes.Length;
        CONFIGRET result = PInvoke.CM_Get_DevNode_Property(
            deviceNode,
            PInvoke.DEVPKEY_Device_Service,
            out DEVPROPTYPE propertyType,
            serviceNameBytes,
            ref sizeInBytes,
            0);
        if (result != CONFIGRET.CR_SUCCESS || propertyType != DEVPROPTYPE.DEVPROP_TYPE_STRING || sizeInBytes > serviceNameBytes.Length)
        {
            return false;
        }

        string service = MemoryMarshal.Cast<byte, char>(serviceNameBytes[..(int)sizeInBytes]).ToString().TrimEnd('\0');
        return IsWireGuardDriverService(service);
    }

    /// <summary>Compares a driver service name with that of WireGuard's kernel driver. Service names do not differ by case in Windows.</summary>
    internal static bool IsWireGuardDriverService(string serviceName)
    {
        return string.Equals(serviceName, WireGuardDriverService, StringComparison.OrdinalIgnoreCase);
    }
}
