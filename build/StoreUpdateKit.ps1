# Functions for build/New-StoreUpdateKit.ps1, in a file of their own so that
# build/Test-StoreUpdateKit.ps1 can load them.
#
# Nothing here reaches the network or any Microsoft service, and nothing reads a path the caller
# did not name. The kit is plain files: a person uploads them in Partner Center.

Set-StrictMode -Version Latest

# Limits Partner Center documents for a listing; checking them here fails a run in seconds
# instead of when a person pastes the text.
$script:MaximumDescriptionLength = 10000
$script:MaximumReleaseNotesLength = 1500
$script:MaximumFeatureLength = 200
$script:MaximumFeatureCount = 20
$script:RequiredScreenshotCount = 10

# --- the text, captions and screenshots to send ------------------------------------------------

function Read-StoreSubmissionContent {
    <#
    .SYNOPSIS
        Reads docs/store/submission.json and checks it, and the ten screenshot files it names,
        before anything is sent to the Store.
    .OUTPUTS
        An object with Language, Description, Features, ReleaseNotes, NotesForCertification and
        Screenshots (each with FullPath, FileName and Caption).
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $ContentPath,
        [Parameter(Mandatory)] [string] $RepositoryRoot
    )

    $content = Get-Content -LiteralPath $ContentPath -Raw -Encoding utf8 | ConvertFrom-Json

    foreach ($fieldName in 'language', 'description', 'features', 'releaseNotes', 'notesForCertification', 'screenshots') {
        if ($null -eq $content.PSObject.Properties[$fieldName]) {
            throw "$ContentPath has no field '$fieldName'."
        }
    }
    foreach ($fieldName in 'language', 'description', 'releaseNotes', 'notesForCertification') {
        if ([string]::IsNullOrWhiteSpace($content.$fieldName)) {
            throw "${ContentPath}: '$fieldName' is empty."
        }
    }
    if ($content.description.Length -gt $script:MaximumDescriptionLength) {
        throw "The description has $($content.description.Length) characters; Partner Center takes at most $script:MaximumDescriptionLength."
    }
    if ($content.releaseNotes.Length -gt $script:MaximumReleaseNotesLength) {
        throw "The release notes have $($content.releaseNotes.Length) characters; Partner Center takes at most $script:MaximumReleaseNotesLength."
    }
    $features = @($content.features)
    if ($features.Count -lt 1 -or $features.Count -gt $script:MaximumFeatureCount) {
        throw "There are $($features.Count) features; Partner Center takes 1 to $script:MaximumFeatureCount."
    }
    foreach ($feature in $features) {
        if ($feature.Length -gt $script:MaximumFeatureLength) {
            throw "A feature has $($feature.Length) characters; Partner Center takes at most $script:MaximumFeatureLength: $feature"
        }
    }

    $screenshotEntries = @($content.screenshots)
    if ($screenshotEntries.Count -ne $script:RequiredScreenshotCount) {
        throw "$ContentPath lists $($screenshotEntries.Count) screenshots; the listing has exactly $script:RequiredScreenshotCount."
    }

    $repositoryRootFull = [System.IO.Path]::GetFullPath($RepositoryRoot)
    $screenshots = foreach ($entry in $screenshotEntries) {
        if ([string]::IsNullOrWhiteSpace($entry.caption)) {
            throw "The screenshot $($entry.file) has no caption."
        }
        $fullPath = [System.IO.Path]::GetFullPath((Join-Path $repositoryRootFull $entry.file))
        # A path that leaves the repository would let a changed submission.json upload any
        # file the runner can read.
        if (-not $fullPath.StartsWith($repositoryRootFull + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "The screenshot path $($entry.file) is outside the repository."
        }
        if (-not (Test-Path -LiteralPath $fullPath -PathType Leaf)) {
            throw "The screenshot $($entry.file) does not exist."
        }
        Assert-StoreScreenshotFile -Path $fullPath
        [pscustomobject]@{
            FullPath = $fullPath
            FileName = [System.IO.Path]::GetFileName($fullPath)
            Caption  = [string]$entry.caption
        }
    }
    $duplicateNames = @($screenshots | Group-Object { $_.FileName.ToLowerInvariant() } | Where-Object Count -gt 1)
    if ($duplicateNames.Count -gt 0) {
        throw "Two screenshots share the file name $($duplicateNames[0].Name); the kit keeps the screenshots in one flat folder."
    }

    [pscustomobject]@{
        Language              = [string]$content.language
        Description           = [string]$content.description
        Features              = [string[]]$features
        ReleaseNotes          = [string]$content.releaseNotes
        NotesForCertification = [string]$content.notesForCertification
        Screenshots           = @($screenshots)
    }
}

