<#
.SYNOPSIS
    Installs the DNS Guardian test package from the folder this script is in.

.DESCRIPTION
    A test package is signed with a temporary self-signed certificate that Windows does not
    know. Windows only installs a package whose signing certificate it trusts (this is why
    the Install button is disabled when the .msix file is double-clicked). This script:

      1. Adds the test certificate to this computer's "Trusted People" store.
         This is the one step that needs administrator rights, so Windows asks for approval.
      2. Installs the Windows App Runtime the app depends on, if it is not present.
      3. Installs DNS Guardian for the user who ran the script.

    Installing DNS Guardian does not change any DNS setting.

    Run from an ordinary (not elevated) PowerShell window:
        powershell -ExecutionPolicy Bypass -File .\Install-DnsGuardianTestPackage.ps1

    Use a non-critical test PC. Remove everything again with
    Uninstall-DnsGuardianTestPackage.ps1.

.PARAMETER TrustCertificateOnly
    Used by the script itself for its elevated step. Only trusts the certificate.
#>
[CmdletBinding()]
param(
    [switch] $TrustCertificateOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageDirectory = $PSScriptRoot
$certificatePath = Join-Path $packageDirectory 'DnsGuardian-TestSigning.cer'
$runtimePackagePath = Join-Path $packageDirectory 'Microsoft.WindowsAppRuntime.2.msix'

$currentPrincipal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
$isElevated = $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if ($TrustCertificateOnly) {
    Import-Certificate -FilePath $certificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
    return
}

$appPackage = Get-ChildItem -Path $packageDirectory -Filter 'DnsGuardian_*.msix' | Select-Object -First 1
if (-not $appPackage) {
    throw "No DnsGuardian_*.msix package was found in $packageDirectory."
}

Write-Host 'Trusting the DNS Guardian test certificate on this computer...'
if ($isElevated) {
    Import-Certificate -FilePath $certificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
}
else {
    # Only the certificate step is elevated. The app itself is installed below, without
    # administrator rights, so that it is installed for the person using the PC even when
    # Windows runs elevated programs under a separate administrator account.
    Write-Host 'Windows will ask for administrator approval for this one step.'
    $currentShellPath = (Get-Process -Id $PID).Path
    $elevatedStep = Start-Process -FilePath $currentShellPath -Verb RunAs -Wait -PassThru -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-TrustCertificateOnly')
    if ($elevatedStep.ExitCode -ne 0) {
        throw 'The test certificate could not be trusted. Nothing was installed.'
    }
}

Write-Host "Installing $($appPackage.Name)..."
# An earlier test build may be running in the notification area. Windows closes it so that
# the new version can replace it.
Add-AppxPackage -Path $appPackage.FullName -DependencyPath $runtimePackagePath -ForceApplicationShutdown

Write-Host ''
Write-Host 'DNS Guardian is installed. Start it from the Start menu.'
if ($isElevated) {
    Write-Host 'NOTE: this window is elevated. Start DNS Guardian from the Start menu, not from here,'
    Write-Host 'so that it runs without administrator rights as it is designed to.'
}
