<#
.SYNOPSIS
    Builds the x64 package to upload to the Microsoft Store, runs the Windows App
    Certification Kit on it and records the result in docs/store-release.md.

.DESCRIPTION
    Steps:
      1. build/Assert-PublishedAddresses.ps1: stops here while any address of the About
         block is still empty.
      2. build/New-TestPackage.ps1 -Store: builds the package with the identity below, the
         version <MajorVersion>.<MinorVersion>.<BuildNumber>.0 and the build property
         DnsGuardianPublicPackage=true (no "Preview" in the title bar, policy 10.1.2).
         The package is not signed; the Store signs it.
      3. The Windows App Certification Kit on that package (needs an elevated PowerShell),
         and its result written between the kit-run markers of docs/store-release.md.

    It needs no secret.

.PARAMETER IdentityName
    The package identity name Partner Center reserved (Product identity, Package/Identity/Name).
    The default is the test identity, which Partner Center refuses.

.PARAMETER Publisher
    The publisher Partner Center assigned (Package/Identity/Publisher, "CN=..."). The default
    is the test identity.

.PARAMETER PublisherDisplayName
    Must equal the publisher name of the Partner Center account, letter for letter. That
    account was registered as AppThrive.Ai, and the owner chose to keep it (2026-12-17).

.PARAMETER MajorVersion
    First part of the package version. Microsoft requires 1 or more. The fourth part is 0.

.PARAMETER BuildNumber
    Third part of the package version; each upload must be higher than the one before.

.PARAMETER SkipCertificationKit
    Builds the package and stops after step 2. Nothing is recorded in docs/store-release.md.
    For a shell where the kit cannot be run, such as the Store pipeline's runner; the kit's result is then not recorded.

.EXAMPLE
    ./build/New-StorePackage.ps1 -IdentityName 'Reserved.Name' -Publisher 'CN=00000000-0000-0000-0000-000000000000' -BuildNumber 5100
#>
[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9.\-]{2,49}$')]
    [string] $IdentityName = 'AppThrive.DnsGuardian',

    [ValidatePattern('^CN=.+')]
    [string] $Publisher = 'CN=DNS Guardian Test Signing',

    [ValidateNotNullOrEmpty()]
    [string] $PublisherDisplayName = 'AppThrive.Ai',

    [ValidateRange(1, 65535)]
    [int] $MajorVersion = 1,

    [ValidateRange(0, 65535)]
    [int] $MinorVersion = 0,

    [ValidateRange(0, 65535)]
    [int] $BuildNumber = 0,

    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\store-package'),

    [switch] $SkipCertificationKit
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$storeReleaseDocumentPath = Join-Path $repositoryRoot 'docs\store-release.md'
. (Join-Path $PSScriptRoot 'StoreCertification.ps1')

# --- 1: the About block must be complete -------------------------------------------------------
& (Join-Path $PSScriptRoot 'Assert-PublishedAddresses.ps1')

if ($Publisher -eq 'CN=DNS Guardian Test Signing' -or $IdentityName -eq 'AppThrive.DnsGuardian') {
    Write-Warning 'The package keeps the test identity. Partner Center refuses it: pass -IdentityName and -Publisher from the reservation.'
}

# --- 2: build the unsigned x64 upload package --------------------------------------------------
& (Join-Path $PSScriptRoot 'New-TestPackage.ps1') `
    -Store `
    -StoreIdentityName $IdentityName `
    -StorePublisher $Publisher `
    -StorePublisherDisplayName $PublisherDisplayName `
    -StoreMajorVersion $MajorVersion `
    -StoreMinorVersion $MinorVersion `
    -BuildNumber $BuildNumber `
    -Platform x64 `
    -OutputDirectory $OutputDirectory
$OutputDirectory = (Resolve-Path $OutputDirectory).Path

$packageVersion = "$MajorVersion.$MinorVersion.$BuildNumber.0"
$packagePath = Join-Path $OutputDirectory "DnsGuardian_${packageVersion}_x64.msix"
if (-not (Test-Path $packagePath)) {
    throw "The package $packagePath was not produced."
}

# --- 3: the Windows App Certification Kit ------------------------------------------------------
if ($SkipCertificationKit) {
    Write-Warning 'The Windows App Certification Kit was skipped. Nothing was recorded in docs/store-release.md. The Store update is made from such a package and relies on Microsoft''s certification; run the kit by hand where you want its result recorded.'
    return
}

$kitResult = Invoke-CertificationKit -PackagePath $packagePath -ReportDirectory $OutputDirectory
$section = Format-CertificationResultSection `
    -Result $kitResult `
    -PackageFileName (Split-Path $packagePath -Leaf) `
    -PackageVersion $packageVersion `
    -PackageSha256 (Get-FileHash $packagePath -Algorithm SHA256).Hash `
    -RunDate (Get-Date)
Update-StoreReleaseResults -DocumentPath $storeReleaseDocumentPath -Section $section
Write-Host "Kit result: $($kitResult.OverallResult). Recorded in docs/store-release.md; the full report is in $OutputDirectory."
