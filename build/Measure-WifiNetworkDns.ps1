<#
.SYNOPSIS
    Measures how Windows keeps a DNS setting for one Wi-Fi network, and puts every setting
    back as it found it.

.DESCRIPTION
    DNS Guardian wants "Use Quad9" on Wi-Fi to apply to the Wi-Fi network in use and not to
    every Wi-Fi network. Windows keeps a DNS server list for the connected network (a
    "network profile") beside the list it keeps for the whole adapter. This script checks,
    with the same Windows function the app's helper calls, that Windows behaves the way that
    design needs. It runs on a Windows 11 PC that has Wi-Fi and is connected to a Wi-Fi
    network. It needs administrator rights, because it writes DNS settings.

    What it measures, in order:
      1. What GetInterfaceDnsSettings reads back before anything changes.
      2. That SetInterfaceDnsSettings with DNS_SETTING_PROFILE_NAMESERVER and
         DNS_SETTING_DOH_PROFILE writes Quad9 to the connected network's own setting, and
         leaves the adapter's setting alone.
      3. That DNS over HTTPS with no unencrypted fallback holds: with that setting in
         place, a temporary firewall rule blocks port 443 to the two Quad9 addresses, and a
         lookup of a name nobody has asked before must fail instead of going out as plain DNS.
      4. That the adapter's own ("all networks") setting overrides the network's setting
         while it is set, and that clearing it hands the lookups back to the network's
         setting.
      5. That a second Wi-Fi network uses its own DNS servers while the first network's
         setting exists, and that the first network's setting applies again on return.
         This needs a second Wi-Fi network; a phone's hotspot does.

    Whatever happens, the script then writes the original settings back to the adapter and
    to the first network's profile, removes its firewall rule, reconnects to the first
    network and reads everything again to confirm. If the script is stopped before it
    finishes, run it again with -RestoreFrom and the snapshot file it wrote first.

    The record is a text transcript and a snapshot file, in the output folder. They hold
    DNS server addresses and the results of lookups of Quad9's own test name and of random
    names under example.com. They do not hold network names, passwords or the names of any
    site you visit.

.PARAMETER OutputFolder
    Where the transcript and snapshot are written. Defaults to the current folder.

.PARAMETER SecondNetworkProfile
    The saved Wi-Fi profile name of a second network, so that the script connects to it
    itself. Without it the script asks you to connect to the second network by hand.

.PARAMETER SkipSecondNetwork
    Measure everything except the second network. Step 5 is then reported as not tested.

.PARAMETER ReadOnly
    Reads and records, writes nothing and needs no administrator rights. Steps 2 to 5 are
    skipped. Useful to check that the readings work before the real run.

.PARAMETER ReadOnlyAdapterName
    With -ReadOnly only: read this adapter, such as a wired one, instead of the Wi-Fi adapter.
    Checks that the readings work on a PC without Wi-Fi.

.PARAMETER RestoreFrom
    Writes back the settings in a snapshot file written by an earlier run, then stops.

.EXAMPLE
    # In a Windows Terminal started as administrator, on the Wi-Fi PC:
    powershell -ExecutionPolicy Bypass -File .\build\Measure-WifiNetworkDns.ps1
#>
[CmdletBinding()]
param(
    [string] $OutputFolder = (Get-Location).Path,
    [string] $SecondNetworkProfile,
    [switch] $SkipSecondNetwork,
    [switch] $ReadOnly,
    [string] $RestoreFrom,
    [string] $ReadOnlyAdapterName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not [Environment]::Is64BitProcess) {
    throw 'Run this in a 64-bit PowerShell. The Windows structures it fills in are laid out for 64-bit.'
}

# Windows' own definitions of these live in netioapi.h; the values here are copied from it.
# Quad9's addresses and DNS-over-HTTPS address are the ones DNS Guardian sets.
$quad9Ipv4 = '9.9.9.9,149.112.112.112'
$quad9Ipv6 = '2620:fe::fe,2620:fe::9'
$quad9Template = 'https://dns.quad9.net/dns-query'
$quad9Addresses = @('9.9.9.9', '149.112.112.112', '2620:fe::fe', '2620:fe::9')
$otherIpv4 = '1.1.1.1,1.0.0.1'
$otherIpv6 = '2606:4700:4700::1111,2606:4700:4700::1001'
$otherAddresses = @('1.1.1.1', '1.0.0.1', '2606:4700:4700::1111', '2606:4700:4700::1001')
$firewallRuleName = 'DNS Guardian measurement (temporary, safe to delete)'

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class DnsPropertyInput
{
    public uint ServerIndex;
    public string Template;
    public ulong Flags;
}

public class DnsPropertyReadout
{
    public uint ServerIndex;
    public int Type;
    public string Template;
    public ulong Flags;
}

