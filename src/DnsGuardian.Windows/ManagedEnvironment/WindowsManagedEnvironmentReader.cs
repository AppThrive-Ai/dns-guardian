using DnsGuardian.Core.ManagedEnvironment;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.NetManagement;

namespace DnsGuardian.Windows.ManagedEnvironment;

/// <summary>
/// Reads from Windows the signs that an organization manages this PC or its DNS.
/// Read-only; needs no elevation; contacts nothing on the network.
/// </summary>
/// <remarks>
/// <para>
/// Every signal is read through an interface Windows documents for the purpose: the join
/// state through <c>NetGetJoinInformation</c> and <c>NetGetAadJoinInformation</c>, device
/// management through <c>IsDeviceRegisteredWithManagement</c>, and policy through the
/// registry keys in which Group Policy and device management store DNS client settings.
/// </para>
/// <para>
/// Only yes, no or a count is kept. The names of the domain, the tenant and the account
/// are not read into anything that outlives the call.
/// </para>
/// </remarks>
public sealed class WindowsManagedEnvironmentReader : IManagedEnvironmentReader
{
    private const string DnsClientPolicyKeyPath = @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient";
    private const string PolicyNameResolutionRulesKeyPath = DnsClientPolicyKeyPath + @"\DnsPolicyConfig";
    private const string LocalNameResolutionRulesKeyPath = @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig";

    // The policy settings that give this PC DNS servers or DNS suffixes of someone's choosing.
    private static readonly string[] PolicyDnsClientValueNames = ["NameServer", "SearchList", "PrimaryDnsSuffix"];

    /// <inheritdoc />
    public ManagedEnvironmentSignals ReadSignals()
    {
        return new ManagedEnvironmentSignals(
            ReadDomainJoinState(),
            ReadEntraJoinState(),
            ReadDeviceManagementEnrollment(),
            CountSubkeys(PolicyNameResolutionRulesKeyPath),
            CountSubkeys(LocalNameResolutionRulesKeyPath),
            HasPolicyDnsClientSettings());
    }

    /// <summary>Converts what <c>NetGetJoinInformation</c> reports. A workgroup is not a domain.</summary>
    internal static DomainJoinState InterpretJoinStatus(NETSETUP_JOIN_STATUS joinStatus)
    {
        return joinStatus switch
        {
            NETSETUP_JOIN_STATUS.NetSetupDomainName => DomainJoinState.Joined,
            NETSETUP_JOIN_STATUS.NetSetupUnjoined or NETSETUP_JOIN_STATUS.NetSetupWorkgroupName => DomainJoinState.NotJoined,
            _ => DomainJoinState.Unknown,
        };
    }

    /// <summary>Converts what <c>NetGetAadJoinInformation</c> reports.</summary>
    internal static EntraJoinState InterpretEntraJoinType(DSREG_JOIN_TYPE joinType)
    {
        return joinType switch
        {
            DSREG_JOIN_TYPE.DSREG_DEVICE_JOIN => EntraJoinState.DeviceJoined,
            DSREG_JOIN_TYPE.DSREG_WORKPLACE_JOIN => EntraJoinState.WorkAccountRegistered,
            _ => EntraJoinState.Unknown,
        };
    }

    private static unsafe DomainJoinState ReadDomainJoinState()
    {
        PWSTR nameBuffer = default;
        try
        {
            WIN32_ERROR result = (WIN32_ERROR)PInvoke.NetGetJoinInformation(null, out nameBuffer, out NETSETUP_JOIN_STATUS joinStatus);
            return result == WIN32_ERROR.NO_ERROR ? InterpretJoinStatus(joinStatus) : DomainJoinState.Unknown;
        }
        finally
        {
            if (nameBuffer.Value is not null)
            {
                // Nothing can be done if freeing fails, and nothing depends on it.
                _ = PInvoke.NetApiBufferFree(nameBuffer.Value);
            }
        }
    }

    private static unsafe EntraJoinState ReadEntraJoinState()
    {
        DSREG_JOIN_INFO* joinInformation = null;
        try
        {
            HRESULT result = PInvoke.NetGetAadJoinInformation(null, out joinInformation);
            if (result.Failed)
            {
                return EntraJoinState.Unknown;
            }

            // Success with no information is how Windows reports "not joined".
            return joinInformation is null ? EntraJoinState.NotJoined : InterpretEntraJoinType(joinInformation->joinType);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // An edition of Windows without this function. Unknown, never guessed.
            return EntraJoinState.Unknown;
        }
        finally
        {
            if (joinInformation is not null)
            {
                PInvoke.NetFreeAadJoinInformation(joinInformation);
            }
        }
    }

    private static unsafe bool? ReadDeviceManagementEnrollment()
    {
        try
        {
            BOOL isRegistered = false;
            HRESULT result = PInvoke.IsDeviceRegisteredWithManagement(&isRegistered, 0, null);
            return result.Failed ? null : isRegistered.Value != 0;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // An edition of Windows without this function. Unknown, never guessed.
            return null;
        }
    }

    private static int CountSubkeys(string keyPath)
    {
        try
        {
            using RegistryKey? rulesKey = Registry.LocalMachine.OpenSubKey(keyPath, writable: false);
            return rulesKey?.SubKeyCount ?? 0;
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Not readable is not the same as present. It counts for nothing.
            return 0;
        }
    }

    private static bool HasPolicyDnsClientSettings()
    {
        try
        {
            using RegistryKey? policyKey = Registry.LocalMachine.OpenSubKey(DnsClientPolicyKeyPath, writable: false);
            return policyKey is not null
                && PolicyDnsClientValueNames.Any(valueName => policyKey.GetValue(valueName) is string { Length: > 0 });
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
