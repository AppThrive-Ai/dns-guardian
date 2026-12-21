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
      1. What GetInterfaceDnsSettings reads back before anything changes. The adapter's own
         ("all networks") list is then cleared, so that only the network's setting is
         measured. The restore puts it back.
      2. That SetInterfaceDnsSettings with DNS_SETTING_PROFILE_NAMESERVER and
         DNS_SETTING_DOH_PROFILE writes Quad9 to the connected network's own setting, and
         leaves the adapter's setting alone.
      3. That DNS over HTTPS with no unencrypted fallback holds: with that setting in
         place, a temporary firewall rule blocks port 443 to the four Quad9 addresses
         while Quad9's own test lookup is made. No answer means no fallback; an answer that
         names plain DNS means Windows fell back. The script first checks that Windows
         Defender Firewall is on for the network's category, and afterwards checks that
         encrypted lookups work again.
      4. That the adapter's own setting overrides the network's setting while it is set,
         and that clearing it hands the lookups back to the network's setting.
      5. That a second Wi-Fi network uses its own DNS servers while the first network's
         setting exists, and that the first network's setting applies again on return.
         This needs a second Wi-Fi network; a phone's hotspot does.

    Whatever happens, the script then removes its firewall rule, reconnects to the first
    network, writes the adapter's original settings back, and writes the first network's
    original setting back only once Windows confirms the PC is on that network. It then
    reads everything again to confirm. If the script is stopped before it finishes, or
    cannot confirm the first network, run it again with -RestoreFrom and the snapshot
    file it wrote first.

    The record is a text transcript and a snapshot file, in the output folder. The
    transcript holds DNS server addresses and the results of lookups of Quad9's own test
    name; it holds no passwords and no names of sites you visit. It does hold a second
    network's name if you type it at the step 5 prompt or pass it as -SecondNetworkProfile.
    The snapshot holds the first network's name, so keep it to yourself.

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

.PARAMETER AdapterName
    Measure this adapter, such as a wired or virtual one, instead of the Wi-Fi adapter. It
    is for a dry run of the write and restore code on a PC without Wi-Fi, for instance in
    Windows Sandbox. The second network is skipped.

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
    [string] $AdapterName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not [Environment]::Is64BitProcess) {
    throw 'Run this in a 64-bit PowerShell. The Windows structures it fills in are laid out for 64-bit.'
}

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
    // The flag values are copied from netioapi.h (DNS_SETTING_*).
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

    // Windows requires every field without a flag to be zero, so a list or a property array
    // is filled in only when its own flag is set. The flags decide what is written, as in
    // the app's helper. Returns the Windows error code, zero on success.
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
            if ((flags & NameServer) != 0)
            {
                settings.NameServer = Text(nameServer ?? string.Empty, toFree);
            }
            if ((flags & ProfileNameServer) != 0)
            {
                settings.ProfileNameServer = Text(profileNameServer ?? string.Empty, toFree);
            }
            if ((flags & Doh) != 0)
            {
                settings.ServerProperties = Properties(serverProperties, toFree);
                settings.cServerProperties = (uint)(serverProperties == null ? 0 : serverProperties.Count);
            }
            if ((flags & DohProfile) != 0)
            {
                settings.ProfileServerProperties = Properties(profileProperties, toFree);
                settings.cProfileServerProperties = (uint)(profileProperties == null ? 0 : profileProperties.Count);
            }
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

