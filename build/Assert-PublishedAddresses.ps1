<#
.SYNOPSIS
    Fails while any address of the About block is still a placeholder. A Store release
    must not ship with one.

.DESCRIPTION
    Reads the four addresses from src/DnsGuardian.Core/About/PublishedAddresses.cs: the
    privacy policy, the terms of use, the license agreement and the source code. Each
    must be an https address. The script changes nothing and contacts nothing.

    Run it as the first step of building a package for the Store. Test packages
    (New-TestPackage.ps1) do not run it and build as before.

.EXAMPLE
    ./build/Assert-PublishedAddresses.ps1
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$sourcePath = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DnsGuardian.Core\About\PublishedAddresses.cs'
$sourceText = [System.IO.File]::ReadAllText($sourcePath)

$namesOfAddresses = [ordered]@{
    PrivacyPolicy    = 'Privacy policy'
    TermsOfUse       = 'Terms of use'
    LicenseAgreement = 'License agreement'
    SourceCode       = 'Source code'
}

$missing = @()
foreach ($propertyName in $namesOfAddresses.Keys) {
    $match = [regex]::Match($sourceText, "public static string $propertyName \{ get; \} = `"([^`"]*)`";")
    if (-not $match.Success) {
        throw "Could not find the address '$propertyName' in $sourcePath. The script and the file no longer agree."
    }
    if ($match.Groups[1].Value -notmatch '^https://\S+$') {
        $missing += $namesOfAddresses[$propertyName]
    }
}

if ($missing.Count -gt 0) {
    throw "Not ready for a Store release: no https address is set for $($missing -join ', '). Set each in src/DnsGuardian.Core/About/PublishedAddresses.cs once its document is published."
}

Write-Host 'Every address of the About block is set.'
