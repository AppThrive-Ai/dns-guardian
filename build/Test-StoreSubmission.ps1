<#
.SYNOPSIS
    Tests build/StoreSubmission.ps1 and build/Submit-StoreUpdate.ps1 without reaching the Store.

.DESCRIPTION
    The request bodies are built from Microsoft's documented example response for "Create an
    app submission" (build/test-store-submission/documented-create-response.json, copied from
    the documentation). The run of the whole update uses stand-ins for the two functions that
    touch the network, so it checks the order of the calls, that a pending submission is
    refused, and that a failed or dry run deletes its draft. Exits 1 if any check fails.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'StoreSubmission.ps1')
Add-Type -AssemblyName System.Drawing

$workFolder = Join-Path ([System.IO.Path]::GetTempPath()) "store-submission-tests-$([guid]::NewGuid().ToString('N'))"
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
    $documentedResponse = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'test-store-submission\documented-create-response.json') -Raw -Encoding utf8
    $repository = New-TestRepository 'repository'
    $content = Read-StoreSubmissionContent -ContentPath $repository.ContentPath -RepositoryRoot $repository.Root

    # --- the update body, from Microsoft's documented example ----------------------------------
    $updateJson = New-StoreSubmissionUpdate -CreatedSubmissionJson $documentedResponse -Content $content `
        -PackageFileName 'DnsGuardian_1.0.5005.0_x64.msix' -PackageVersion ([version]'1.0.5005.0')
    $update = $updateJson | ConvertFrom-Json -DateKind String
    $listing = $update.listings.'en-us'.baseListing

    $packages = @($update.applicationPackages)
    Assert-Equal 2 $packages.Count 'the old and the new package are listed'
    Assert-Equal 'PendingDelete' $packages[0].fileStatus 'the old package is deleted'
    Assert-Equal '1152921504620138797' $packages[0].id 'the old package keeps the id the Store gave it'
    Assert-Equal 'DnsGuardian_1.0.5005.0_x64.msix' $packages[1].fileName 'the new package is named'
    Assert-Equal 'PendingUpload' $packages[1].fileStatus 'the new package is pending upload'
    Assert-Equal 'None' $packages[1].minimumDirectXVersion 'the new package states minimumDirectXVersion, which the call requires'
    Assert-Equal 'None' $packages[1].minimumSystemRam 'the new package states minimumSystemRam, which the call requires'

    $images = @($listing.images)
    Assert-Equal 11 $images.Count 'the old screenshot and ten new ones are listed'
    Assert-Equal 'PendingDelete' $images[0].fileStatus 'the old screenshot is deleted'
    Assert-Equal 10 @($images | Where-Object { $_.fileStatus -eq 'PendingUpload' -and $_.imageType -eq 'Screenshot' }).Count 'ten screenshots are uploaded'
    Assert-Equal 'Caption 3' $images[3].description 'a screenshot carries its caption'
    Assert-Equal 'shot03.png' $images[3].fileName 'a screenshot is named by its file'

    Assert-Equal "First paragraph.`n`nSecond paragraph." $listing.description 'the description is set'
    Assert-Equal 'Two' (@($listing.features)[1]) 'the features are set'
    Assert-Equal 'New release notes.' $listing.releaseNotes 'the release notes are set'
    Assert-Equal 'Notes for the reviewer.' $update.notesForCertification 'the notes for certification are set'
    Assert-Equal 'Manual' $update.targetPublishMode 'publishing waits for a person by default'

    $original = $documentedResponse | ConvertFrom-Json -DateKind String
    Assert-Equal $original.targetPublishDate $update.targetPublishDate 'the publish date text is untouched'
    Assert-Equal ($original.pricing | ConvertTo-Json -Depth 8) ($update.pricing | ConvertTo-Json -Depth 8) 'pricing is untouched'
    Assert-Equal ($original.allowTargetFutureDeviceFamilies | ConvertTo-Json) ($update.allowTargetFutureDeviceFamilies | ConvertTo-Json) 'device families are untouched'
    Assert-Equal ($original.listings.'en-us'.platformOverrides | ConvertTo-Json -Depth 8) ($update.listings.'en-us'.platformOverrides | ConvertTo-Json -Depth 8) 'platform overrides are untouched'
    Assert-Equal ($original.packageDeliveryOptions | ConvertTo-Json -Depth 8) ($update.packageDeliveryOptions | ConvertTo-Json -Depth 8) 'package delivery options are untouched'
    Assert-Equal @($original.listings.'en-us'.baseListing.keywords)[0] @($listing.keywords)[0] 'keywords are untouched'

    $immediateJson = New-StoreSubmissionUpdate -CreatedSubmissionJson $documentedResponse -Content $content `
        -PackageFileName 'p.msix' -PackageVersion ([version]'1.0.5005.0') -PublishMode Immediate
    Assert-Equal 'Immediate' (($immediateJson | ConvertFrom-Json).targetPublishMode) 'Immediate is possible when asked for'

    Assert-Throws { New-StoreSubmissionUpdate -CreatedSubmissionJson $documentedResponse -Content $content -PackageFileName 'p.msix' -PackageVersion ([version]'1.0.0.0') } 'not higher' 'a package version that is not higher is refused'
    $otherLanguage = [pscustomobject]@{ Language = 'de-de' }
    Assert-Throws { New-StoreSubmissionUpdate -CreatedSubmissionJson $documentedResponse -Content $otherLanguage -PackageFileName 'p.msix' -PackageVersion ([version]'1.0.5005.0') } 'no listing' 'a missing listing language is refused'

    # --- the upload archive ----------------------------------------------------------------------
    $packagePath = Join-Path $workFolder 'DnsGuardian_1.0.5005.0_x64.msix'
    New-TestPackage $packagePath 'AppThrive.Ai.DNSGuardian' '1.0.5005.0'
    $archivePath = Join-Path $workFolder 'upload.zip'
    New-StoreUploadArchive -PackagePath $packagePath -Content $content -ArchivePath $archivePath
    $archive = [System.IO.Compression.ZipFile]::OpenRead($archivePath)
    try { $entryNames = @($archive.Entries.FullName | Sort-Object) } finally { $archive.Dispose() }
    Assert-Equal 11 $entryNames.Count 'the archive holds the package and ten screenshots'
    Assert-Equal 'DnsGuardian_1.0.5005.0_x64.msix' $entryNames[0] 'the package is in the archive under the name the update gives it'
    Assert-Equal ((1..10 | ForEach-Object { 'shot{0:00}.png' -f $_ }) -join '|') (($entryNames | Select-Object -Skip 1) -join '|') 'the screenshots are in the archive under the names the update gives them'

    $identity = Read-StorePackageIdentity -PackagePath $packagePath
    Assert-Equal 'AppThrive.Ai.DNSGuardian' $identity.Name 'the identity is read from the manifest'
    Assert-Equal '1.0.5005.0' $identity.Version.ToString() 'the version is read from the manifest'

    # --- the content file is checked before anything is created ---------------------------------
    Remove-Item (Join-Path $repository.Root 'docs\store\screenshots\shot07.png')
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $repository.ContentPath -RepositoryRoot $repository.Root } 'shot07.png does not exist' 'a missing screenshot is refused'

    $fewShots = New-TestRepository 'few'
    Edit-TestContent $fewShots { param($data) $data.screenshots = @($data.screenshots | Select-Object -First 9) }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $fewShots.ContentPath -RepositoryRoot $fewShots.Root } 'lists 9 screenshots' 'nine screenshots are refused'

    $smallShot = New-TestRepository 'small'
    New-BlankPng (Join-Path $smallShot.Root 'docs\store\screenshots\shot01.png') 800 600
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $smallShot.ContentPath -RepositoryRoot $smallShot.Root } '800 x 600' 'a screenshot below the Store minimum is refused'

    $notPng = New-TestRepository 'notpng'
    Set-Content (Join-Path $notPng.Root 'docs\store\screenshots\shot02.png') 'not a picture'
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $notPng.ContentPath -RepositoryRoot $notPng.Root } 'not a PNG' 'a file that is not a PNG is refused'

    $outside = New-TestRepository 'outside'
    Edit-TestContent $outside { param($data) $data.screenshots[0].file = '../../outside.png' }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $outside.ContentPath -RepositoryRoot $outside.Root } 'outside the repository' 'a path that leaves the repository is refused'

    $longNotes = New-TestRepository 'long'
    Edit-TestContent $longNotes { param($data) $data.releaseNotes = 'x' * 1501 }
    Assert-Throws { Read-StoreSubmissionContent -ContentPath $longNotes.ContentPath -RepositoryRoot $longNotes.Root } 'at most 1500' 'release notes over the limit are refused'

    # --- the token request -----------------------------------------------------------------------
    $assertionBody = New-EntraTokenRequestBody -ClientId 'client-id' -ClientAssertion 'github-oidc-token'
    Assert-Equal 'client_credentials' $assertionBody.grant_type 'the token request is a client-credentials request'
    Assert-Equal 'https://manage.devcenter.microsoft.com' $assertionBody.resource 'the token is asked for the Store submission API'
    Assert-Equal 'urn:ietf:params:oauth:client-assertion-type:jwt-bearer' $assertionBody.client_assertion_type 'the federated token is a JWT assertion'
    Assert-Equal 'github-oidc-token' $assertionBody.client_assertion 'the federated token is sent as the assertion'
    Assert-Equal $false $assertionBody.Contains('client_secret') 'a federated request holds no client secret'
    $secretBody = New-EntraTokenRequestBody -ClientId 'client-id' -ClientSecret 'the-secret'
    Assert-Equal 'the-secret' $secretBody.client_secret 'the fallback sends the client secret'
    Assert-Equal $false $secretBody.Contains('client_assertion') 'the fallback holds no assertion'
    Assert-Throws { New-EntraTokenRequestBody -ClientId 'client-id' } 'Neither' 'a request with no credential is refused'

    # --- the status ------------------------------------------------------------------------------
    Assert-Equal 'Waiting' (Get-StoreStatusOutcome ([pscustomobject]@{ status = 'PreProcessing' })) 'preprocessing is waited for'
    Assert-Equal 'Started' (Get-StoreStatusOutcome ([pscustomobject]@{ status = 'Certification' })) 'certification is the start'
    Assert-Equal 'Failed' (Get-StoreStatusOutcome ([pscustomobject]@{ status = 'CommitFailed' })) 'a failed commit is a failure'

    # --- the whole update against a stand-in for the Store ---------------------------------------
    # Defined after the library is loaded, so these replace its two network functions.
    $script:calls = [System.Collections.Generic.List[string]]::new()
    $script:pendingId = $null
    $script:statuses = [System.Collections.Generic.Queue[string]]::new()
    $script:uploadFails = $false
    function Invoke-StoreApi {
        param([string] $Method, [string] $Path, [string] $BodyJson, [switch] $Raw)
        $script:calls.Add("$Method $Path")
        switch -Regex ("$Method $Path") {
            '^GET /applications/9PCCX9SJX4HS$' {
                if ($script:pendingId) { return [pscustomobject]@{ pendingApplicationSubmission = [pscustomobject]@{ id = $script:pendingId } } }
                return [pscustomobject]@{ id = '9PCCX9SJX4HS' }
            }
            '^POST /applications/9PCCX9SJX4HS/submissions$' { return $documentedResponse }
            '^GET .*/status$' { return [pscustomobject]@{ status = $script:statuses.Dequeue(); statusDetails = [pscustomobject]@{ errors = @() } } }
            default { return $null }
        }
    }
    function Send-StoreUploadArchive {
        param([string] $UploadUrl, [string] $ArchivePath)
        $script:calls.Add('UPLOAD')
        if ($script:uploadFails) { throw 'upload failed' }
        if (-not (Test-Path $ArchivePath)) { throw 'no archive' }
    }

    $fullRepository = New-TestRepository 'full'
    $run = {
        param($dryRun)
        Invoke-StoreUpdate -PackagePath $packagePath -ApplicationId '9PCCX9SJX4HS' -ContentPath $fullRepository.ContentPath `
            -RepositoryRoot $fullRepository.Root -DryRun:$dryRun -PollIntervalSeconds 0 6>$null
    }
    $submissionPath = '/applications/9PCCX9SJX4HS/submissions/1152921504621243540'

    $script:calls.Clear(); $script:statuses.Enqueue('PreProcessing'); $script:statuses.Enqueue('Certification')
    & $run $false
    Assert-Equal ("GET /applications/9PCCX9SJX4HS|POST /applications/9PCCX9SJX4HS/submissions|PUT $submissionPath|UPLOAD|POST $submissionPath/commit|GET $submissionPath/status|GET $submissionPath/status") ($script:calls -join '|') 'a real run reads, creates, updates, uploads, commits and polls, in that order'

    $script:calls.Clear()
    & $run $true
    Assert-Equal ("GET /applications/9PCCX9SJX4HS|POST /applications/9PCCX9SJX4HS/submissions|PUT $submissionPath|UPLOAD|DELETE $submissionPath") ($script:calls -join '|') 'a dry run does everything but commit, then deletes the draft'

    $script:calls.Clear(); $script:pendingId = '777'
    Assert-Throws { & $run $false } 'already pending' 'a pending submission is refused'
    Assert-Equal 'GET /applications/9PCCX9SJX4HS' ($script:calls -join '|') 'a refused run creates nothing'
    $script:pendingId = $null

    $script:calls.Clear(); $script:uploadFails = $true
    Assert-Throws { & $run $false } 'upload failed' 'a failed upload fails the run'
    Assert-Equal $true ($script:calls -contains "DELETE $submissionPath") 'a failed upload deletes the draft'
    Assert-Equal $false ($script:calls -contains "POST $submissionPath/commit") 'a failed upload is not committed'
    $script:uploadFails = $false

    $script:calls.Clear(); $script:statuses.Clear(); $script:statuses.Enqueue('CommitFailed')
    Assert-Throws { & $run $false } 'CommitFailed' 'a commit the Store rejects fails the run'
    Assert-Equal $false ($script:calls -contains "DELETE $submissionPath") 'a committed submission is never deleted by the run'

    # --- the documents say what the file sends ---------------------------------------------------
    $normalize = { param([string] $text) (($text -split '\r?\n\s*\r?\n') | ForEach-Object { ($_ -replace '\s+', ' ').Trim() }) -join "`n`n" }
    $real = Get-Content (Join-Path $repositoryRoot 'docs\store\submission.json') -Raw -Encoding utf8 | ConvertFrom-Json
    $listingText = Get-Content (Join-Path $repositoryRoot 'docs\store\listing.md') -Raw -Encoding utf8
    $descriptionBlock = (($listingText -split '## Description')[1] -split '## Product features')[0]
    $descriptionText = ($descriptionBlock -split '\r?\n' | Where-Object { $_ -like '>*' } | ForEach-Object { $_ -replace '^>\s?', '' }) -join "`n"
    Assert-Equal (& $normalize $descriptionText) (& $normalize $real.description) 'submission.json carries the description of listing.md'
    $featureBlock = (($listingText -split '## Product features')[1] -split '## Screenshots')[0]
    $featureLines = @($featureBlock -split '\r?\n' | Where-Object { $_ -match '^\d+\.\s' } | ForEach-Object { $_ -replace '^\d+\.\s*', '' })
    Assert-Equal ($featureLines -join '|') (@($real.features) -join '|') 'submission.json carries the features of listing.md'
    $captionBlock = (($listingText -split '## Screenshots and captions')[1] -split '## Search terms')[0]
    $captionLines = @($captionBlock -split '\r?\n' | Where-Object { $_ -like '|*' } | Select-Object -Skip 2 | ForEach-Object { ($_.Trim('|') -split '\|')[1].Trim() })
    Assert-Equal ($captionLines -join '|') (@($real.screenshots | ForEach-Object { $_.caption }) -join '|') 'submission.json carries the captions of listing.md, in order'
    $notesText = Get-Content (Join-Path $repositoryRoot 'docs\store\certification-notes.md') -Raw -Encoding utf8
    $notesBlock = (($notesText -split "## Notes for certification\r?\n\r?\n---\r?\n")[1] -split "\r?\n---\r?\n")[0]
    Assert-Equal (& $normalize $notesBlock) (& $normalize $real.notesForCertification) 'submission.json carries the notes of certification-notes.md'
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
