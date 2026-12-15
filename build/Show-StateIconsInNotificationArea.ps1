<#
.SYNOPSIS
    Shows the state icons in the notification area for a few minutes, so that a change to
    them can be judged on the real taskbar before the app uses it.

.DESCRIPTION
    Puts one icon per state in the notification area, from the .ico files in the app's
    Assets folder, at the size Windows uses at this display scale, and removes them again
    after the given time. It uses the set for a dark or a light taskbar as Windows is set
    (read from the Personalize settings; nothing is written). Windows puts new icons in
    the overflow, behind the arrow at the left of the notification area: open it, or drag
    the icons onto the taskbar, to see them beside each other.

    This is a developer's tool. It starts nothing of DNS Guardian and reads or changes no
    DNS setting.

.PARAMETER Minutes
    How long the icons stay. Close the PowerShell window to remove them sooner.

.PARAMETER Taskbar
    Dark or Light, to see the other set whatever Windows is set to.
#>
[CmdletBinding()]
param(
    [ValidateRange(1, 60)]
    [int] $Minutes = 5,

    [ValidateSet('AsWindowsIsSet', 'Dark', 'Light')]
    [string] $Taskbar = 'AsWindowsIsSet'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Windows.Forms, System.Drawing

# Without this PowerShell is told that every display is at 100%: the 16-pixel image
# would be taken and Windows would enlarge it, blurred, which is not what the app shows.
Add-Type -Namespace DnsGuardianIconPreview -Name NativeMethods -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();'
[void][DnsGuardianIconPreview.NativeMethods]::SetProcessDPIAware()

$assetsDirectory = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\DnsGuardian.App\Assets'

$isTaskbarLight = switch ($Taskbar) {
    'Dark' { $false }
    'Light' { $true }
    default {
        $personalize = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' -ErrorAction SilentlyContinue
        [bool]($personalize -and $personalize.PSObject.Properties['SystemUsesLightTheme'] -and $personalize.SystemUsesLightTheme -eq 1)
    }
}
$fileNameSuffix = if ($isTaskbarLight) { 'OnLightTaskbar' } else { '' }

$states = [ordered]@{
    Secured       = 'DNS Secured'
    PartlySecured = 'DNS Partly Secured'
    NotSecured    = 'DNS Not Secured'
    NoInternet    = 'No Internet'
    ViaVpn        = 'DNS Guardian: DNS via VPN "Quad9"'
}
$notifyIcons = foreach ($stateName in $states.Keys) {
    $iconPath = Join-Path $assetsDirectory "State$stateName$fileNameSuffix.ico"
    $notifyIcon = [System.Windows.Forms.NotifyIcon]::new()
    $notifyIcon.Icon = [System.Drawing.Icon]::new($iconPath, [System.Windows.Forms.SystemInformation]::SmallIconSize)
    $notifyIcon.Text = if ($states[$stateName] -like 'DNS Guardian:*') { $states[$stateName] } else { "Icon preview: $($states[$stateName])" }
    $notifyIcon.Visible = $true
    $notifyIcon
}

$smallIconSize = [System.Windows.Forms.SystemInformation]::SmallIconSize
Write-Host "Showing $(@($notifyIcons).Count) icons at $($smallIconSize.Width) pixels, the set for a $(if ($isTaskbarLight) { 'light' } else { 'dark' }) taskbar, for $Minutes minutes."

$timer = [System.Windows.Forms.Timer]::new()
$timer.Interval = $Minutes * 60 * 1000
$timer.Add_Tick({ [System.Windows.Forms.Application]::ExitThread() })
$timer.Start()
try {
    [System.Windows.Forms.Application]::Run()
}
finally {
    $timer.Dispose()
    foreach ($notifyIcon in $notifyIcons) {
        $notifyIcon.Visible = $false
        $notifyIcon.Dispose()
    }
}