public class DnsReadout
{
    public uint ReturnCode;
    public ulong FlagsReturned;
    public string NameServer;
    public string ProfileNameServer;
    public List<DnsPropertyReadout> ServerProperties = new List<DnsPropertyReadout>();
    public List<DnsPropertyReadout> ProfileServerProperties = new List<DnsPropertyReadout>();
}

public static class DnsGuardianMeasure
{
    public const ulong Ipv6 = 0x1;
    public const ulong NameServer = 0x2;
    public const ulong ProfileNameServer = 0x200;
    public const ulong Doh = 0x1000;
    public const ulong DohProfile = 0x2000;

    // DNS_INTERFACE_SETTINGS3 from netioapi.h. Sequential layout lets the runtime place the
    // padding the C compiler would.
    [StructLayout(LayoutKind.Sequential)]
    struct Settings3
    {
        public uint Version;
        public ulong Flags;
        public IntPtr Domain;
        public IntPtr NameServer;
        public IntPtr SearchList;
        public uint RegistrationEnabled;
        public uint RegisterAdapterName;
        public uint EnableLLMNR;
        public uint QueryAdapterName;
        public IntPtr ProfileNameServer;
        public uint DisableUnconstrainedQueries;
        public IntPtr SupplementalSearchList;
        public uint cServerProperties;
        public IntPtr ServerProperties;
        public uint cProfileServerProperties;
        public IntPtr ProfileServerProperties;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ServerProperty
    {
        public uint Version;
        public uint ServerIndex;
        public int Type;
        public IntPtr Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DohSettings
    {
        public IntPtr Template;
        public ulong Flags;
    }

    [DllImport("iphlpapi.dll")]
    static extern uint GetInterfaceDnsSettings(Guid networkInterface, ref Settings3 settings);

    [DllImport("iphlpapi.dll")]
    static extern uint SetInterfaceDnsSettings(Guid networkInterface, ref Settings3 settings);

    [DllImport("iphlpapi.dll")]
    static extern void FreeInterfaceDnsSettings(ref Settings3 settings);

    public static DnsReadout Read(Guid networkInterface, ulong flagsIn)
    {
        Settings3 settings = new Settings3();
        settings.Version = 3;
        settings.Flags = flagsIn;
        DnsReadout readout = new DnsReadout();
        readout.ReturnCode = GetInterfaceDnsSettings(networkInterface, ref settings);
        if (readout.ReturnCode != 0)
        {
            return readout;
        }
        try
        {
            readout.FlagsReturned = settings.Flags;
            readout.NameServer = Marshal.PtrToStringUni(settings.NameServer);
            readout.ProfileNameServer = Marshal.PtrToStringUni(settings.ProfileNameServer);
            ReadProperties(settings.ServerProperties, settings.cServerProperties, readout.ServerProperties);
            ReadProperties(settings.ProfileServerProperties, settings.cProfileServerProperties, readout.ProfileServerProperties);
        }
        finally
        {
            FreeInterfaceDnsSettings(ref settings);
        }
        return readout;
    }

    static void ReadProperties(IntPtr array, uint count, List<DnsPropertyReadout> into)
    {
        if (array == IntPtr.Zero)
        {
            return;
        }
        int size = Marshal.SizeOf(typeof(ServerProperty));
        for (uint index = 0; index < count; index++)
        {
            ServerProperty property = (ServerProperty)Marshal.PtrToStructure(IntPtr.Add(array, (int)index * size), typeof(ServerProperty));
            DnsPropertyReadout item = new DnsPropertyReadout();
            item.ServerIndex = property.ServerIndex;
            item.Type = property.Type;
            if (property.Type == 1 && property.Value != IntPtr.Zero)
            {
                DohSettings doh = (DohSettings)Marshal.PtrToStructure(property.Value, typeof(DohSettings));
                item.Template = Marshal.PtrToStringUni(doh.Template);
                item.Flags = doh.Flags;
            }
            into.Add(item);
        }
    }

    // Writes exactly the settings named in flags. A null list text means "not written"; the
    // flags decide, as in the app's helper. Returns the Windows error code, zero on success.
    public static uint Write(
        Guid networkInterface,
        ulong flags,
        string nameServer,
        List<DnsPropertyInput> serverProperties,
        string profileNameServer,
        List<DnsPropertyInput> profileProperties)
    {
        List<IntPtr> toFree = new List<IntPtr>();
        try
        {
            Settings3 settings = new Settings3();
            settings.Version = 3;
            settings.Flags = flags;
            settings.NameServer = Text(nameServer ?? string.Empty, toFree);
            settings.ProfileNameServer = Text(profileNameServer ?? string.Empty, toFree);
            settings.ServerProperties = Properties(serverProperties, toFree);
            settings.cServerProperties = (uint)(serverProperties == null ? 0 : serverProperties.Count);
            settings.ProfileServerProperties = Properties(profileProperties, toFree);
            settings.cProfileServerProperties = (uint)(profileProperties == null ? 0 : profileProperties.Count);
            return SetInterfaceDnsSettings(networkInterface, ref settings);
        }
        finally
        {
            foreach (IntPtr pointer in toFree)
            {
                Marshal.FreeHGlobal(pointer);
            }
        }
    }

    static IntPtr Text(string text, List<IntPtr> toFree)
    {
        IntPtr pointer = Marshal.StringToHGlobalUni(text);
        toFree.Add(pointer);
        return pointer;
    }

    static IntPtr Properties(List<DnsPropertyInput> inputs, List<IntPtr> toFree)
    {
        if (inputs == null || inputs.Count == 0)
        {
            return IntPtr.Zero;
        }
        int size = Marshal.SizeOf(typeof(ServerProperty));
        IntPtr array = Marshal.AllocHGlobal(size * inputs.Count);
        toFree.Add(array);
        for (int index = 0; index < inputs.Count; index++)
        {
            DohSettings doh = new DohSettings();
            doh.Template = inputs[index].Template == null ? IntPtr.Zero : Text(inputs[index].Template, toFree);
            doh.Flags = inputs[index].Flags;
            IntPtr dohPointer = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(DohSettings)));
            toFree.Add(dohPointer);
            Marshal.StructureToPtr(doh, dohPointer, false);

            ServerProperty property = new ServerProperty();
            property.Version = 1;
            property.ServerIndex = inputs[index].ServerIndex;
            property.Type = 1;
            property.Value = dohPointer;
            Marshal.StructureToPtr(property, IntPtr.Add(array, index * size), false);
        }
        return array;
    }
}
'@

