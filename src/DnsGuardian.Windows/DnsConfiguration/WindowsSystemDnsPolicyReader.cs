using DnsGuardian.Core.Observation;
using Microsoft.Win32;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Reads the computer-wide Group Policy setting "Configure DNS over HTTPS (DoH) name
/// resolution". Read-only; needs no elevation.
/// </summary>
/// <remarks>
/// Group Policy stores its settings in the registry under the Policies key, which is where
/// this reads the value. An organization, or an administrator of this PC, sets it. It
/// overrides the per-connection encryption settings, so ignoring it could show a connection
/// as encrypted when policy has switched encryption off.
/// </remarks>
public sealed class WindowsSystemDnsPolicyReader : ISystemDnsPolicyReader
{
    private const string DnsClientPolicyKeyPath = @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient";
    private const string DnsOverHttpsPolicyValueName = "DoHPolicy";

    /// <inheritdoc />
    public DnsOverHttpsSystemPolicy ReadDnsOverHttpsSystemPolicy()
    {
        using RegistryKey? policyKey = Registry.LocalMachine.OpenSubKey(DnsClientPolicyKeyPath, writable: false);
        return InterpretPolicyValue(policyKey?.GetValue(DnsOverHttpsPolicyValueName));
    }

    /// <summary>
    /// Converts the stored value. The policy defines 1 as prohibit, 2 as allow and 3 as
    /// require. Anything else that is present is reported as not understood, never guessed.
    /// </summary>
    internal static DnsOverHttpsSystemPolicy InterpretPolicyValue(object? policyValue)
    {
        return policyValue switch
        {
            null => DnsOverHttpsSystemPolicy.NotConfigured,
            1 => DnsOverHttpsSystemPolicy.Prohibited,
            2 => DnsOverHttpsSystemPolicy.Allowed,
            3 => DnsOverHttpsSystemPolicy.Required,
            _ => DnsOverHttpsSystemPolicy.NotUnderstood,
        };
    }
}