function Get-MeasuredAdapter {
    if ($AdapterName) {
        return Get-NetAdapter -Name $AdapterName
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

# Which network the adapter is connected to, as Windows' own network list names it. It is
# read without location permission, unlike netsh wlan show interfaces, which Windows 11
# 24H2 and later refuses while Location is off. Null when the adapter has no network.
function Get-NetworkIdentity([int] $interfaceIndex) {
    $networkProfile = Get-NetConnectionProfile -InterfaceIndex $interfaceIndex -ErrorAction SilentlyContinue
    if ($networkProfile) {
        return [string]@($networkProfile)[0].Name
    }
    return $null
}

function Get-NetworkCategory([int] $interfaceIndex) {
    $networkProfile = Get-NetConnectionProfile -InterfaceIndex $interfaceIndex -ErrorAction SilentlyContinue
    if ($networkProfile) {
        return [string]@($networkProfile)[0].NetworkCategory
    }
    return $null
}

# The saved Wi-Fi profile name, needed only to reconnect. netsh may refuse to say it when
# Location is off; the network's own name then stands in for it.
function Get-WlanProfileName([string] $adapterName, [string] $fallbackName) {
    $output = netsh wlan show interfaces 2>$null
    $inBlock = $false
    foreach ($line in $output) {
        if ($line -match '^\s*Name\s*:\s*(.+?)\s*$') {
            $inBlock = ($Matches[1] -eq $adapterName)
        }
        elseif ($inBlock -and $line -match '^\s*Profile\s*:\s*(.+?)\s*$') {
            return $Matches[1]
        }
    }
    return $fallbackName
}

function Get-EffectiveDnsAddresses([string] $interfaceGuid) {
    $networkInterface = [System.Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() |
        Where-Object { $_.Id -eq $interfaceGuid }
    if (-not $networkInterface) { return @() }
    return @($networkInterface.GetIPProperties().DnsAddresses | ForEach-Object { $_.IPAddressToString })
}

# The read the app uses: no flags but the address family. Windows then fills in the adapter's
# settings and the connected network's settings.
function Read-BothFamilies([Guid] $guid) {
    return [ordered]@{
        ipv4 = Convert-Readout ([DnsGuardianMeasure]::Read($guid, 0))
        ipv6 = Convert-Readout ([DnsGuardianMeasure]::Read($guid, [DnsGuardianMeasure]::Ipv6))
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
# Quad9 received the question over: "doh" for DNS over HTTPS, "do53-udp" or "do53-tcp"
# for plain DNS.
function Invoke-Quad9TestLookup {
    return Invoke-Lookup 'proto.on.quad9.net' 'TXT'
}

function Get-State([string] $label, [Guid] $guid, [string] $interfaceGuid, [bool] $withLookups) {
    Write-Heading "READINGS: $label"
    $state = [ordered]@{
        label                 = $label
        effectiveDnsAddresses = (Get-EffectiveDnsAddresses $interfaceGuid)
        getDnsClientServerAddress = @(Get-DnsClientServerAddress -InterfaceAlias (Get-NetAdapter | Where-Object { $_.InterfaceGuid -eq $interfaceGuid }).Name | ForEach-Object {
                [ordered]@{ family = "$($_.AddressFamily)"; servers = @($_.ServerAddresses) } })
        readAsTheAppReadsIt   = (Read-BothFamilies $guid)
    }
    if ($withLookups) {
        $state['quad9TestLookup'] = Invoke-Quad9TestLookup
    }
    Write-Line ($state | ConvertTo-Json -Depth 8)
    return $state
}

# The facts of a reading that a restore has to reproduce, as one line of text. The part
# that belongs to the connected network is left out when the PC is not on that network.
function Get-ComparableText($reading, [bool] $includeNetworkPart) {
    $parts = @()
    foreach ($family in 'ipv4', 'ipv6') {
        $familyReading = $reading.$family
        $parts += "$family adapter: [$($familyReading.nameServer)] " + ((@($familyReading.serverProperties) | ForEach-Object { "$($_.serverIndex)/$($_.template)/$($_.dohFlags)" }) -join ',')
        if ($includeNetworkPart) {
            $parts += "$family network: [$($familyReading.profileNameServer)] " + ((@($familyReading.profileServerProperties) | ForEach-Object { "$($_.serverIndex)/$($_.template)/$($_.dohFlags)" }) -join ',')
        }
    }
    return ($parts -join ' | ')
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
    $codes += Invoke-Write 'network profile, IPv4' $guid $profileFlags $null $null $quad9Ipv4 (New-DohInputs $quad9Ipv4 $quad9Template $false)
    $codes += Invoke-Write 'network profile, IPv6' $guid ($profileFlags -bor [DnsGuardianMeasure]::Ipv6) $null $null $quad9Ipv6 (New-DohInputs $quad9Ipv6 $quad9Template $false)
    return , $codes
}

# The adapter's own ("all networks") list. Empty lists clear it.
function Write-AdapterServers([Guid] $guid, [string] $ipv4, [string] $ipv6) {
    $codes = @()
    $flags4 = [DnsGuardianMeasure]::NameServer
    $flags6 = [DnsGuardianMeasure]::NameServer -bor [DnsGuardianMeasure]::Ipv6
    if ($ipv4) { $flags4 = $flags4 -bor [DnsGuardianMeasure]::Doh }
    if ($ipv6) { $flags6 = $flags6 -bor [DnsGuardianMeasure]::Doh }
    $codes += Invoke-Write 'adapter (all networks), IPv4' $guid $flags4 $ipv4 (New-DohInputs '' $null $false) $null $null
    $codes += Invoke-Write 'adapter (all networks), IPv6' $guid $flags6 $ipv6 (New-DohInputs '' $null $false) $null $null
    return , $codes
}

function New-InputsFromReading($properties) {
    $inputs = New-Object 'System.Collections.Generic.List[DnsPropertyInput]'
    foreach ($property in @($properties)) {
        $item = New-Object DnsPropertyInput
        $item.ServerIndex = $property.serverIndex
        $item.Template = $property.template
        $item.Flags = [Convert]::ToUInt64(([string]$property.dohFlags).Substring(2), 16)
        $inputs.Add($item)
    }
    return , $inputs
}

# Puts back what a snapshot read: the adapter's list with its properties and, when asked,
# the connected network's list with its properties, for both address families, exactly as
# Windows reported them. The network's part is written only while the PC is on that network.
function Restore-FromSnapshot([Guid] $guid, $snapshotReading, [bool] $includeNetworkPart) {
    $codes = @()
    foreach ($family in 'ipv4', 'ipv6') {
        $reading = $snapshotReading.$family
        $familyFlag = if ($family -eq 'ipv6') { [DnsGuardianMeasure]::Ipv6 } else { 0 }

        $adapterFlags = [DnsGuardianMeasure]::NameServer -bor $familyFlag
        if ($reading.nameServer) { $adapterFlags = $adapterFlags -bor [DnsGuardianMeasure]::Doh }
        $codes += Invoke-Write "restore adapter ($family)" $guid $adapterFlags ([string]$reading.nameServer) (New-InputsFromReading $reading.serverProperties) $null $null

        if ($includeNetworkPart) {
            $profileFlags = [DnsGuardianMeasure]::ProfileNameServer -bor $familyFlag
            if ($reading.profileNameServer) { $profileFlags = $profileFlags -bor [DnsGuardianMeasure]::DohProfile }
            $codes += Invoke-Write "restore network profile ($family)" $guid $profileFlags $null $null ([string]$reading.profileNameServer) (New-InputsFromReading $reading.profileServerProperties)
        }
    }
    return , $codes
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

# Waits until the adapter's network is one the test accepts, then gives DHCP and Windows a
# few seconds to settle. Returns the network's identity, or null when it never was.
function Wait-ForNetwork([int] $interfaceIndex, [scriptblock] $accept, [int] $seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        $current = Get-NetworkIdentity $interfaceIndex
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

# True when every address is one of the allowed ones. Windows' fixed placeholder addresses
# for "no IPv6 DNS server" are ignored.
function Test-OnlyAddresses($addresses, [string[]] $allowed) {
    $real = @($addresses | Where-Object { $_ -and -not $_.StartsWith('fec0:0:0:ffff::') })
    if ($real.Count -eq 0) { return $false }
    foreach ($address in $real) { if ($allowed -notcontains $address) { return $false } }
    return $true
}

function Test-AllZero($codes) {
    return (@($codes | Where-Object { $_ -ne 0 }).Count -eq 0)
}

function Test-ListEmpty($reading, [string] $field) {
    return [string]::IsNullOrEmpty($reading.ipv4.$field) -and [string]::IsNullOrEmpty($reading.ipv6.$field)
}

function Test-ProfileHoldsQuad9($reading) {
    foreach ($family in 'ipv4', 'ipv6') {
        $expected = if ($family -eq 'ipv6') { $quad9Ipv6 } else { $quad9Ipv4 }
        $familyReading = $reading.$family
        if ($familyReading.profileNameServer -ne $expected) { return $false }
        $properties = @($familyReading.profileServerProperties)
        if ($properties.Count -ne @($expected -split ',').Count) { return $false }
        foreach ($property in $properties) {
            $flags = [Convert]::ToUInt64($property.dohFlags.Substring(2), 16)
            # DoH enabled with an explicit address, and the fallback flag not set.
            if (($flags -band 2) -eq 0 -or ($flags -band 4) -ne 0 -or $property.template -ne $quad9Template) { return $false }
        }
    }
    return $true
}

function Get-FirewallProfileEnabled([string] $networkCategory) {
    $name = switch ($networkCategory) {
        'Public' { 'Public' }
        'Private' { 'Private' }
        'DomainAuthenticated' { 'Domain' }
        default { $null }
    }
    if (-not $name) { return $false }
    return ((Get-NetFirewallProfile -Name $name).Enabled -eq 'True')
}

function Test-IsAdministrator {
    return ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# --- Restore mode ------------------------------------------------------------------------

if ($RestoreFrom) {
    if (-not (Test-IsAdministrator)) {
        throw 'Restoring writes DNS settings. Start PowerShell as administrator.'
    }
    $saved = Get-Content -LiteralPath $RestoreFrom -Raw | ConvertFrom-Json
    $savedGuid = [Guid]$saved.interfaceGuid
    $savedAdapter = Get-NetAdapter | Where-Object { [Guid]$_.InterfaceGuid -eq $savedGuid } | Select-Object -First 1
    if (-not $savedAdapter) {
        throw 'The adapter the snapshot belongs to is not on this PC.'
    }
    Remove-FirewallRule
    $onFirstNetwork = ((Get-NetworkIdentity $savedAdapter.ifIndex) -eq $saved.firstNetworkIdentity)
    if (-not $onFirstNetwork -and $saved.firstNetworkIdentity -and $savedAdapter.PhysicalMediaType -eq 'Native 802.11') {
        Write-Line 'Reconnecting to the first network, which the snapshot belongs to.'
        netsh wlan connect name="$($saved.wlanProfileName)" interface="$($savedAdapter.Name)" | Out-Null
        $onFirstNetwork = [bool](Wait-ForNetwork $savedAdapter.ifIndex { param($name) $name -eq $saved.firstNetworkIdentity } 60)
    }
    $codes = Restore-FromSnapshot $savedGuid $saved.original $onFirstNetwork
    Start-Sleep -Seconds 4
    $reread = Read-BothFamilies $savedGuid
    $readBackMatches = (Get-ComparableText $reread $onFirstNetwork) -eq (Get-ComparableText $saved.original $onFirstNetwork)
    Write-Line "Restore result codes: $($codes -join ', ') (0 means written). Read back identical to the snapshot: $readBackMatches."
    if (-not $onFirstNetwork) {
        Write-Line 'The PC is not on the first network, so that network''s own setting was not written. Connect to it and run this again.'
    }
    return
}

# --- The measurement ---------------------------------------------------------------------

if (-not $ReadOnly -and -not (Test-IsAdministrator)) {
    throw 'This script writes DNS settings and needs administrator rights. Start PowerShell as administrator, or add -ReadOnly to only read.'
}

Start-Transcript -Path $transcriptPath | Out-Null
$claims = [System.Collections.Generic.List[object]]::new()
function Add-Claim([string] $claim, [string] $result, [string] $observed) {
    $claims.Add([pscustomobject]@{ Claim = $claim; Result = $result; Observed = $observed })
}

$adapter = $null
$wlanProfileName = $null
$guid = [Guid]::Empty
$firstIdentity = $null
$original = $null
$summaryPrinted = $false

try {
    Write-Heading 'DNS Guardian: how Windows keeps a DNS setting for one Wi-Fi network'
    Write-Line ("Run at {0}. Windows {1}. PowerShell {2}." -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), [Environment]::OSVersion.Version, $PSVersionTable.PSVersion)
    Write-Line ("Mode: {0}." -f $(if ($ReadOnly) { 'read only' } else { 'measure and restore' }))

    $adapter = Get-MeasuredAdapter
    $guid = [Guid]$adapter.InterfaceGuid
    $interfaceGuid = $adapter.InterfaceGuid
    $interfaceIndex = [int]$adapter.ifIndex
    $firstIdentity = Get-NetworkIdentity $interfaceIndex
    $category = Get-NetworkCategory $interfaceIndex
    Write-Line "Adapter: $($adapter.InterfaceDescription), media type $($adapter.PhysicalMediaType), network category $category."

    # Nothing is written before the script can tell the network it started on: a restore
    # has to be sure it is back on it before it writes that network's setting.
    if (-not $ReadOnly -and -not $firstIdentity) {
        throw 'Windows does not name a network for this adapter, so the script cannot tell later that it is back on it. Nothing was changed.'
    }

    # Step 1
    $baseline = Get-State 'Step 1: first network, nothing changed yet' $guid $interfaceGuid $true
    $original = $baseline.readAsTheAppReadsIt
    $wlanProfileName = if ($AdapterName) { $null } else { Get-WlanProfileName $adapter.Name $firstIdentity }
    $snapshot = [ordered]@{
        takenAt              = (Get-Date -Format 's')
        interfaceGuid        = $interfaceGuid
        adapterName          = $adapter.Name
        firstNetworkIdentity = $firstIdentity
        wlanProfileName      = $wlanProfileName
        original             = $original
    }
    $snapshot | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $snapshotPath -Encoding UTF8
    Write-Line "Snapshot of the original settings: $snapshotPath"
    Write-Line '(It holds your Wi-Fi network name so that a restore can find it again. Do not share that file; the transcript holds no network name unless you type a second network name.)'

    if (-not (Test-ListEmpty $original 'nameServer')) {
        Write-Line 'NOTE: this adapter has DNS servers of its own for every network. They are cleared for the measurement, so that only the network''s setting is measured, and written back at the end.'
    }

    if ($ReadOnly) {
        Write-Line 'Read only: no settings were written.'
        return
    }

    # Clear the adapter's own list: while it is set Windows uses it and the network's list
    # is not what is measured. The restore writes it back.
    Write-Heading 'Step 1b: clear the adapter''s own list, so only the network''s setting is measured'
    $codes = Write-AdapterServers $guid '' ''
    Start-Sleep -Seconds 4
    $cleared = Get-State 'Step 1b: adapter list cleared' $guid $interfaceGuid $false
    Add-Claim 'The adapter''s own list can be cleared and reads back empty' $(if ((Test-AllZero $codes) -and (Test-ListEmpty $cleared.readAsTheAppReadsIt 'nameServer')) { 'PASS' } else { 'FAIL' }) ("write result codes: {0}; adapter list read back: IPv4 '{1}', IPv6 '{2}'" -f ($codes -join ','), $cleared.readAsTheAppReadsIt.ipv4.nameServer, $cleared.readAsTheAppReadsIt.ipv6.nameServer)
    $networkOwnAddresses = $cleared.effectiveDnsAddresses

    # Step 2
    Write-Heading 'Step 2: write Quad9 to this network only (profile name server and DNS over HTTPS profile)'
    $codes = Write-Quad9ToNetworkProfile $guid
    Start-Sleep -Seconds 4
    $afterProfile = Get-State 'Step 2: after writing the network profile' $guid $interfaceGuid $true
    $read = $afterProfile.readAsTheAppReadsIt
    $adapterListStillEmpty = Test-ListEmpty $read 'nameServer'
    Add-Claim 'The write lands on the connected network, not the adapter' $(if ((Test-AllZero $codes) -and (Test-ProfileHoldsQuad9 $read) -and $adapterListStillEmpty) { 'PASS' } else { 'FAIL' }) ("write result codes: {0}; network list read back: IPv4 '{1}', IPv6 '{2}'; adapter list read back: IPv4 '{3}', IPv6 '{4}'" -f ($codes -join ','), $read.ipv4.profileNameServer, $read.ipv6.profileNameServer, $read.ipv4.nameServer, $read.ipv6.nameServer)
    Add-Claim 'The read-back shows DNS over HTTPS required, fallback not allowed, for both address families' $(if (Test-ProfileHoldsQuad9 $read) { 'PASS' } else { 'FAIL' }) ("flags per property, IPv4: {0}; IPv6: {1}" -f ((@($read.ipv4.profileServerProperties) | ForEach-Object { $_.dohFlags }) -join ', '), ((@($read.ipv6.profileServerProperties) | ForEach-Object { $_.dohFlags }) -join ', '))
    Add-Claim 'Windows uses the network setting' $(if (Test-OnlyAddresses $afterProfile.effectiveDnsAddresses $quad9Addresses) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses: {0} (before: {1})" -f ($afterProfile.effectiveDnsAddresses -join ', '), ($networkOwnAddresses -join ', '))
    Add-Claim 'Quad9 received the test lookup over DNS over HTTPS' $(if ($afterProfile.quad9TestLookup.outcome -eq 'answered' -and $afterProfile.quad9TestLookup.detail -match 'doh') { 'PASS' } else { 'FAIL' }) ("Quad9 test lookup: {0} / {1}" -f $afterProfile.quad9TestLookup.outcome, $afterProfile.quad9TestLookup.detail)

    # Step 3
    Write-Heading 'Step 3: does no-fallback hold when the encrypted connection is blocked?'
    if (-not (Get-FirewallProfileEnabled $category)) {
        Add-Claim 'DNS over HTTPS with no fallback holds' 'NOT TESTED' "Windows Defender Firewall is not on for this network's category ($category), so the block would not be enforced."
    }
    else {
        Add-QuadNineBlock
        try {
            Start-Sleep -Seconds 2
            $blocked = Invoke-Quad9TestLookup
            Write-Line ("Quad9 test lookup with port 443 to the Quad9 addresses blocked: {0}" -f ($blocked | ConvertTo-Json -Compress))
        }
        finally {
            Remove-FirewallRule
        }
        if ($blocked.outcome -eq 'no answer') {
            Add-Claim 'DNS over HTTPS with no fallback holds' 'PASS' "With the encrypted connection blocked, the lookup got no answer: $($blocked.detail). Windows did not send it as plain DNS."
        }
        elseif ($blocked.detail -match 'doh') {
            Add-Claim 'DNS over HTTPS with no fallback holds' 'INCONCLUSIVE' 'Quad9 still received the lookup over DNS over HTTPS while the block was on: a connection opened before the block survived it. Run the script again.'
        }
        else {
            Add-Claim 'DNS over HTTPS with no fallback holds' 'FAIL' "With the encrypted connection blocked, Quad9 received the lookup another way: $($blocked.detail). Windows fell back to plain DNS."
        }

        $recovered = $null
        for ($attempt = 1; $attempt -le 5 -and -not $recovered; $attempt++) {
            Start-Sleep -Seconds 3
            $retry = Invoke-Quad9TestLookup
            Write-Line ("Quad9 test lookup after the block was removed, attempt {0}: {1}" -f $attempt, ($retry | ConvertTo-Json -Compress))
            if ($retry.outcome -eq 'answered' -and $retry.detail -match 'doh') { $recovered = $retry }
        }
        Add-Claim 'Encrypted lookups work again once the block is removed' $(if ($recovered) { 'PASS' } else { 'FAIL' }) $(if ($recovered) { 'Quad9 received a lookup over DNS over HTTPS again.' } else { 'No lookup reached Quad9 over DNS over HTTPS within five attempts.' })
    }

    # Step 4
    Write-Heading 'Step 4: the all-networks (adapter) setting while the network setting exists'
    $codes = Write-AdapterServers $guid $otherIpv4 $otherIpv6
    Start-Sleep -Seconds 4
    $overridden = Get-State 'Step 4: adapter setting written (Cloudflare, plain), network setting still Quad9' $guid $interfaceGuid $true
    Add-Claim 'The all-networks setting overrides the network setting when set' $(if ((Test-AllZero $codes) -and (Test-OnlyAddresses $overridden.effectiveDnsAddresses $otherAddresses)) { 'PASS' } else { 'FAIL' }) ("write result codes: {0}; effective DNS addresses with both set: {1}; Quad9 test lookup: {2} / {3}" -f ($codes -join ','), ($overridden.effectiveDnsAddresses -join ', '), $overridden.quad9TestLookup.outcome, $overridden.quad9TestLookup.detail)

    $codes = Write-AdapterServers $guid '' ''
    Start-Sleep -Seconds 4
    $handedBack = Get-State 'Step 4: adapter setting cleared again' $guid $interfaceGuid $true
    Add-Claim 'Clearing the adapter setting hands lookups back to the network setting' $(if ((Test-AllZero $codes) -and (Test-ListEmpty $handedBack.readAsTheAppReadsIt 'nameServer') -and (Test-OnlyAddresses $handedBack.effectiveDnsAddresses $quad9Addresses)) { 'PASS' } else { 'FAIL' }) ("write result codes: {0}; adapter list read back: IPv4 '{1}', IPv6 '{2}'; effective DNS addresses: {3}" -f ($codes -join ','), $handedBack.readAsTheAppReadsIt.ipv4.nameServer, $handedBack.readAsTheAppReadsIt.ipv6.nameServer, ($handedBack.effectiveDnsAddresses -join ', '))

    # Step 5
    if ($SkipSecondNetwork -or $AdapterName) {
        Add-Claim 'Another Wi-Fi network uses its own DNS servers' 'NOT TESTED' 'Skipped: -SkipSecondNetwork or -AdapterName was given.'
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
            netsh wlan connect name="$second" interface="$($adapter.Name)" | Out-Null
        }
        $secondIdentity = Wait-ForNetwork $interfaceIndex { param($name) $name -ne $firstIdentity } 90
        if (-not $secondIdentity) {
            Add-Claim 'Another Wi-Fi network uses its own DNS servers' 'NOT TESTED' 'The PC did not connect to a different Wi-Fi network within 90 seconds.'
        }
        else {
            $onSecond = Get-State 'Step 5: second network (its name is not recorded)' $guid $interfaceGuid $true
            $ownServers = (@($onSecond.effectiveDnsAddresses).Count -gt 0) -and -not (Test-Contains $onSecond.effectiveDnsAddresses $quad9Addresses)
            $noNetworkSetting = Test-ListEmpty $onSecond.readAsTheAppReadsIt 'profileNameServer'
            Add-Claim 'Another Wi-Fi network uses its own DNS servers' $(if ($ownServers -and $noNetworkSetting) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses on the second network: {0}; its own network list read back: IPv4 '{1}', IPv6 '{2}'; Quad9 test lookup: {3} / {4}" -f ($onSecond.effectiveDnsAddresses -join ', '), $onSecond.readAsTheAppReadsIt.ipv4.profileNameServer, $onSecond.readAsTheAppReadsIt.ipv6.profileNameServer, $onSecond.quad9TestLookup.outcome, $onSecond.quad9TestLookup.detail)

            Write-Line 'Reconnecting to the first network.'
            netsh wlan connect name="$wlanProfileName" interface="$($adapter.Name)" | Out-Null
            $backIdentity = Wait-ForNetwork $interfaceIndex { param($name) $name -eq $firstIdentity } 90
            if ($backIdentity) {
                $onFirstAgain = Get-State 'Step 5: back on the first network' $guid $interfaceGuid $true
                Add-Claim 'The first network keeps its Quad9 setting after the PC has been on another network' $(if ((Test-OnlyAddresses $onFirstAgain.effectiveDnsAddresses $quad9Addresses) -and (Test-ProfileHoldsQuad9 $onFirstAgain.readAsTheAppReadsIt)) { 'PASS' } else { 'FAIL' }) ("effective DNS addresses: {0}; network list read back: IPv4 '{1}'" -f ($onFirstAgain.effectiveDnsAddresses -join ', '), $onFirstAgain.readAsTheAppReadsIt.ipv4.profileNameServer)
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
            $interfaceIndex = [int]$adapter.ifIndex
            $onFirstNetwork = ((Get-NetworkIdentity $interfaceIndex) -eq $firstIdentity)
            if (-not $onFirstNetwork -and -not $AdapterName) {
                Write-Line 'Reconnecting to the first network.'
                netsh wlan connect name="$wlanProfileName" interface="$($adapter.Name)" | Out-Null
                $onFirstNetwork = [bool](Wait-ForNetwork $interfaceIndex { param($name) $name -eq $firstIdentity } 90)
            }
            # The adapter's own list is the same on every network and is always written back.
            # The network's own list is written only once the PC is on the first network:
            # written anywhere else it would land on the wrong network.
            $codes = Restore-FromSnapshot $guid $original $onFirstNetwork
            Start-Sleep -Seconds 4
            $final = Get-State 'After restore' $guid $adapter.InterfaceGuid $false
            $sameAsOriginal = (Get-ComparableText $final.readAsTheAppReadsIt $onFirstNetwork) -eq (Get-ComparableText $original $onFirstNetwork)
            $restored = $sameAsOriginal -and (Test-AllZero $codes) -and $onFirstNetwork
            $observed = "restore result codes: {0}; read back identical to the snapshot: {1}; back on the first network: {2}" -f ($codes -join ','), $sameAsOriginal, $onFirstNetwork
            Add-Claim 'Every setting was put back as found' $(if ($restored) { 'PASS' } else { 'FAIL' }) $observed
            if (-not $restored) {
                Write-Line "Settings were NOT all confirmed restored. Connect to the first network, then run again as administrator with: -RestoreFrom `"$snapshotPath`""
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
