<#
.SYNOPSIS
    Takes pictures of DNS Guardian in states this PC is not in, from a screenshot copy that
    is removed again afterwards.

.DESCRIPTION
    Needs no administrator rights, only Developer Mode, and PowerShell 7 and the .NET SDK to
    build the package. It changes no DNS or network setting
    and does not touch an installed DNS Guardian.

      1. Builds the screenshot package (New-TestPackage.ps1 with
         DNSGUARDIAN_SCREENSHOT_STATES=true and the managed helper, which cannot change DNS).
      2. Unpacks it and registers the folder for the current user under a name of this
         checkout's own, AppThrive.DnsGuardian.Screenshots.<8 characters>, beside the
         installed app.
      3. For each scene: names the state, starts the copy, opens the page and pictures the
         copy's own window, and composes it on a Store-size canvas.
      4. Puts back every Windows setting it changed, removes the copy and deletes its files.

    A scene is an object in a JSON file (build/store-scenes.json holds the ten of the Store
    listing):

      name         File name of the picture. Required.
      state        Secured, PartlySecured, NotSecured, NotSecuredDdrOn, ProviderUnencrypted,
                   Quad9NoBlocking, LocalDnsServer, NotRecognized, NotConfirmed, NoInternet,
                   NoInternetServersSetByHand or LongCaption. Required.
      connections  Starts with Ethernet or Wifi; default Wifi. See ScreenshotStates.cs.
      page         Home (default), Details, DnsOptions, LookupView, Preferences, History,
                   TechnicalDetails or About.
      theme        Light (default), Dark, or the name of a Windows contrast theme, such as
                   "High Contrast Black". A contrast theme changes the whole PC while the
                   scene is taken.
      textSize     Windows Text size in percent, 100 (default) to 225. Changes the whole PC
                   while the scene is taken.
      organization NoOrganization (default) or Organization.
      extra        For example ResultCard; see ScreenshotStates.FindExtra.
      test         Result of Quad9's test to show; default TestDoh. See
                   ScreenshotStates.FindQuad9TestResult.
      maximized    true to picture the window maximized.
      waitSeconds  Seconds to let the page settle; default 3, 9 for LookupView.

    Pictures of the notification-area menu and of notifications are not taken: they are not
    part of the app's window.

.PARAMETER ScenesPath
    The JSON file with the scenes; build/store-scenes.json by default.

.PARAMETER Scene
    Names (wildcards allowed) of the scenes to take. All of them by default.

.PARAMETER OutputDirectory
    Receives the composed pictures, and in "window" the windows as captured; artifacts/pictures
    by default.

.PARAMETER PackagePath
    A screenshot package built earlier, to take pictures without building again, for example
    of the code before a change.