# --- Records -----------------------------------------------------------------------------

$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if (-not (Test-Path -LiteralPath $OutputFolder)) {
    New-Item -ItemType Directory -Path $OutputFolder | Out-Null
}
$transcriptPath = Join-Path $OutputFolder "dns-guardian-wifi-measurement-$timestamp.txt"
$snapshotPath = Join-Path $OutputFolder "dns-guardian-wifi-snapshot-$timestamp.json"

function Write-Line([string] $text) {
    Write-Host $text
}

function Write-Heading([string] $text) {
    Write-Line ''
    Write-Line ('=' * 78)
    Write-Line $text
    Write-Line ('=' * 78)
}

function Format-Hex([uint64] $value) {
    return ('0x{0:X}' -f $value)
}

# A leading comma keeps a list of one item, or none, a list when it leaves the function.
function Convert-Properties($properties) {
    $items = New-Object System.Collections.ArrayList
    foreach ($property in $properties) {
        [void]$items.Add([ordered]@{
                serverIndex = $property.ServerIndex
                type        = $property.Type
                template    = $property.Template
                dohFlags    = (Format-Hex $property.Flags)
            })
    }
    return , $items.ToArray()
}

function Convert-Readout($readout) {
    return [ordered]@{
        returnCode              = $readout.ReturnCode
        flagsReturned           = (Format-Hex $readout.FlagsReturned)
        nameServer              = $readout.NameServer
        serverProperties        = (Convert-Properties $readout.ServerProperties)
        profileNameServer       = $readout.ProfileNameServer
        profileServerProperties = (Convert-Properties $readout.ProfileServerProperties)
    }
}

# --- Windows readings --------------------------------------------------------------------

function Get-WifiAdapter {
    if ($ReadOnly -and $ReadOnlyAdapterName) {
        return Get-NetAdapter -Name $ReadOnlyAdapterName
    }
    $candidates = @(Get-NetAdapter -Physical | Where-Object {
            $_.PhysicalMediaType -eq 'Native 802.11' -and $_.Status -eq 'Up'
        })
    if ($candidates.Count -eq 0) {
        throw 'No Wi-Fi adapter is connected. Connect this PC to a Wi-Fi network and run the script again.'
    }
    if ($candidates.Count -gt 1) {
        Write-Line "More than one Wi-Fi adapter is connected. Using '$($candidates[0].Name)'."
    }
    return $candidates[0]
}

# The saved Wi-Fi profile the adapter is connected with. Needed only to reconnect to it
# later, and kept in memory: it is the network's name and is not written to the record.
function Get-ConnectedWifiProfileName([string] $adapterName) {
    $output = netsh wlan show interfaces
    $inBlock = $false
    foreach ($line in $output) {
        if ($line -match '^\s*Name\s*:\s*(.+?)\s*$') {
            $inBlock = ($Matches[1] -eq $adapterName)
        }
        elseif ($inBlock -and $line -match '^\s*Profile\s*:\s*(.+?)\s*$') {
            return $Matches[1]
        }
    }
    return $null
}

