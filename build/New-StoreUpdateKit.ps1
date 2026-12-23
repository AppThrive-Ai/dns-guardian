<#
.SYNOPSIS
    Collects everything needed to update DNS Guardian in the Microsoft Store by hand in Partner
    Center: the package, the listing text, the ten captioned screenshots and a checklist.

.DESCRIPTION
    The listing text and screenshot captions come from docs/store/submission.json and the
    screenshots it names. The files are checked first (limits Partner Center documents, ten PNG
    screenshots of an accepted size, paths inside the repository, the package identity), so a
    problem fails the run instead of the upload. Nothing is sent anywhere: this script makes no
    network call and uses no credential.

.PARAMETER PackagePath
    The unsigned Store .msix built by build/New-StorePackage.ps1.

.PARAMETER KitPath
    The folder to write; an existing one is replaced.

.PARAMETER ContentPath
    The file with the listing text and screenshots, docs/store/submission.json by default.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackagePath,
    [Parameter(Mandatory)] [string] $KitPath,
    [string] $ContentPath = (Join-Path $PSScriptRoot '..\docs\store\submission.json')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'StoreUpdateKit.ps1')

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$content = Read-StoreSubmissionContent -ContentPath $ContentPath -RepositoryRoot $repositoryRoot
$kit = New-StoreUpdateKit -PackagePath $PackagePath -Content $content -KitPath $KitPath
Write-StoreKitSummary -Kit $kit