.PARAMETER CleanUp
    Only puts back the settings saved by a run that was cut off and removes the copy.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File build\New-ScreenshotPictures.ps1

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File build\New-ScreenshotPictures.ps1 -Scene 06-*
#>
[CmdletBinding()]
param(
    [string] $ScenesPath,
    [string[]] $Scene = @('*'),
    [string] $OutputDirectory,
    [string] $PackagePath,
    [ValidateRange(1366, 3840)] [int] $CanvasWidth = 1920,
    [ValidateRange(768, 2160)] [int] $CanvasHeight = 1080,
    [switch] $CleanUp
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Windows PowerShell has the Appx, System.Drawing and UI Automation parts this needs built in.
if ($PSVersionTable.PSEdition -ne 'Desktop') {
    throw 'Run this with Windows PowerShell: powershell -NoProfile -ExecutionPolicy Bypass -File build\New-ScreenshotPictures.ps1'
}

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
# Not parameter defaults: Windows PowerShell has no $PSScriptRoot there when started with -File.
if (-not $ScenesPath) { $ScenesPath = Join-Path $PSScriptRoot 'store-scenes.json' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repositoryRoot 'artifacts\pictures' }
# Started with -File, a list such as 06-*,07-* arrives as one string.
$Scene = @($Scene -split ',')
$workDirectory = Join-Path $repositoryRoot 'artifacts\screenshot-copy'
$layoutDirectory = Join-Path $workDirectory 'layout'
# Each checkout's copy has a name and a notification identity of its own, so that two checkouts
# at work on one PC never replace or remove each other's copy.
$checkoutHash = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($repositoryRoot.ToLowerInvariant()))
$copyFamily = 'AppThrive.DnsGuardian.Screenshots'
$copyPackageName = "$copyFamily.$(-join ($checkoutHash[0..3] | ForEach-Object { $_.ToString('x2') }))"
$copyActivatorId = (New-Object Guid (, [byte[]] $checkoutHash[0..15])).ToString().ToUpperInvariant()
# Outside the repository, so that a later run from any checkout can put the settings back.
$savedSettingsPath = Join-Path $env:LOCALAPPDATA 'DnsGuardianPictures\saved-settings.json'
$accessibilityKey = 'HKCU:\SOFTWARE\Microsoft\Accessibility'
$highContrastKey = 'HKCU:\Control Panel\Accessibility\HighContrast'

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class PictureWindows {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct HIGHCONTRAST { public int cbSize; public uint dwFlags; public IntPtr lpszDefaultScheme; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr deviceContext, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(uint action, uint size, ref HIGHCONTRAST value, uint update);

    public static string GetContrast(out uint flags) {
        IntPtr buffer = Marshal.AllocHGlobal(1024);
        try {
            Marshal.WriteInt16(buffer, 0);
            HIGHCONTRAST value = new HIGHCONTRAST();
            value.cbSize = Marshal.SizeOf(typeof(HIGHCONTRAST));
            value.lpszDefaultScheme = buffer;
            if (!SystemParametersInfo(0x42, (uint)value.cbSize, ref value, 0)) { throw new InvalidOperationException("Windows did not report the contrast setting."); }
            flags = value.dwFlags;
            return value.lpszDefaultScheme == IntPtr.Zero ? "" : Marshal.PtrToStringUni(value.lpszDefaultScheme);
        } finally { Marshal.FreeHGlobal(buffer); }
    }

    public static void SetContrast(uint flags, string schemeName) {
        HIGHCONTRAST value = new HIGHCONTRAST();
        value.cbSize = Marshal.SizeOf(typeof(HIGHCONTRAST));
        value.dwFlags = flags;
        value.lpszDefaultScheme = Marshal.StringToHGlobalUni(schemeName);
        try {
            // Saved to the profile and announced, so that running programs redraw.
            if (!SystemParametersInfo(0x43, (uint)value.cbSize, ref value, 3)) { throw new InvalidOperationException("Windows did not accept the contrast setting."); }
        } finally { Marshal.FreeHGlobal(value.lpszDefaultScheme); }
    }
}
'@
# Without this Windows reports window sizes scaled down and the pictures come out cropped.
[void][PictureWindows]::SetProcessDPIAware()

# --- scenes ----------------------------------------------------------------------------------

function Read-Scenes {
    # Only states that replace every address of the connection are accepted, and only with a
    # replaced connection: anything else would draw this PC's real network into a picture.
    $knownStates = @('Secured', 'PartlySecured', 'NotSecured', 'NotSecuredDdrOn', 'ProviderUnencrypted', 'Quad9NoBlocking',
        'LocalDnsServer', 'NotRecognized', 'NotConfirmed', 'NoInternet', 'NoInternetServersSetByHand', 'LongCaption')
    $knownPages = @('Home', 'Details', 'DnsOptions', 'LookupView', 'Preferences', 'History', 'TechnicalDetails', 'About')
    $knownProperties = @('name', 'state', 'connections', 'page', 'theme', 'textSize', 'organization', 'extra', 'test', 'maximized', 'waitSeconds')

    $entries = Get-Content -LiteralPath $ScenesPath -Raw | ConvertFrom-Json
    $scenes = foreach ($entry in $entries) {
        $unknown = @($entry.PSObject.Properties.Name | Where-Object { $_ -cnotin $knownProperties })
        if ($unknown.Count -gt 0) { throw "Unknown scene property: $($unknown -join ', ')." }
        $settings = @{ name = ''; state = ''; connections = 'Wifi'; page = 'Home'; theme = 'Light'; textSize = 100
            organization = 'NoOrganization'; extra = ''; test = 'TestDoh'; maximized = $false; waitSeconds = 0 }
        foreach ($property in $entry.PSObject.Properties) { $settings[$property.Name] = $property.Value }

        if ($settings.name -notmatch '^[\w\-]+$') { throw "A scene needs a name of letters, digits, - and _: '$($settings.name)'." }
        if ($settings.state -cnotin $knownStates) { throw "$($settings.name): unknown state '$($settings.state)'. Known: $($knownStates -join ', ')." }
        if ($settings.connections -cnotmatch '^(Ethernet|Wifi)\w*$') { throw "$($settings.name): connections must start with Ethernet or Wifi." }
        if ($settings.page -cnotin $knownPages) { throw "$($settings.name): unknown page '$($settings.page)'. Known: $($knownPages -join ', ')." }
        if ($settings.theme -cnotmatch '^(Light|Dark|High Contrast .+)$') { throw "$($settings.name): theme is Light, Dark or a contrast theme's name." }
        if ($settings.textSize -lt 100 -or $settings.textSize -gt 225) { throw "$($settings.name): textSize is 100 to 225." }
        if ($settings.organization -cnotin @('NoOrganization', 'Organization')) { throw "$($settings.name): organization is NoOrganization or Organization." }
        if ($settings.test -cnotmatch '^Test\w+$') { throw "$($settings.name): test must name a simulated result, so that this PC's own is never shown." }
        if ($settings.extra -match ';') { throw "$($settings.name): extra is one word." }
        if ($settings.waitSeconds -eq 0) { $settings.waitSeconds = if ($settings.page -eq 'LookupView') { 9 } else { 3 } }
        [pscustomobject] $settings
    }

    $chosen = @($scenes | Where-Object { $name = $_.name; @($Scene | Where-Object { $name -like $_ }).Count -gt 0 })
    if ($chosen.Count -eq 0) { throw "No scene in $ScenesPath matches $($Scene -join ', ')." }
    return $chosen
}

# --- Windows settings: save, set, put back ---------------------------------------------------

function Read-TextSize {
    $property = Get-ItemProperty $accessibilityKey -Name TextScaleFactor -ErrorAction SilentlyContinue
    if ($property) { return [int] $property.TextScaleFactor }
    return $null
}

function Read-ContrastSettings {
    $flags = [uint32] 0
    $schemeName = [PictureWindows]::GetContrast([ref] $flags)
    $values = @{}
    $key = Get-Item $highContrastKey
    foreach ($valueName in $key.GetValueNames()) {
        $values[$valueName] = @{ Kind = [string] $key.GetValueKind($valueName); Data = $key.GetValue($valueName, $null, 'DoNotExpandEnvironmentNames') }
    }
    return [pscustomobject] @{ Flags = $flags; SchemeName = $schemeName; Values = [pscustomobject] $values }
}

function Format-Settings($textSize, $contrast) {
    $values = ($contrast.Values.PSObject.Properties | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Value.Data)" }) -join '; '
    return "Text size $(if ($null -eq $textSize) { 'not set' } else { $textSize }); contrast flags $($contrast.Flags), scheme '$($contrast.SchemeName)'; $values"
}

function Set-TextSize($percent) {
    if ($null -eq $percent) {
        Remove-ItemProperty $accessibilityKey -Name TextScaleFactor -ErrorAction SilentlyContinue
        return
    }
    New-Item $accessibilityKey -ErrorAction SilentlyContinue | Out-Null
    Set-ItemProperty $accessibilityKey -Name TextScaleFactor -Value ([int] $percent) -Type DWord
}

function Save-SettingsOnce {
    if (Test-Path $savedSettingsPath) { return }
    New-Item -ItemType Directory -Force (Split-Path $savedSettingsPath -Parent) | Out-Null
    [pscustomobject] @{ TextSize = Read-TextSize; Contrast = Read-ContrastSettings; IsContrastChanged = $false } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $savedSettingsPath -Encoding UTF8
}

function Set-SceneSettings($sceneSettings) {
    $currentTextSize = Read-TextSize
    $effectiveTextSize = if ($null -eq $currentTextSize) { 100 } else { $currentTextSize }
    if ($effectiveTextSize -ne $sceneSettings.textSize) {
        Save-SettingsOnce
        # Not announced to running programs: the copy is started afterwards and reads it then.
        Set-TextSize $sceneSettings.textSize
    }

    $wantsContrast = $sceneSettings.theme -like 'High Contrast *'
    $contrast = Read-ContrastSettings
    $isContrastOn = ($contrast.Flags -band 1) -ne 0
    if (-not $wantsContrast -and -not $isContrastOn) { return }

    if (-not (Test-Path $savedSettingsPath) -and $isContrastOn) {
        throw 'A contrast theme is on. Turn it off and run again, or the pictures would not show what their scenes name.'
    }
    Save-SettingsOnce
    $saved = Get-Content -LiteralPath $savedSettingsPath -Raw | ConvertFrom-Json
    $saved.IsContrastChanged = $true
    $saved | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $savedSettingsPath -Encoding UTF8
    if ($wantsContrast) {
        [PictureWindows]::SetContrast($saved.Contrast.Flags -bor 1, $sceneSettings.theme)
    }
    else {
        [PictureWindows]::SetContrast($saved.Contrast.Flags, $saved.Contrast.SchemeName)
    }
    Start-Sleep -Seconds 5
}

function Restore-Settings {
    if (-not (Test-Path $savedSettingsPath)) {
        Write-Host 'No Windows setting was changed.'
        return
    }
    $saved = Get-Content -LiteralPath $savedSettingsPath -Raw | ConvertFrom-Json
    Set-TextSize $saved.TextSize
    if ($saved.IsContrastChanged) {
        [PictureWindows]::SetContrast($saved.Contrast.Flags, $saved.Contrast.SchemeName)
        # The call above rewrites the saved names of the person's contrast theme, so the
        # values are written back as they were, after it.
        foreach ($value in $saved.Contrast.Values.PSObject.Properties) {
            Set-ItemProperty $highContrastKey -Name $value.Name -Value $value.Value.Data -Type $value.Value.Kind
        }
        Start-Sleep -Seconds 4
    }

    $expected = Format-Settings $saved.TextSize $saved.Contrast
    $actual = Format-Settings (Read-TextSize) (Read-ContrastSettings)
    if ($saved.IsContrastChanged -and $actual -ne $expected) {
        throw "Windows settings were not restored.`nSaved: $expected`nNow:   $actual`nThe saved values stay in $savedSettingsPath."
    }
    if ((Read-TextSize) -ne $saved.TextSize) {
        throw "Text size was not restored to $($saved.TextSize). The saved values stay in $savedSettingsPath."
    }
    Remove-Item (Split-Path $savedSettingsPath -Parent) -Recurse -Force
    Write-Host "Windows settings restored and read back: $actual"
}

# --- the copy ----------------------------------------------------------------------------------

function Get-CopyProcesses {
    Get-Process -Name 'DnsGuardian.App' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith("$layoutDirectory\", [StringComparison]::OrdinalIgnoreCase) }
}

function Stop-CopyProcesses {
    $processes = @(Get-CopyProcesses)
    if ($processes.Count -gt 0) {
        $processes | Stop-Process -Force
        $processes | ForEach-Object { [void] $_.WaitForExit(10000) }
    }
}

function Remove-Copy {
    Stop-CopyProcesses
    # This checkout's copy, and any copy left registered by a checkout that is gone.
    $registered = @(Get-AppxPackage -Name "$copyFamily.*" |
            Where-Object { $_.Name -eq $copyPackageName -or -not (Test-Path "$($_.InstallLocation)") })
    foreach ($package in $registered) {
        # Removes the copy's data folder and startup entry with it.
        Remove-AppxPackage -Package $package.PackageFullName
        Write-Host "Removed $($package.PackageFullName)."
    }
    if (-not (Test-Path $workDirectory)) { return }
    for ($attempt = 1; $attempt -le 10 -and (Test-Path $workDirectory); $attempt++) {
        # Windows can hold the files for a few seconds after the removal.
        Start-Sleep -Seconds 1
        Remove-WorkDirectory
    }
    if (Test-Path $workDirectory) {
        $left = @(Get-Item $workDirectory) + @(Get-ChildItem $workDirectory -Recurse -Force -ErrorAction SilentlyContinue)
        $owners = ($left | ForEach-Object { (Get-Acl $_.FullName).Owner } | Sort-Object -Unique) -join ', '
        throw "$workDirectory could not be deleted: $($left.Count) items are left, owned by $owners. If that is not you, an administrator has to delete the folder."
    }
    Write-Host 'The copy and its files are removed.'
}

# Registering a folder leaves it owned by SYSTEM, with only read access for its creator, so an
# ordinary delete fails. No administrator is needed: the files inside stay the creator's, who
# may therefore grant access to them again, and the emptied folder can be removed through the
# right to delete what its parent holds. The order matters for that reason.
function Remove-WorkDirectory {
    if (Test-Path $layoutDirectory) {
        $userSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        if (Get-ChildItem $layoutDirectory -Force) {
            & icacls "$layoutDirectory\*" /grant "*${userSid}:F" /t /c /q | Out-Null
            Get-ChildItem $layoutDirectory -Force | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        }
        # Remove-Item is refused on the SYSTEM-owned folder itself; the plain call is not.
        try { [IO.Directory]::Delete($layoutDirectory) }
        catch [IO.IOException], [UnauthorizedAccessException] { Write-Verbose "$layoutDirectory is still there: $_" }
    }
    Remove-Item $workDirectory -Recurse -Force -ErrorAction SilentlyContinue
}

function Find-MakeAppx {
    $packagesRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $makeAppx = Get-ChildItem (Join-Path $packagesRoot 'microsoft.windows.sdk.buildtools') -Recurse -Filter 'makeappx.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\makeappx\.exe$' } |
        Sort-Object FullName -Descending |
        Select-Object -First 1
    if (-not $makeAppx) { throw "makeappx.exe was not found under $packagesRoot. Run 'dotnet restore' first." }
    return $makeAppx.FullName
}

function New-ScreenshotPackage {
    $packageDirectory = Join-Path $workDirectory 'package'
    $earlierValue = $env:DNSGUARDIAN_SCREENSHOT_STATES
    $env:DNSGUARDIAN_SCREENSHOT_STATES = 'true'
    try {
        # A managed helper refuses to change DNS, so this copy cannot, whatever is pressed in it.
        & pwsh -NoProfile -File (Join-Path $PSScriptRoot 'New-TestPackage.ps1') -OutputDirectory $packageDirectory -BuildNumber 9 -AllowManagedHelper | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "New-TestPackage.ps1 failed with exit code $LASTEXITCODE." }
    }
    finally { $env:DNSGUARDIAN_SCREENSHOT_STATES = $earlierValue }
    return (Get-ChildItem $packageDirectory -Filter 'DnsGuardian_*.msix' | Select-Object -First 1).FullName
}