function Get-EffectiveDnsAddresses([string] $interfaceGuid) {
    $networkInterface = [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
        Where-Object { $_.Id -eq $interfaceGuid }
    if (-not $networkInterface) { return @() }
    return @($networkInterface.GetIPProperties().DnsAddresses | ForEach-Object { $_.IPAddressToString })
}

function Read-BothFamilies([Guid] $guid, [uint64] $extraFlags) {
    return [ordered]@{
        ipv4 = Convert-Readout ([DnsGuardianMeasure]::Read($guid, $extraFlags))
        ipv6 = Convert-Readout ([DnsGuardianMeasure]::Read($guid, ($extraFlags -bor [DnsGuardianMeasure]::Ipv6)))
    }
}

# A lookup through the Windows DNS client. "Answered" means some DNS service replied,
# including with "no such name"; "no answer" means nothing replied (a timeout or a refused
# connection). The lookup never goes to a server chosen here.
function Invoke-Lookup([string] $name, [string] $type) {
    Clear-DnsClientCache
    $started = Get-Date
    try {
        $records = @(Resolve-DnsName -Name $name -Type $type -DnsOnly -NoHostsFile -ErrorAction Stop)
        $texts = @($records | ForEach-Object { if ($_.PSObject.Properties['Strings']) { $_.Strings -join ' ' } })
        return [ordered]@{ name = $name; outcome = 'answered'; detail = ($texts -join '; '); seconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1) }
    }
    catch {
        $errorId = $_.FullyQualifiedErrorId
        $outcome = if ($errorId -match 'DNS_ERROR_RCODE_NAME_ERROR|DNS_INFO_NO_RECORDS') { 'answered' } else { 'no answer' }
        return [ordered]@{ name = $name; outcome = $outcome; detail = $errorId; seconds = [math]::Round(((Get-Date) - $started).TotalSeconds, 1) }
    }
}

# Quad9's documented test lookup: only Quad9 answers it, and its text names the protocol
# Quad9 received the question over.
function Invoke-Quad9TestLookup {
    return Invoke-Lookup 'proto.on.quad9.net' 'TXT'
}

function Invoke-NeverAskedLookup {
    return Invoke-Lookup ("{0}.example.com" -f [guid]::NewGuid().ToString('N')) 'A'
}

function Get-State([string] $label, [Guid] $guid, [string] $interfaceGuid, [int] $interfaceIndex, [bool] $withLookups) {
    Write-Heading "READINGS: $label"
    $state = [ordered]@{
        label                 = $label
        effectiveDnsAddresses = (Get-EffectiveDnsAddresses $interfaceGuid)
        getDnsClientServerAddress = @(Get-DnsClientServerAddress -InterfaceIndex $interfaceIndex | ForEach-Object {
                [ordered]@{ family = "$($_.AddressFamily)"; servers = @($_.ServerAddresses) } })
        readAsTheAppReadsIt   = (Read-BothFamilies $guid 0)
        readAskingForEverything = (Read-BothFamilies $guid ([DnsGuardianMeasure]::NameServer -bor [DnsGuardianMeasure]::ProfileNameServer -bor [DnsGuardianMeasure]::Doh -bor [DnsGuardianMeasure]::DohProfile))
    }
    if ($withLookups) {
        $state['quad9TestLookup'] = Invoke-Quad9TestLookup
    }
    Write-Line ($state | ConvertTo-Json -Depth 8)
    return $state
}

# --- Writes ------------------------------------------------------------------------------

function New-DohInputs([string] $serverList, [string] $template, [bool] $allowFallback) {
    $inputs = New-Object 'System.Collections.Generic.List[DnsPropertyInput]'
    $count = @($serverList -split ',' | Where-Object { $_ }).Count
    for ($index = 0; $index -lt $count; $index++) {
        $item = New-Object DnsPropertyInput
        $item.ServerIndex = $index
        $item.Template = $template
        $item.Flags = 2 # DNS_DOH_SERVER_SETTINGS_ENABLE
        if ($allowFallback) { $item.Flags = $item.Flags -bor 4 } # ..._FALLBACK_TO_UDP
        $inputs.Add($item)
    }
    return , $inputs
}

function Invoke-Write([string] $what, [Guid] $guid, [uint64] $flags, [string] $nameServer, $serverProperties, [string] $profileNameServer, $profileProperties) {
    $code = [DnsGuardianMeasure]::Write($guid, $flags, $nameServer, $serverProperties, $profileNameServer, $profileProperties)
    Write-Line ("WRITE {0}: flags {1}, result code {2}" -f $what, (Format-Hex $flags), $code)
    return $code
}

# Quad9 for the connected network only: the network's own server list and its DNS-over-HTTPS
# properties, fallback not allowed. The adapter's own list is not named in the flags.
function Write-Quad9ToNetworkProfile([Guid] $guid) {
    $profileFlags = [DnsGuardianMeasure]::ProfileNameServer -bor [DnsGuardianMeasure]::DohProfile
    $codes = @()
    $codes += Invoke-Write 'network profile, IPv4' $guid $profileFlags $null (New-DohInputs '' $null $false) $quad9Ipv4 (New-DohInputs $quad9Ipv4 $quad9Template $false)
    $codes += Invoke-Write 'network profile, IPv6' $guid ($profileFlags -bor [DnsGuardianMeasure]::Ipv6) $null (New-DohInputs '' $null $false) $quad9Ipv6 (New-DohInputs $quad9Ipv6 $quad9Template $false)
    return $codes
}

