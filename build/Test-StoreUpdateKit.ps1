<#
.SYNOPSIS
    Tests build/StoreUpdateKit.ps1: the content checks and the files of the update kit.

.DESCRIPTION
    Builds a repository stand-in with ten real PNG files and a content file, then checks the
    refusals (missing, too few, too small or non-PNG screenshots, a path outside the repository,
    over-long text, another package identity) and the files the kit holds. Makes no network call.
    Exits 1 if any check fails.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'StoreUpdateKit.ps1')
Add-Type -AssemblyName System.Drawing

$workFolder = Join-Path ([System.IO.Path]::GetTempPath()) "store-update-kit-tests-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $workFolder | Out-Null
$failures = [System.Collections.Generic.List[string]]::new()
$checkCount = 0

function Assert-Equal($Expected, $Actual, [string] $Name) {
    $script:checkCount++
    if ($Expected -ne $Actual) {
        $script:failures.Add("$Name`: expected '$Expected' but got '$Actual'")
        Write-Host "FAIL  $Name (expected '$Expected', got '$Actual')"
    }
    else { Write-Host "ok    $Name" }
}

function Assert-Throws([scriptblock] $Action, [string] $MessagePattern, [string] $Name) {
    $script:checkCount++
    try { & $Action | Out-Null; $message = $null } catch { $message = $_.Exception.Message }
    if ($null -eq $message) {
        $script:failures.Add("$Name`: nothing was thrown")
        Write-Host "FAIL  $Name (nothing thrown)"
    }
    elseif ($message -notmatch $MessagePattern) {
        $script:failures.Add("$Name`: wrong error '$message'")
        Write-Host "FAIL  $Name (error was '$message')"
    }
    else { Write-Host "ok    $Name" }
}