function Register-Copy([string] $msixPath) {
    & (Find-MakeAppx) unpack /p $msixPath /d $layoutDirectory /o | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "makeappx unpack failed with exit code $LASTEXITCODE." }

    # A package without the screenshot states ignores the scene and shows this PC's network.
    $assembly = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $layoutDirectory 'DnsGuardian.App.dll')))
    $manifestPath = Join-Path $layoutDirectory 'AppxManifest.xml'
    $manifest = [IO.File]::ReadAllText($manifestPath)
    if (-not $assembly.Contains('ScreenshotStates') -or -not $manifest.Contains("Name=`"$copyFamily`"")) {
        throw "$msixPath is not a screenshot package."
    }

    # A copy for pictures needs no tamper protection, and it is left out so that Windows guards
    # no file of the folder against its removal.
    $manifest = $manifest -replace '(?s)\s*<uap10:PackageIntegrity>.*?</uap10:PackageIntegrity>', ''
    $manifest = $manifest.Replace("Name=`"$copyFamily`"", "Name=`"$copyPackageName`"")
    # Never the installed app's notification identity, so that the copy cannot take it over.
    $manifest = $manifest -replace '(?i)F1CD5C20-AEFC-4D6F-89A5-E84A003A4F3A', $copyActivatorId
    [IO.File]::WriteAllText($manifestPath, $manifest)
    foreach ($signingPart in 'AppxSignature.p7x', 'AppxBlockMap.xml', 'AppxMetadata') {
        Remove-Item (Join-Path $layoutDirectory $signingPart) -Recurse -Force -ErrorAction SilentlyContinue
    }

    # Windows' package service runs as SYSTEM and cannot read a folder only its owner can.
    & icacls $layoutDirectory /grant '*S-1-5-18:(OI)(CI)RX' /q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "icacls failed with exit code $LASTEXITCODE." }
    Add-AppxPackage -Register $manifestPath
    return Get-AppxPackage -Name $copyPackageName
}