function Write-AdapterServers([Guid] $guid, [string] $ipv4, [string] $ipv6) {
    $codes = @()
    $adapterFlags = [DnsGuardianMeasure]::NameServer
    if ($ipv4) { $adapterFlags4 = $adapterFlags -bor [DnsGuardianMeasure]::Doh } else { $adapterFlags4 = $adapterFlags }
    if ($ipv6) { $adapterFlags6 = $adapterFlags -bor [DnsGuardianMeasure]::Doh } else { $adapterFlags6 = $adapterFlags }
    $codes += Invoke-Write 'adapter (all networks), IPv4' $guid $adapterFlags4 $ipv4 (New-DohInputs '' $null $false) $null (New-DohInputs '' $null $false)
    $codes += Invoke-Write 'adapter (all networks), IPv6' $guid ($adapterFlags6 -bor [DnsGuardianMeasure]::Ipv6) $ipv6 (New-DohInputs '' $null $false) $null (New-DohInputs '' $null $false)
    return $codes
}

# Puts back what a snapshot read: the adapter's list with its properties, and the profile's
# list with its properties, for both address families, exactly as Windows reported them.
function Restore-FromSnapshot([Guid] $guid, $snapshotReading) {
    $codes = @()
    foreach ($family in 'ipv4', 'ipv6') {
        $reading = $snapshotReading.$family
        $familyFlag = if ($family -eq 'ipv6') { [DnsGuardianMeasure]::Ipv6 } else { 0 }

        $adapterInputs = New-Object 'System.Collections.Generic.List[DnsPropertyInput]'
        foreach ($property in @($reading.serverProperties)) {
            $item = New-Object DnsPropertyInput
            $item.ServerIndex = $property.serverIndex
            $item.Template = $property.template
            $item.Flags = [Convert]::ToUInt64(([string]$property.dohFlags).Substring(2), 16)
            $adapterInputs.Add($item)
        }
        $adapterFlags = [DnsGuardianMeasure]::NameServer -bor $familyFlag
        if ($reading.nameServer) { $adapterFlags = $adapterFlags -bor [DnsGuardianMeasure]::Doh }
        $codes += Invoke-Write "restore adapter ($family)" $guid $adapterFlags ([string]$reading.nameServer) $adapterInputs $null (New-DohInputs '' $null $false)

        $profileInputs = New-Object 'System.Collections.Generic.List[DnsPropertyInput]'
        foreach ($property in @($reading.profileServerProperties)) {
            $item = New-Object DnsPropertyInput
            $item.ServerIndex = $property.serverIndex
            $item.Template = $property.template
            $item.Flags = [Convert]::ToUInt64(([string]$property.dohFlags).Substring(2), 16)
            $profileInputs.Add($item)
        }
        $profileFlags = [DnsGuardianMeasure]::ProfileNameServer -bor $familyFlag
        if ($reading.profileNameServer) { $profileFlags = $profileFlags -bor [DnsGuardianMeasure]::DohProfile }
        $codes += Invoke-Write "restore network profile ($family)" $guid $profileFlags $null (New-DohInputs '' $null $false) ([string]$reading.profileNameServer) $profileInputs
    }
    return $codes
}

function Remove-FirewallRule {
    Get-NetFirewallRule -DisplayName $firewallRuleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
}

