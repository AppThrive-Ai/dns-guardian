<#
.SYNOPSIS
    Removes the DNS Guardian test package and the test certificate.

.DESCRIPTION
    1. Uninstalls DNS Guardian for the current user.
    2. Removes the test signing certificate from this computer's "Trusted People" store
       (needs administrator rights).

    IMPORTANT: Windows does not let a packaged app run code while it is being uninstalled.
    DNS settings therefore stay exactly as they are at the moment of uninstalling. This
    build can change DNS when you ask it to. If you do not want to keep the DNS settings it
    applied, choose "Restore previous settings" or "Use automatic DNS" in the app BEFORE uninstalling.
    If you already uninstalled, set DNS back by hand in
    Windows Settings > Network & internet > (your connection) > DNS server assignment > Automatic.

    Run from an elevated PowerShell window:
        powershell -ExecutionPolicy Bypass -File .\Uninstall-DnsGuardianTestPackage.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageName = 'AppThrive.DnsGuardian'
$testCertificateSubject = 'CN=DNS Guardian Test Signing'

Get-Process -Name 'DnsGuardian.App' -ErrorAction SilentlyContinue | Stop-Process -Force

$installedPackages = @(Get-AppxPackage -Name $packageName)
if ($installedPackages.Count -eq 0) {
    Write-Host 'DNS Guardian is not installed for this user.'
}
foreach ($installedPackage in $installedPackages) {
    Write-Host "Removing $($installedPackage.PackageFullName)..."
    Remove-AppxPackage -Package $installedPackage.PackageFullName
}

$currentPrincipal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if ($currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Get-ChildItem 'Cert:\LocalMachine\TrustedPeople' |
        Where-Object { $_.Subject -eq $testCertificateSubject } |
        ForEach-Object {
            Write-Host "Removing test certificate $($_.Thumbprint)..."
            Remove-Item $_.PSPath
        }
}
else {
    Write-Warning 'Not running as administrator: the test certificate was left in the Trusted People store. Run this script elevated to remove it.'
}

Write-Host 'Done.'