# --- one picture -------------------------------------------------------------------------------

function Wait-Element($window, [string[]] $names, [switch] $CanBeInvoked) {
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        foreach ($name in $names) {
            $condition = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name
            if ($CanBeInvoked) {
                # A card and a text inside it can share a name; only the card opens its page.
                $invokable = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::IsInvokePatternAvailableProperty), $true
                $condition = New-Object Windows.Automation.AndCondition $condition, $invokable
            }
            $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
            if ($element) { return $element }
        }
        Start-Sleep -Milliseconds 500
    }
    throw "The window shows nothing named '$($names -join "' or '")'."
}

function Start-Copy($package) {
    Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!App"
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        Start-Sleep -Milliseconds 500
        $process = Get-CopyProcesses | Select-Object -First 1
        if ($process) {
            $process.Refresh()
            if ($process.MainWindowHandle -ne [IntPtr]::Zero) { return $process.MainWindowHandle }
        }
    }
    throw 'The window of the copy did not open.'
}

function Save-Window([IntPtr] $handle, [string] $path) {
    $rect = New-Object PictureWindows+RECT
    [void][PictureWindows]::GetWindowRect($handle, [ref] $rect)
    $bitmap = New-Object Drawing.Bitmap ($rect.Right - $rect.Left), ($rect.Bottom - $rect.Top)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $deviceContext = $graphics.GetHdc()
    # Draws this window only, never what lies over it. 2 = PW_RENDERFULLCONTENT: WinUI draws
    # through DirectComposition, which a plain PrintWindow misses.
    $isDrawn = [PictureWindows]::PrintWindow($handle, $deviceContext, 2)
    $graphics.ReleaseHdc($deviceContext)
    $graphics.Dispose()
    if (-not $isDrawn) { $bitmap.Dispose(); throw 'Windows did not draw the window.' }
    $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}