function Add-QuadNineBlock {
    Remove-FirewallRule
    foreach ($protocol in 'TCP', 'UDP') {
        New-NetFirewallRule -DisplayName $firewallRuleName -Direction Outbound -Action Block `
            -Protocol $protocol -RemotePort 443 -RemoteAddress $quad9Addresses | Out-Null
    }
}

# Waits until the Wi-Fi adapter is connected with a profile that satisfies the test, then
# gives DHCP and Windows a few seconds to settle.
function Wait-ForWifiProfile([string] $adapterName, [scriptblock] $accept, [int] $seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $current = Get-ConnectedWifiProfileName $adapterName
        if ($current -and (& $accept $current)) {
            Start-Sleep -Seconds 8
            return $current
        }
        Start-Sleep -Seconds 2
    }
    return $null
}

function Test-Contains($haystack, [string[]] $needles) {
    foreach ($needle in $needles) { if (@($haystack) -contains $needle) { return $true } }
    return $false
}

# --- Restore mode ------------------------------------------------------------------------

if ($RestoreFrom) {
    if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Restoring writes DNS settings. Start PowerShell as administrator.'
    }
    $saved = Get-Content -LiteralPath $RestoreFrom -Raw | ConvertFrom-Json
    $wifi = Get-WifiAdapter
    $current = Get-ConnectedWifiProfileName $wifi.Name
    if ($saved.firstNetworkProfileName -and $current -ne $saved.firstNetworkProfileName) {
        Write-Line 'Reconnecting to the first network, whose profile the snapshot belongs to.'
        netsh wlan connect name="$($saved.firstNetworkProfileName)" interface="$($wifi.Name)" | Out-Null
        $null = Wait-ForWifiProfile $wifi.Name { param($name) $name -eq $saved.firstNetworkProfileName } 60
    }
    Remove-FirewallRule
    $codes = Restore-FromSnapshot ([Guid]$wifi.InterfaceGuid) $saved.original
    Write-Line "Restore finished. Result codes: $($codes -join ', ') (0 means written)."
    return
}

# --- The measurement ---------------------------------------------------------------------

$isAdministrator = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $ReadOnly -and -not $isAdministrator) {
    throw 'This script writes DNS settings and needs administrator rights. Start PowerShell as administrator, or add -ReadOnly to only read.'
}

Start-Transcript -Path $transcriptPath | Out-Null
$claims = [System.Collections.Generic.List[object]]::new()
function Add-Claim([string] $claim, [string] $result, [string] $observed) {
    $claims.Add([pscustomobject]@{ Claim = $claim; Result = $result; Observed = $observed })
}

$wifi = $null
$guid = [Guid]::Empty
$firstProfileName = $null
$original = $null
$restored = $false

try {
    Write-Heading 'DNS Guardian: how Windows keeps a DNS setting for one Wi-Fi network'
    Write-Line ("Run at {0}. Windows {1}. PowerShell {2}." -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), [Environment]::OSVersion.Version, $PSVersionTable.PSVersion)
    Write-Line ("Mode: {0}." -f $(if ($ReadOnly) { 'read only' } else { 'measure and restore' }))

    $wifi = Get-WifiAdapter
    $guid = [Guid]$wifi.InterfaceGuid
    $interfaceGuid = $wifi.InterfaceGuid
    $interfaceIndex = $wifi.ifIndex
    $firstProfileName = Get-ConnectedWifiProfileName $wifi.Name
    $category = (Get-NetConnectionProfile -InterfaceIndex $interfaceIndex -ErrorAction SilentlyContinue).NetworkCategory
    Write-Line "Wi-Fi adapter: $($wifi.InterfaceDescription), interface type $($wifi.PhysicalMediaType), network category $category."

    # Step 1
    $baseline = Get-State 'Step 1: first network, nothing changed yet' $guid $interfaceGuid $interfaceIndex $true
    $original = $baseline.readAsTheAppReadsIt
    $snapshot = [ordered]@{
        takenAt                  = (Get-Date -Format 's')
        interfaceGuid            = $interfaceGuid
        firstNetworkProfileName  = $firstProfileName
        original                 = $original
    }
    $snapshot | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $snapshotPath -Encoding UTF8
    Write-Line "Snapshot of the original settings: $snapshotPath"
    Write-Line '(It holds your Wi-Fi network name so that a restore can reconnect. Do not share that file; the transcript has no network name.)'

    if ($baseline.readAsTheAppReadsIt.ipv4.nameServer -or $baseline.readAsTheAppReadsIt.ipv4.profileNameServer) {
        Write-Line 'NOTE: this adapter or network already has a DNS setting of its own. The run restores it at the end.'
    }

    if ($ReadOnly) {
        Write-Line 'Read only: no settings were written.'
        return
    }

    # Step 2
    Write-Heading 'Step 2: write Quad9 to this network only (profile name server and DNS over HTTPS profile)'
    $codes = Write-Quad9ToNetworkProfile $guid
    Start-Sleep -Seconds 4
    $afterProfile = Get-State 'Step 2: after writing the network profile' $guid $interfaceGuid $interfaceIndex $true
    $v4 = $afterProfile.readAsTheAppReadsIt.ipv4
    $v4All = $afterProfile.readAskingForEverything.ipv4
    $profileLanded = ($codes | Where-Object { $_ -ne 0 }).Count -eq 0 -and ($v4All.profileNameServer -match [regex]::Escape('9.9.9.9')) -and (@($v4All.profileServerProperties).Count -eq 2)
    $adapterUntouched = ($v4.nameServer -eq $original.ipv4.nameServer)
    $effective = Test-Contains $afterProfile.effectiveDnsAddresses $quad9Addresses
    Add-Claim 'The write lands on the connected network, not the adapter' $(if ($profileLanded -and $adapterUntouched) { 'PASS' } else { 'FAIL' }) ("write result codes: {0}; profile list read back (asking for everything): '{1}' with {2} DNS-over-HTTPS properties; adapter list read back as the app reads it: '{3}' (was '{4}')" -f ($codes -join ','), $v4All.profileNameServer, @($v4All.profileServerProperties).Count, $v4.nameServer, $original.ipv4.nameServer)
    Add-Claim 'Windows uses the network setting' $(if ($effective) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses: {0}; Quad9 test lookup: {1} / {2}" -f ($afterProfile.effectiveDnsAddresses -join ', '), $afterProfile.quad9TestLookup.outcome, $afterProfile.quad9TestLookup.detail)

    $profileProps = @($v4All.profileServerProperties)
    $encryptedNoFallback = ($profileProps.Count -gt 0) -and (@($profileProps | Where-Object { ([Convert]::ToUInt64($_.dohFlags.Substring(2), 16) -band 2) -eq 0 -or ([Convert]::ToUInt64($_.dohFlags.Substring(2), 16) -band 4) -ne 0 }).Count -eq 0)
    $answeredOverHttps = ($afterProfile.quad9TestLookup.detail -match 'DOH')
    Add-Claim 'The read-back shows DNS over HTTPS required, fallback not allowed' $(if ($encryptedNoFallback) { 'PASS' } else { 'FAIL' }) ("flags per property: {0}" -f (($profileProps | ForEach-Object { $_.dohFlags }) -join ', '))
    Add-Claim 'Quad9 received the test lookup over DNS over HTTPS' $(if ($answeredOverHttps) { 'PASS' } else { 'FAIL' }) ("Quad9 test lookup text: {0}" -f $afterProfile.quad9TestLookup.detail)

    # Step 3
    Write-Heading 'Step 3: does no-fallback hold when the encrypted connection is blocked?'
    $control = Invoke-NeverAskedLookup
    Write-Line ("Control lookup, nothing blocked: {0}" -f ($control | ConvertTo-Json -Compress))
    Add-QuadNineBlock
    try {
        Start-Sleep -Seconds 2
        $blocked = Invoke-NeverAskedLookup
        Write-Line ("Lookup with port 443 to the Quad9 addresses blocked: {0}" -f ($blocked | ConvertTo-Json -Compress))
    }
    finally {
        Remove-FirewallRule
    }
    Start-Sleep -Seconds 2
    $afterBlock = Invoke-NeverAskedLookup
    Write-Line ("Lookup after the block is removed: {0}" -f ($afterBlock | ConvertTo-Json -Compress))
    $fallbackHeld = ($control.outcome -eq 'answered') -and ($blocked.outcome -eq 'no answer') -and ($afterBlock.outcome -eq 'answered')
    Add-Claim 'DNS over HTTPS with no fallback holds' $(if ($fallbackHeld) { 'PASS' } else { 'FAIL' }) ("control {0}; blocked {1} ({2}); after unblock {3}. A blocked lookup that is answered means Windows fell back to plain DNS." -f $control.outcome, $blocked.outcome, $blocked.detail, $afterBlock.outcome)

    # Step 4
    Write-Heading 'Step 4: the all-networks (adapter) setting while the network setting exists'
    $codes = Write-AdapterServers $guid $otherIpv4 $otherIpv6
    Start-Sleep -Seconds 4
    $overridden = Get-State 'Step 4: adapter setting written (Cloudflare, plain), network setting still Quad9' $guid $interfaceGuid $interfaceIndex $true
    $overrides = (Test-Contains $overridden.effectiveDnsAddresses $otherAddresses) -and -not (Test-Contains $overridden.effectiveDnsAddresses $quad9Addresses)
    Add-Claim 'The all-networks setting overrides the network setting when set' $(if ($overrides) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses with both set: {0}; Quad9 test lookup: {1} / {2}" -f ($overridden.effectiveDnsAddresses -join ', '), $overridden.quad9TestLookup.outcome, $overridden.quad9TestLookup.detail)

    $codes = Write-AdapterServers $guid '' ''
    Start-Sleep -Seconds 4
    $cleared = Get-State 'Step 4: adapter setting cleared again' $guid $interfaceGuid $interfaceIndex $true
    $backToNetwork = (Test-Contains $cleared.effectiveDnsAddresses $quad9Addresses) -and ($cleared.readAsTheAppReadsIt.ipv4.nameServer -eq $original.ipv4.nameServer)
    Add-Claim 'Clearing the adapter setting hands lookups back to the network setting' $(if ($backToNetwork) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses: {0}; adapter list read back: '{1}'" -f ($cleared.effectiveDnsAddresses -join ', '), $cleared.readAsTheAppReadsIt.ipv4.nameServer)

    # Step 5
    if ($SkipSecondNetwork) {
        Add-Claim 'Another Wi-Fi network uses its own DNS servers' 'NOT TESTED' 'Skipped with -SkipSecondNetwork.'
    }
    else {
        Write-Heading 'Step 5: a second Wi-Fi network'
        $second = $SecondNetworkProfile
        if (-not $second) {
            Write-Line 'Connect this PC to a DIFFERENT Wi-Fi network now (a phone hotspot works), then press Enter.'
            Write-Line 'Or type the saved profile name of that network and press Enter, and the script connects to it.'
            $second = Read-Host 'Profile name, or Enter when already connected'
        }
        if ($second) {
            netsh wlan connect name="$second" interface="$($wifi.Name)" | Out-Null
        }
        $secondName = Wait-ForWifiProfile $wifi.Name { param($name) $name -ne $firstProfileName } 90
        if (-not $secondName) {
            Add-Claim 'Another Wi-Fi network uses its own DNS servers' 'NOT TESTED' 'The PC did not connect to a different Wi-Fi network within 90 seconds.'
        }
        else {
            $onSecond = Get-State 'Step 5: second network (its name is not recorded)' $guid $interfaceGuid $interfaceIndex $true
            $ownServers = -not (Test-Contains $onSecond.effectiveDnsAddresses $quad9Addresses) -and (@($onSecond.effectiveDnsAddresses).Count -gt 0)
            $noProfileSetting = -not ($onSecond.readAskingForEverything.ipv4.profileNameServer -match [regex]::Escape('9.9.9.9'))
            Add-Claim 'Another Wi-Fi network uses its own DNS servers' $(if ($ownServers -and $noProfileSetting) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses on the second network: {0}; its profile list read back: '{1}'; Quad9 test lookup: {2} / {3}" -f ($onSecond.effectiveDnsAddresses -join ', '), $onSecond.readAskingForEverything.ipv4.profileNameServer, $onSecond.quad9TestLookup.outcome, $onSecond.quad9TestLookup.detail)

            Write-Line 'Reconnecting to the first network.'
            netsh wlan connect name="$firstProfileName" interface="$($wifi.Name)" | Out-Null
            $backName = Wait-ForWifiProfile $wifi.Name { param($name) $name -eq $firstProfileName } 90
            if ($backName) {
                $onFirstAgain = Get-State 'Step 5: back on the first network' $guid $interfaceGuid $interfaceIndex $true
                $appliesAgain = Test-Contains $onFirstAgain.effectiveDnsAddresses $quad9Addresses
                Add-Claim 'The first network keeps its Quad9 setting after the PC has been on another network' $(if ($appliesAgain) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses: {0}; profile list read back: '{1}'" -f ($onFirstAgain.effectiveDnsAddresses -join ', '), $onFirstAgain.readAskingForEverything.ipv4.profileNameServer)
            }
            else {
                Add-Claim 'The first network keeps its Quad9 setting after the PC has been on another network' 'NOT TESTED' 'The PC did not reconnect to the first network within 90 seconds.'
            }
        }
    }
}
catch {
    Write-Line "STOPPED BY AN ERROR: $($_.Exception.Message)"
    Write-Line $_.ScriptStackTrace
    Add-Claim 'The run completed' 'FAIL' $_.Exception.Message
}
finally {
    if (-not $ReadOnly -and $original -and $guid -ne [Guid]::Empty) {
        Write-Heading 'Putting every setting back'
        try {
            Remove-FirewallRule
            $current = Get-ConnectedWifiProfileName $wifi.Name
            if ($firstProfileName -and $current -ne $firstProfileName) {
                Write-Line 'Reconnecting to the first network.'
                netsh wlan connect name="$firstProfileName" interface="$($wifi.Name)" | Out-Null
                $null = Wait-ForWifiProfile $wifi.Name { param($name) $name -eq $firstProfileName } 90
            }
            $codes = Restore-FromSnapshot $guid $original
            Start-Sleep -Seconds 4
            $final = Get-State 'After restore' $guid $wifi.InterfaceGuid $wifi.ifIndex $false
            $sameAsOriginal = (($final.readAsTheAppReadsIt | ConvertTo-Json -Depth 8) -eq ($original | ConvertTo-Json -Depth 8))
            $restored = $sameAsOriginal -and (($codes | Where-Object { $_ -ne 0 }).Count -eq 0)
            Add-Claim 'Every setting was put back as found' $(if ($restored) { 'PASS' } else { 'FAIL' }) ("restore result codes: {0}; read back identical to the snapshot: {1}" -f ($codes -join ','), $sameAsOriginal)
            if (-not $restored) {
                Write-Line "Settings were NOT confirmed restored. Run again with: -RestoreFrom `"$snapshotPath`""
            }
        }
        catch {
            Write-Line "RESTORE FAILED: $($_.Exception.Message)"
            Write-Line "Run again as administrator with: -RestoreFrom `"$snapshotPath`""
            Add-Claim 'Every setting was put back as found' 'FAIL' $_.Exception.Message
        }
    }

    Write-Heading 'SUMMARY'
    Write-Line (($claims | Format-List | Out-String).TrimEnd())
    Write-Line ''
    Write-Line "Send back this transcript: $transcriptPath"
    Stop-Transcript | Out-Null
}
