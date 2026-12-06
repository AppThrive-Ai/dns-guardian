<#
.SYNOPSIS
    Installs the DNS Guardian test package from the folder this script is in.

.DESCRIPTION
    A test package is signed with a temporary self-signed certificate that Windows does not
    know. Windows only installs a package whose signing certificate it trusts, so this script:

      1. Adds the test certificate to this computer's "Trusted People" store.
         This is the one step that needs administrator rights.
      2. Installs the Windows App Runtime the app depends on, if it is not present.
      3. Installs DNS Guardian for the current user.

    Installing DNS Guardian does not change any DNS setting.

    Run from an elevated PowerShell window:
        powershell -ExecutionPolicy Bypass -File .\Install-DnsGuardianTestPackage.ps1

    Use a non-critical test PC. Remove everything again with
    Uninstall-DnsGuardianTestPackage.ps1.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageDirectory = $PSScriptRoot
$certificatePath = Join-Path $packageDirectory 'DnsGuardian-TestSigning.cer'
$runtimePackagePath = Join-Path $packageDirectory 'Microsoft.WindowsAppRuntime.2.msix'
$appPackage = Get-ChildItem -Path $packageDirectory -Filter 'DnsGuardian_*.msix' | Select-Object -First 1

if (-not $appPackage) {
    throw "No DnsGuardian_*.msix package was found in $packageDirectory."
}

$currentPrincipal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Trusting the test certificate needs administrator rights. Start PowerShell with "Run as administrator" and run this script again.'
}

Write-Host 'Trusting the DNS Guardian test certificate on this computer...'
Import-Certificate -FilePath $certificatePath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null

Write-Host "Installing $($appPackage.Name)..."
Add-AppxPackage -Path $appPackage.FullName -DependencyPath $runtimePackagePath

Write-Host ''
Write-Host 'DNS Guardian is installed. Start it from the Start menu.'
Write-Host 'NOTE: this window is elevated. Start DNS Guardian from the Start menu, not from here,'
Write-Host 'so that it runs without administrator rights as it is designed to.'