function Save-ComposedPicture([IntPtr] $handle, [string] $windowPath, [string] $path) {
    $scale = [PictureWindows]::GetDpiForWindow($handle) / 96.0

    # A captured window is black where Windows keeps its invisible resize borders. The title
    # bar is left out too: it says "Simulated", which is for whoever takes the picture. These
    # are the measures of the Store pictures already made (10, 40 and 12 pixels at 125%).
    $side = [int] [Math]::Round(8 * $scale)
    $left = $side
    $right = $side
    $top = [int] [Math]::Round(32 * $scale)
    $bottom = $side + 2

    $source = [Drawing.Image]::FromFile($windowPath)
    $width = $source.Width - $left - $right
    $height = $source.Height - $top - $bottom
    $inner = New-Object Drawing.Bitmap $width, $height
    $graphics = [Drawing.Graphics]::FromImage($inner)
    $graphics.DrawImage($source, (New-Object Drawing.Rectangle 0, 0, $width, $height), (New-Object Drawing.Rectangle $left, $top, $width, $height), [Drawing.GraphicsUnit]::Pixel)
    $graphics.Dispose()
    $source.Dispose()

    $margin = 40
    $fit = [Math]::Min(1.0, [Math]::Min(($CanvasWidth - 2 * $margin) / $width, ($CanvasHeight - 2 * $margin) / $height))
    if ($fit -lt 1.0) {
        Write-Warning "$(Split-Path $path -Leaf): the window ($width x $height) is larger than the canvas and is scaled to $([int] ($fit * 100))%. -CanvasWidth 3840 -CanvasHeight 2160 keeps it sharp."
        $scaled = New-Object Drawing.Bitmap ([int] ($width * $fit)), ([int] ($height * $fit))
        $graphics = [Drawing.Graphics]::FromImage($scaled)
        $graphics.InterpolationMode = 'HighQualityBicubic'
        $graphics.DrawImage($inner, 0, 0, $scaled.Width, $scaled.Height)
        $graphics.Dispose()
        $inner.Dispose()
        $inner = $scaled
    }

    $canvas = New-Object Drawing.Bitmap $CanvasWidth, $CanvasHeight
    $graphics = [Drawing.Graphics]::FromImage($canvas)
    $graphics.Clear([Drawing.Color]::FromArgb(232, 237, 242))
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.PixelOffsetMode = 'Half'
    $x = [int] (($CanvasWidth - $inner.Width) / 2)
    $y = [int] (($CanvasHeight - $inner.Height) / 2)
    # The bottom corners are rounded as Windows rounds them; outside the curve a captured
    # window is black.
    $diameter = [float] (16 * $scale)
    $shape = New-Object Drawing.Drawing2D.GraphicsPath
    $shape.AddLine($x, $y, $x + $inner.Width, $y)
    $shape.AddArc($x + $inner.Width - $diameter, $y + $inner.Height - $diameter, $diameter, $diameter, 0, 90)
    $shape.AddArc($x, $y + $inner.Height - $diameter, $diameter, $diameter, 90, 90)
    $shape.CloseFigure()
    $brush = New-Object Drawing.TextureBrush $inner
    $brush.TranslateTransform($x, $y)
    $graphics.FillPath($brush, $shape)
    $brush.Dispose()
    $shape.Dispose()
    $graphics.Dispose()
    $inner.Dispose()
    $canvas.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    $canvas.Dispose()
}