function New-BlankPng([string] $Path, [int] $Width, [int] $Height) {
    $bitmap = [System.Drawing.Bitmap]::new($Width, $Height)
    try { $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
}

# A repository stand-in holding ten real PNG files and the content file that names them.
function New-TestRepository([string] $Name) {
    $root = Join-Path $workFolder $Name
    $screenshotFolder = Join-Path $root 'docs\store\screenshots'
    New-Item -ItemType Directory -Path $screenshotFolder | Out-Null
    $entries = foreach ($number in 1..10) {
        $file = 'shot{0:00}.png' -f $number
        New-BlankPng (Join-Path $screenshotFolder $file) 1366 768
        [ordered]@{ file = "docs/store/screenshots/$file"; caption = "Caption $number" }
    }
    $content = [ordered]@{
        language              = 'en-us'
        releaseNotes          = 'New release notes.'
        description           = "First paragraph.`n`nSecond paragraph."
        features              = @('One', 'Two')
        notesForCertification = 'Notes for the reviewer.'
        screenshots           = @($entries)
    }
    $contentPath = Join-Path $root 'docs\store\submission.json'
    $content | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $contentPath -Encoding utf8
    [pscustomobject]@{ Root = $root; ContentPath = $contentPath }
}

function Edit-TestContent($Repository, [scriptblock] $Change) {
    $data = Get-Content $Repository.ContentPath -Raw | ConvertFrom-Json
    & $Change $data
    $data | ConvertTo-Json -Depth 5 | Set-Content $Repository.ContentPath -Encoding utf8
}

# A package with the identity the Store expects; only its manifest matters to the script.
function New-TestPackage([string] $Path, [string] $IdentityName, [string] $Version) {
    $manifest = "<?xml version=`"1.0`" encoding=`"utf-8`"?><Package xmlns=`"http://schemas.microsoft.com/appx/manifest/foundation/windows10`"><Identity Name=`"$IdentityName`" Publisher=`"CN=Test`" Version=`"$Version`" ProcessorArchitecture=`"x64`" /></Package>"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::Open($Path, 'Create')
    try {
        $entry = $archive.CreateEntry('AppxManifest.xml')
        $writer = [System.IO.StreamWriter]::new($entry.Open())
        try { $writer.Write($manifest) } finally { $writer.Dispose() }
    }
    finally { $archive.Dispose() }
}

try {
    $repository = New-TestRepository 'repository'
    $content = Read-StoreSubmissionContent -ContentPath $repository.ContentPath -RepositoryRoot $repository.Root

    # --- the kit ----------------------------------------------------------------------------------
    $packagePath = Join-Path $workFolder 'DnsGuardian_1.0.5005.0_x64.msix'
    New-TestPackage $packagePath 'AppThrive.Ai.DNSGuardian' '1.0.5005.0'
    $kitPath = Join-Path $workFolder 'kit'
    $kit = New-StoreUpdateKit -PackagePath $packagePath -Content $content -KitPath $kitPath
    Assert-Equal '1.0.5005.0' $kit.Version.ToString() 'the version is read from the package manifest'
    Assert-Equal (Get-FileHash $packagePath -Algorithm SHA256).Hash $kit.Sha256 'the SHA-256 is the package hash'
    Assert-Equal $true (Test-Path (Join-Path $kitPath 'DnsGuardian_1.0.5005.0_x64.msix')) 'the package is in the kit'
    Assert-Equal "First paragraph.`n`nSecond paragraph." (Get-Content (Join-Path $kitPath 'listing\description.txt') -Raw) 'the description is written as it is held'
    Assert-Equal "One`nTwo" (Get-Content (Join-Path $kitPath 'listing\features.txt') -Raw).TrimEnd() 'each feature is on its own line'
    Assert-Equal 'New release notes.' (Get-Content (Join-Path $kitPath 'listing\release-notes.txt') -Raw) 'the release notes are written'
    Assert-Equal 'Notes for the reviewer.' (Get-Content (Join-Path $kitPath 'listing\notes-for-certification.txt') -Raw) 'the notes for certification are written'
    Assert-Equal 10 @(Get-ChildItem (Join-Path $kitPath 'screenshots') -Filter '*.png').Count 'ten screenshots are in the kit'
    $captionLines = @(Get-Content (Join-Path $kitPath 'screenshots\captions.txt'))
    Assert-Equal "shot03.png`tCaption 3" $captionLines[2] 'a screenshot is paired with its caption'
    $checklist = Get-Content (Join-Path $kitPath 'CHECKLIST.md') -Raw
    Assert-Equal $true ($checklist.Contains($kit.Sha256) -and $checklist.Contains('Publish now')) 'the checklist names the hash and the Publish now click'

    $otherIdentity = Join-Path $workFolder 'Other_1.0.5005.0_x64.msix'
    New-TestPackage $otherIdentity 'Someone.Else' '1.0.5005.0'
    Assert-Throws { New-StoreUpdateKit -PackagePath $otherIdentity -Content $content -KitPath (Join-Path $workFolder 'kit2') } 'Someone.Else' 'a package with another identity is refused'

    # --- the content file is checked before anything is created ---------------------------------
    Remove-Item (Join-Path $repository.Root 'docs\store\screenshots\shot07.png')
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $repository.ContentPath -RepositoryRoot $repository.Root } 'shot07.png does not exist' 'a missing screenshot is refused'

    $fewShots = New-TestRepository 'few'
    Edit-TestContent $fewShots { param($data) $data.screenshots = @($data.screenshots | Select-Object -First 9) }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $fewShots.ContentPath -RepositoryRoot $fewShots.Root } 'lists 9 screenshots' 'nine screenshots are refused'

    $smallShot = New-TestRepository 'small'
    New-BlankPng (Join-Path $smallShot.Root 'docs\store\screenshots\shot01.png') 800 600
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $smallShot.ContentPath -RepositoryRoot $smallShot.Root } '800 x 600' 'a screenshot below the Store minimum is refused'

    $narrowShot = New-TestRepository 'narrow'
    New-BlankPng (Join-Path $narrowShot.Root 'docs\store\screenshots\shot01.png') 1000 900
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $narrowShot.ContentPath -RepositoryRoot $narrowShot.Root } '1000 x 900' 'a screenshot narrower than the Store minimum is refused'

    $twinNames = New-TestRepository 'twins'
    New-Item -ItemType Directory -Path (Join-Path $twinNames.Root 'docs\store\more') | Out-Null
    Copy-Item (Join-Path $twinNames.Root 'docs\store\screenshots\shot02.png') (Join-Path $twinNames.Root 'docs\store\more\shot01.png')
    Edit-TestContent $twinNames { param($data) $data.screenshots[1].file = 'docs/store/more/shot01.png' }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $twinNames.ContentPath -RepositoryRoot $twinNames.Root } 'share the file name' 'two screenshots with one file name are refused'

    $notPng = New-TestRepository 'notpng'
    Set-Content (Join-Path $notPng.Root 'docs\store\screenshots\shot02.png') 'not a picture'
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $notPng.ContentPath -RepositoryRoot $notPng.Root } 'not a PNG' 'a file that is not a PNG is refused'

    $outside = New-TestRepository 'outside'
    Edit-TestContent $outside { param($data) $data.screenshots[0].file = '../../outside.png' }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $outside.ContentPath -RepositoryRoot $outside.Root } 'outside the repository' 'a path that leaves the repository is refused'

    $longNotes = New-TestRepository 'long'
    Edit-TestContent $longNotes { param($data) $data.releaseNotes = 'x' * 1501 }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $longNotes.ContentPath -RepositoryRoot $longNotes.Root } 'at most 1500' 'release notes over the limit are refused'

    # --- the file the listing is sent from ------------------------------------------------------
    $real = Get-Content (Join-Path $repositoryRoot 'docs\store\submission.json') -Raw -Encoding utf8 | ConvertFrom-Json
    Assert-Equal 10 @($real.screenshots).Count 'submission.json lists ten screenshots'
    Assert-Equal 0 @($real.screenshots | Where-Object { [string]::IsNullOrWhiteSpace($_.caption) }).Count 'every screenshot has a caption'
    Assert-Equal $true ($real.notesForCertification -match "(?m)^2\. Choose ") 'the test steps in the notes stay on separate lines'
}
finally {
    Remove-Item -LiteralPath $workFolder -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
if ($failures.Count -gt 0) {
    Write-Host "$($failures.Count) of $checkCount checks failed:"
    $failures | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "All $checkCount checks passed."
