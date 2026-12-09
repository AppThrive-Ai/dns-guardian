<#
.SYNOPSIS
    Switches the Windows contrast theme on and off while DNS Guardian runs, and counts
    how often the app ends. For a throwaway CI runner only (issue 27).

.DESCRIPTION
    Changes a Windows accessibility setting of the signed-in user, so it refuses to run
    outside CI. It reads and changes nothing about DNS.
#>
param(
    [int] $Rounds = 20,
    [int] $SecondsBetweenSwitches = 4
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($env:CI -ne 'true') { throw 'This script changes the contrast theme. It runs in CI only.' }

Add-Type @"
using System; using System.Runtime.InteropServices;
public static class ContrastTheme {
  [StructLayout(LayoutKind.Sequential)] public struct HIGHCONTRAST { public uint cbSize; public uint dwFlags; public IntPtr lpszDefaultScheme; }
  [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfoW(uint action, uint param, ref HIGHCONTRAST value, uint winIni);
  public static bool IsOn() {
    HIGHCONTRAST h = new HIGHCONTRAST(); h.cbSize = (uint)Marshal.SizeOf(typeof(HIGHCONTRAST));
    SystemParametersInfoW(0x42, h.cbSize, ref h, 0);
    return (h.dwFlags & 1) != 0;
  }
  public static bool Set(bool on) {
    HIGHCONTRAST h = new HIGHCONTRAST(); h.cbSize = (uint)Marshal.SizeOf(typeof(HIGHCONTRAST));
    SystemParametersInfoW(0x42, h.cbSize, ref h, 0);
    if (on) { h.dwFlags |= 1u; } else { h.dwFlags &= ~1u; }
    return SystemParametersInfoW(0x43, h.cbSize, ref h, 3);
  }
}
"@

function Start-DnsGuardian {
    Start-Process 'shell:AppsFolder\AppThrive.DnsGuardian_4zf19nvztswfe!App'
    foreach ($attempt in 1..30) {
        Start-Sleep -Seconds 1
        $process = Get-Process DnsGuardian.App -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($process -and $process.MainWindowHandle -ne 0) { Start-Sleep -Seconds 3; return $process.Id }
    }
    throw 'DNS Guardian did not open a window within 30 seconds.'
}

function Test-StillRunning([int] $processId) {
    return $null -ne (Get-Process -Id $processId -ErrorAction SilentlyContinue)
}

$processId = Start-DnsGuardian
"Started, process $processId. Contrast theme on at start: $([ContrastTheme]::IsOn())"
$endedAtOn = 0; $endedAtOff = 0; $switchesOn = 0; $switchesOff = 0
foreach ($round in 1..$Rounds) {
    [ContrastTheme]::Set($true) | Out-Null; $switchesOn++
    Start-Sleep -Seconds $SecondsBetweenSwitches
    $isOn = [ContrastTheme]::IsOn()
    if (-not (Test-StillRunning $processId)) {
        $endedAtOn++; "Round ${round}: ENDED after the contrast theme went on"
        [ContrastTheme]::Set($false) | Out-Null; Start-Sleep -Seconds $SecondsBetweenSwitches
        $processId = Start-DnsGuardian
        continue
    }
    [ContrastTheme]::Set($false) | Out-Null; $switchesOff++
    Start-Sleep -Seconds $SecondsBetweenSwitches
    if (-not (Test-StillRunning $processId)) {
        $endedAtOff++; "Round ${round}: ENDED after the contrast theme went off"
        $processId = Start-DnsGuardian
    } else {
        "Round ${round}: running (Windows reported the theme on: $isOn)"
    }
}

$result = "ended at on: $endedAtOn of $switchesOn; ended at off: $endedAtOff of $switchesOff"
$result
if ($env:GITHUB_STEP_SUMMARY) { "Variant $($env:WINDOW_BUTTONS_VARIANT): $result" >> $env:GITHUB_STEP_SUMMARY }

'--- Application log entries for the app ---'
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; StartTime = (Get-Date).AddHours(-1) } -ErrorAction SilentlyContinue |
    Where-Object { $_.Message -match 'DnsGuardian' } |
    Select-Object -First 12 |
    ForEach-Object { "[$($_.TimeCreated.ToString('HH:mm:ss'))] $($_.ProviderName) $($_.Id)"; ($_.Message -split "`n" | Select-Object -First 14) -join "`n" }