function Save-Scene($package, $sceneSettings) {
    Stop-CopyProcesses
    Set-SceneSettings $sceneSettings

    # Written before the start, so that the copy never shows or records this PC's own state.
    $localState = Join-Path $env:LOCALAPPDATA "Packages\$($package.PackageFamilyName)\LocalState"
    New-Item -ItemType Directory -Force $localState | Out-Null
    # No introduction card, and no entry to start the copy with Windows.
    Set-Content (Join-Path $localState 'preferences.json') '{"HasSeenIntroduction":true,"HasSetStartWithWindowsOnce":true,"HasSaidAppKeepsRunning":true}' -Encoding Ascii
    $appTheme = if ($sceneSettings.theme -like 'High Contrast *') { '' } else { $sceneSettings.theme }
    $words = @($sceneSettings.state, $sceneSettings.organization, $appTheme, $sceneSettings.extra, $sceneSettings.connections, $sceneSettings.test) -join ';'
    Set-Content (Join-Path $localState 'screenshot-state.txt') $words -NoNewline -Encoding Ascii

    $handle = Start-Copy $package
    $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
    # The title bar's mark is the proof that the copy read the scene.
    [void] (Wait-Element $window 'Simulated')
    if ($sceneSettings.maximized) { [void][PictureWindows]::ShowWindow($handle, 3) }
    Start-Sleep -Seconds 3

    $steps = switch ($sceneSettings.page) {
        'Home' { @() }
        'Details' { , @('Details: the path a lookup takes', 'Details') }
        'DnsOptions' { , @('DNS options') }
        'LookupView' { , @('How a lookup travels') }
        'Preferences' { , @('Preferences') }
        'History' { , @('History') }
        'TechnicalDetails' { @('Preferences'), @('Technical details') }
        'About' { @('Preferences'), @('About') }
    }
    foreach ($names in $steps) {
        $link = Wait-Element $window $names -CanBeInvoked
        $link.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Seconds 1
    }
    Start-Sleep -Seconds $sceneSettings.waitSeconds

    $windowPath = Join-Path $OutputDirectory "window\$($sceneSettings.name).png"
    Save-Window $handle $windowPath
    Save-ComposedPicture $handle $windowPath (Join-Path $OutputDirectory "$($sceneSettings.name).png")
    Stop-CopyProcesses
    Write-Host "Pictured $($sceneSettings.name)."
}