function Assert-StoreScreenshotFile {
    <# A Store screenshot is a PNG of 1366 x 768 to 3840 x 2160 pixels and under 50 MB. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Path)

    $file = Get-Item -LiteralPath $Path
    if ($file.Length -ge 50MB) { throw "The screenshot $($file.Name) is 50 MB or more." }
    $header = [byte[]]::new(24)
    $stream = [System.IO.File]::OpenRead($Path)
    try { $bytesRead = $stream.Read($header, 0, 24) } finally { $stream.Dispose() }
    $pngSignature = [byte[]](0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    if ($bytesRead -lt 24 -or (Compare-Object $pngSignature $header[0..7] -SyncWindow 0)) {
        throw "The screenshot $($file.Name) is not a PNG file."
    }
    # The IHDR chunk holds the width and the height as 32-bit big-endian numbers.
    $width = ([int]$header[16] -shl 24) + ([int]$header[17] -shl 16) + ([int]$header[18] -shl 8) + [int]$header[19]
    $height = ([int]$header[20] -shl 24) + ([int]$header[21] -shl 16) + ([int]$header[22] -shl 8) + [int]$header[23]
    if ($width -lt 1366 -or $height -lt 768 -or $width -gt 3840 -or $height -gt 2160) {
        throw "The screenshot $($file.Name) is $width x $height; the Store takes 1366 x 768 to 3840 x 2160."
    }
}

# --- the package -------------------------------------------------------------------------------

function Read-StorePackageIdentity {
    <# Reads the identity and version the package itself declares, not the ones its name claims. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $PackagePath)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($PackagePath)
    try {
        $manifestEntry = $archive.GetEntry('AppxManifest.xml')
        if ($null -eq $manifestEntry) { throw "$PackagePath has no AppxManifest.xml." }
        $reader = [System.IO.StreamReader]::new($manifestEntry.Open())
        try { $manifest = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $archive.Dispose() }

    $identity = $manifest.Package.Identity
    [pscustomobject]@{
        Name         = [string]$identity.Name
        Publisher    = [string]$identity.Publisher
        Version      = [version]$identity.Version
        Architecture = [string]$identity.ProcessorArchitecture
    }
}

# --- the kit -----------------------------------------------------------------------------------

function New-StoreUpdateKit {
    <#
    .SYNOPSIS
        Writes the folder a person needs to update the Store listing in Partner Center: the
        package, the listing text as one file per field, the ten screenshots with their
        captions, and a checklist of the clicks.
    .OUTPUTS
        An object with Version, Sha256 and KitPath.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $PackagePath,
        [Parameter(Mandatory)] $Content,
        [Parameter(Mandatory)] [string] $KitPath,
        [string] $ExpectedIdentityName = 'AppThrive.Ai.DNSGuardian'
    )

    $identity = Read-StorePackageIdentity -PackagePath $PackagePath
    # Partner Center refuses a package whose identity is not the one reserved for the app; a run
    # that fails here saves the person the upload.
    if ($identity.Name -ne $ExpectedIdentityName) {
        throw "The package identity is '$($identity.Name)'; the Store app is '$ExpectedIdentityName'."
    }
    $packageFileName = Split-Path $PackagePath -Leaf
    $sha256 = (Get-FileHash -LiteralPath $PackagePath -Algorithm SHA256).Hash

    if (Test-Path -LiteralPath $KitPath) { Remove-Item -LiteralPath $KitPath -Recurse -Force }
    $listingFolder = Join-Path $KitPath 'listing'
    $screenshotFolder = Join-Path $KitPath 'screenshots'
    New-Item -ItemType Directory -Path $listingFolder, $screenshotFolder | Out-Null

    Copy-Item -LiteralPath $PackagePath -Destination (Join-Path $KitPath $packageFileName)
    # Fields are pasted from these files, so they are written exactly as submission.json holds them.
    $utf8WithoutMarker = [System.Text.UTF8Encoding]::new($false)
    $textFiles = [ordered]@{
        'description.txt'            = $Content.Description
        'features.txt'               = ($Content.Features -join "`n")
        'release-notes.txt'          = $Content.ReleaseNotes
        'notes-for-certification.txt' = $Content.NotesForCertification
    }
    foreach ($name in $textFiles.Keys) {
        [System.IO.File]::WriteAllText((Join-Path $listingFolder $name), $textFiles[$name], $utf8WithoutMarker)
    }

    $captionLines = foreach ($screenshot in $Content.Screenshots) {
        Copy-Item -LiteralPath $screenshot.FullPath -Destination (Join-Path $screenshotFolder $screenshot.FileName)
        "$($screenshot.FileName)`t$($screenshot.Caption)"
    }
    [System.IO.File]::WriteAllText((Join-Path $screenshotFolder 'captions.txt'), ($captionLines -join "`n"), $utf8WithoutMarker)

    $checklist = @"
# Update DNS Guardian in the Microsoft Store: $($identity.Version)

Package: $packageFileName
SHA-256: $sha256
Language of the listing: $($Content.Language)

Do these in order in Partner Center (https://partner.microsoft.com/dashboard), signed in as a
person who may publish for the account. Labels are as Partner Center shows them; if one differs,
read the page and pick the field with the same meaning. Do not change any field not named here.

1. Open Apps and games, then DNS Guardian (Store ID 9PCCX9SJX4HS). Product overview shows the last
   published submission. If a draft update already exists, stop and tell the owner; do not delete it.
2. Choose Update next to the app's last submission. This starts a new submission that copies
   the last one.
3. Packages. Remove the existing package (its version is lower than $($identity.Version)). Upload
   $packageFileName from this kit. Wait until Partner Center finishes validating it. Confirm that
   exactly one package is listed, that it shows version $($identity.Version) and architecture x64,
   and that no validation error is shown.
4. Store listings. Open the listing for $($Content.Language). Set:
   - Description: the whole text of listing/description.txt, replacing the old text.
   - What's new in this version (release notes): the whole text of listing/release-notes.txt.
   - Product features: remove the existing features, then add one feature per line of
     listing/features.txt, in that order.
   - Screenshots: remove every existing screenshot, then upload the ten files in screenshots/
     in file-name order. Give each the caption on its line of screenshots/captions.txt (file
     name, a tab, the caption). Confirm that ten screenshots are listed, in that order, each
     with its caption.
   Leave the title, short title, keywords, logos, trailers and every other field as they are.
   The short description is not in this kit: if docs/store/listing.md at this release's tag
   gives a different one, enter it under Supplemental fields.
5. Submission options. Under Publishing hold options, choose "Don't publish this submission
   until I select Publish now" (the hold; if the page words it differently, choose the option
   that waits for the owner's Publish now and tell the owner). Check that the full-trust answer
   is still present and unchanged. Leave every other option as it is. The notes for
   certification are kept for the app, not for one submission: open Additional Testing
   Information (under Supplemental info; Submission options links to it), replace its
   Description with the whole text of listing/notes-for-certification.txt, and save it.
6. Before the last step, check: one package at $($identity.Version), ten screenshots with captions,
   the description, release notes, features and notes match the kit, and Partner Center shows no
   error on any section.
7. Submit to the Store is the owner's click: show the owner the page and wait for their yes.
   After certification passes (up to three business days), the owner chooses Publish now. Only
   then does the Store install the update on PCs.

Nothing in this kit has been sent to Microsoft.
"@
    [System.IO.File]::WriteAllText((Join-Path $KitPath 'CHECKLIST.md'), $checklist, $utf8WithoutMarker)

    [pscustomobject]@{ Version = $identity.Version; Sha256 = $sha256; KitPath = $KitPath }
}

function Write-StoreKitSummary {
    <# Appends the version and hash to the run's summary page when run under GitHub Actions. #>
    [CmdletBinding()]
    param([Parameter(Mandatory)] $Kit)

    $lines = @(
        "### Store update kit for $($Kit.Version)",
        '',
        "- SHA-256 of the package: ``$($Kit.Sha256)``",
        '- Download the artifact `store-update-kit` from this run and follow its CHECKLIST.md.',
        '- Nothing was sent to Microsoft.'
    )
    $lines | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) { $lines | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }
}