# --- run ---------------------------------------------------------------------------------------

# Two runs at once would save and restore each other's settings.
$onlyRun = New-Object Threading.Mutex $false, 'Local\DnsGuardianScreenshotPictures'
if (-not $onlyRun.WaitOne(0)) { throw 'Another run of this script is under way.' }
try {
    # A run that was cut off leaves its saved settings behind; they are put back first.
    if (Test-Path $savedSettingsPath) { Restore-Settings }
    Remove-Copy
    if ($CleanUp) { return }

    $scenes = @(Read-Scenes)
    $developerMode = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -ErrorAction SilentlyContinue
    if (-not $developerMode -or $developerMode.AllowDevelopmentWithoutDevLicense -ne 1) {
        throw 'Developer Mode is off (Windows Settings > System > For developers). The copy cannot be registered without it.'
    }
    # The scene replaces this PC's connection; with none to replace, the real reading would show.
    if (-not (Get-NetAdapter -Physical | Where-Object Status -eq 'Up')) {
        throw 'No Wi-Fi or Ethernet connection is up.'
    }
    if ($PackagePath) { $PackagePath = (Resolve-Path $PackagePath).Path }
    New-Item -ItemType Directory -Force (Join-Path $OutputDirectory 'window') | Out-Null
    $OutputDirectory = (Resolve-Path $OutputDirectory).Path

    try {
        New-Item -ItemType Directory -Force $workDirectory | Out-Null
        if (-not $PackagePath) { $PackagePath = New-ScreenshotPackage }
        $package = Register-Copy $PackagePath
        foreach ($sceneSettings in $scenes) { Save-Scene $package $sceneSettings }
    }
    finally {
        # The copy is removed even when a setting cannot be put back.
        try { Restore-Settings }
        finally { Remove-Copy }
    }
    Write-Host "Pictures are in $OutputDirectory"
}
finally {
    $onlyRun.ReleaseMutex()
    $onlyRun.Dispose()
}
