# Functions for build/Submit-StoreUpdate.ps1, in a file of their own so that
# build/Test-StoreSubmission.ps1 can load them without calling the Store.
#
# Only two services are reached: Microsoft Entra, to exchange a credential for an access token,
# and the Microsoft Store submission API (https://learn.microsoft.com/windows/uwp/monetize/
# create-and-manage-submissions-using-windows-store-services) with the file-upload address that
# API hands out. Nothing here runs a program or reads a path the caller did not name.
#
# No function takes a secret as a parameter that could end up on a command line. The Entra
# credential is read from the job's environment; the access token travels only in an
# Authorization header inside this process.

Set-StrictMode -Version Latest

$script:StoreApiRoot = 'https://manage.devcenter.microsoft.com/v1.0/my'
$script:StoreApiResource = 'https://manage.devcenter.microsoft.com'
# GitHub's token is accepted by Entra only for this audience (Microsoft's fixed value for
# federated credentials).
$script:EntraFederationAudience = 'api://AzureADTokenExchange'

# The upload address Microsoft documents carries sv=2014-02-14, where one Put Blob takes at most
# 64 MiB, and the Store package is about 112 MiB. From this service version one Put Blob takes
# up to 5,000 MiB.
$script:BlobServiceVersion = '2019-12-12'

# Limits Partner Center documents for a listing; checking them here fails a run in seconds
# instead of after the upload.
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
        throw "Two screenshots share the file name $($duplicateNames[0].Name); the upload archive keeps names flat."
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

# --- Microsoft's documented request bodies -----------------------------------------------------

function New-StoreSubmissionUpdate {
    <#
    .SYNOPSIS
        Turns the submission the Store created (a copy of the last published one) into the
        update to send back: the new package replaces the old ones, the ten screenshots replace
        the old screenshots, and the text, notes and publish mode are set. Every other field is
        returned as the Store sent it, as the update call requires.
    .OUTPUTS
        The request body as JSON text.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $CreatedSubmissionJson,
        [Parameter(Mandatory)] $Content,
        [Parameter(Mandatory)] [string] $PackageFileName,
        [Parameter(Mandatory)] [version] $PackageVersion
    )

    # Dates stay text: a round trip through DateTime would rewrite them.
    $submission = $CreatedSubmissionJson | ConvertFrom-Json -DateKind String

    $listingProperty = $submission.listings.PSObject.Properties[$Content.Language]
    if ($null -eq $listingProperty) {
        throw "The submission has no listing in language '$($Content.Language)'."
    }
    $otherLanguages = @($submission.listings.PSObject.Properties.Name | Where-Object { $_ -ne $Content.Language })
    if ($otherLanguages.Count -gt 0) {
        Write-Warning "The listing also exists in $($otherLanguages -join ', '); only '$($Content.Language)' is updated."
    }
    $baseListing = $listingProperty.Value.baseListing

    # An update must name a package version higher than every one the Store already holds.
    foreach ($existingPackage in @($submission.applicationPackages)) {
        if ($existingPackage.fileStatus -ne 'PendingDelete' -and $existingPackage.version) {
            if ([version]$existingPackage.version -ge $PackageVersion) {
                throw "The package version $PackageVersion is not higher than the version $($existingPackage.version) already in the Store."
            }
        }
    }

    foreach ($existingPackage in @($submission.applicationPackages)) {
        $existingPackage.fileStatus = 'PendingDelete'
    }
    $newPackage = [ordered]@{
        fileName              = $PackageFileName
        fileStatus            = 'PendingUpload'
        id                    = ''
        minimumDirectXVersion = 'None'
        minimumSystemRam      = 'None'
    }
    $submission.applicationPackages = @(@($submission.applicationPackages) + [pscustomobject]$newPackage)

    # Only screenshots are replaced; logos and other images the listing holds are kept.
    $keptImages = foreach ($existingImage in @($baseListing.images)) {
        if ($existingImage.imageType -eq 'Screenshot') { $existingImage.fileStatus = 'PendingDelete' }
        $existingImage
    }
    $newImages = foreach ($screenshot in $Content.Screenshots) {
        [pscustomobject][ordered]@{
            fileName    = $screenshot.FileName
            fileStatus  = 'PendingUpload'
            id          = ''
            description = $screenshot.Caption
            imageType   = 'Screenshot'
        }
    }
    $baseListing.images = @(@($keptImages) + @($newImages))

    $baseListing.description = $Content.Description
    $baseListing.features = @($Content.Features)
    $baseListing.releaseNotes = $Content.ReleaseNotes

    $submission.notesForCertification = $Content.NotesForCertification
    # Manual: after certification the submission waits for a person to press Publish now.
    $submission.targetPublishMode = 'Manual'

    $submission | ConvertTo-Json -Depth 32
}

function New-StoreUploadArchive {
    <# Writes the ZIP the Store's upload address takes: the package and the screenshots, flat. #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $PackagePath,
        [Parameter(Mandatory)] $Content,
        [Parameter(Mandatory)] [string] $ArchivePath
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $ArchivePath) { Remove-Item -LiteralPath $ArchivePath }
    $archive = [System.IO.Compression.ZipFile]::Open($ArchivePath, 'Create')
    try {
        $files = @([pscustomobject]@{ FullPath = $PackagePath; FileName = (Split-Path $PackagePath -Leaf) }) + @($Content.Screenshots)
        foreach ($file in $files) {
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullPath, $file.FileName, [System.IO.Compression.CompressionLevel]::Fastest)
        }
    }
    finally { $archive.Dispose() }
}

# --- Entra: a token from GitHub's OIDC token or, as a fallback, a client secret ---------------

function New-EntraTokenRequestBody {
    <#
    .SYNOPSIS
        The form fields of the documented client-credentials request
        (POST https://login.microsoftonline.com/<tenant>/oauth2/token). With ClientAssertion the
        credential is a signed token (a federated credential); with ClientSecret it is a secret.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $ClientId,
        [string] $ClientAssertion,
        [string] $ClientSecret
    )

    $body = [ordered]@{
        grant_type = 'client_credentials'
        client_id  = $ClientId
        resource   = $script:StoreApiResource
    }
    if ($ClientAssertion) {
        $body['client_assertion_type'] = 'urn:ietf:params:oauth:client-assertion-type:jwt-bearer'
        $body['client_assertion'] = $ClientAssertion
    }
    elseif ($ClientSecret) {
        $body['client_secret'] = $ClientSecret
    }
    else {
        throw 'Neither a federated token nor a client secret was given.'
    }
    $body
}

function Get-StoreAccessToken {
    <#
    .SYNOPSIS
        Gets the access token for the Store submission API. Uses GitHub's OIDC token through
        the app registration's federated credential; only when STORE_CLIENT_SECRET is set (the
        fallback for an API that refuses the OIDC token) uses that secret instead.
    .OUTPUTS
        The access token. It is never written to a file or a command line here.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $TenantId,
        [Parameter(Mandatory)] [string] $ClientId
    )

    if ($env:STORE_CLIENT_SECRET) {
        $body = New-EntraTokenRequestBody -ClientId $ClientId -ClientSecret $env:STORE_CLIENT_SECRET
    }
    else {
        if (-not $env:ACTIONS_ID_TOKEN_REQUEST_URL -or -not $env:ACTIONS_ID_TOKEN_REQUEST_TOKEN) {
            throw 'GitHub issues no OIDC token to this job: the job needs "id-token: write".'
        }
        $audience = [uri]::EscapeDataString($script:EntraFederationAudience)
        $githubReply = Invoke-RestMethod -Method Get -Uri "$($env:ACTIONS_ID_TOKEN_REQUEST_URL)&audience=$audience" `
            -Headers @{ Authorization = "Bearer $($env:ACTIONS_ID_TOKEN_REQUEST_TOKEN)" }
        $body = New-EntraTokenRequestBody -ClientId $ClientId -ClientAssertion $githubReply.value
    }

    try {
        $reply = Invoke-RestMethod -Method Post -Uri "https://login.microsoftonline.com/$TenantId/oauth2/token" `
            -ContentType 'application/x-www-form-urlencoded' -Body $body
    }
    catch {
        throw "Microsoft Entra refused the token request: $(Get-StoreErrorText $_)"
    }
    if (-not $reply.access_token) { throw 'Microsoft Entra answered without an access token.' }
    $reply.access_token
}

# --- calls to the Store submission API ---------------------------------------------------------

function Get-StoreErrorText {
    <# The status and the body of a failed call. The body is the service's own error text; a request header is never included. #>
    param($ErrorRecord)
    $text = $ErrorRecord.Exception.Message
    if ($ErrorRecord.ErrorDetails -and $ErrorRecord.ErrorDetails.Message) {
        $text += ' ' + $ErrorRecord.ErrorDetails.Message
    }
    $text
}

function Invoke-StoreApi {
    <# One documented call. The token comes from STORE_ACCESS_TOKEN, set by the job's step before this script runs. #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [ValidateSet('GET', 'POST', 'PUT', 'DELETE')] [string] $Method,
        [Parameter(Mandatory)] [string] $Path,
        [string] $BodyJson,
        # Returns the answer's text, for the one body that is sent back with its dates untouched.
        [switch] $Raw
    )

    if (-not $env:STORE_ACCESS_TOKEN) { throw 'STORE_ACCESS_TOKEN is not set.' }
    $arguments = @{
        Method  = $Method
        Uri     = "$script:StoreApiRoot$Path"
        Headers = @{ Authorization = "Bearer $($env:STORE_ACCESS_TOKEN)" }
    }
    if ($BodyJson) {
        $arguments['ContentType'] = 'application/json; charset=utf-8'
        $arguments['Body'] = [System.Text.Encoding]::UTF8.GetBytes($BodyJson)
    }
    try {
        $reply = Invoke-WebRequest @arguments
    }
    catch {
        throw "The Store refused $Method ${Path}: $(Get-StoreErrorText $_)"
    }
    if ($Raw) { return [string]$reply.Content }
    if ([string]::IsNullOrWhiteSpace($reply.Content)) { return $null }
    $reply.Content | ConvertFrom-Json
}

function Send-StoreUploadArchive {
    <# Uploads the ZIP to the shared access address the create call returned. That address is a credential; it is not printed. #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $UploadUrl,
        [Parameter(Mandatory)] [string] $ArchivePath
    )

    try {
        Invoke-WebRequest -Method Put -Uri $UploadUrl -InFile $ArchivePath `
            -Headers @{ 'x-ms-blob-type' = 'BlockBlob'; 'x-ms-version' = $script:BlobServiceVersion } -ContentType 'application/zip' | Out-Null
    }
    catch {
        throw "The upload to the Store's file address failed: $(Get-StoreErrorText $_)"
    }
}

function Get-StoreStatusOutcome {
    <#
    .SYNOPSIS
        Reads a status answer: 'Started' once certification has begun (or passed it), 'Failed'
        when the Store stopped the submission, 'Waiting' otherwise.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)] $StatusAnswer)

    switch ($StatusAnswer.status) {
        { $_ -in 'Certification', 'PendingPublication', 'Publishing', 'Published', 'Release' } { 'Started'; break }
        { $_ -in 'CommitFailed', 'PreProcessingFailed', 'CertificationFailed', 'PublishFailed', 'ReleaseFailed', 'Canceled' } { 'Failed'; break }
        default { 'Waiting' }
    }
}

function Format-StoreStatusErrors {
    param($StatusAnswer)
    $details = @($StatusAnswer.statusDetails.errors | ForEach-Object { "$($_.code): $($_.details)" })
    if ($details.Count -eq 0) { 'The Store gave no details.' } else { $details -join '; ' }
}

function Write-StoreRunSummary {
    param([string[]] $Lines)
    $Lines | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) {
        Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value ($Lines -join "`n") -Encoding utf8
    }
}

function Invoke-StoreUpdate {
    <#
    .SYNOPSIS
        The whole update, as Submit-StoreUpdate.ps1 describes it. A function so that
        build/Test-StoreSubmission.ps1 can run it against a stand-in for the Store.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $PackagePath,
        [Parameter(Mandatory)] [string] $ApplicationId,
        [Parameter(Mandatory)] [string] $ContentPath,
        [Parameter(Mandatory)] [string] $RepositoryRoot,
        [switch] $DryRun,
        [int] $DryRunHoldMinutes = 15,
        [int] $PollMinutes = 40,
        [int] $PollIntervalSeconds = 30
    )

    $expectedPackageName = 'AppThrive.Ai.DNSGuardian'
    $repositoryRoot = $RepositoryRoot

    # --- what is sent, checked before anything is created ------------------------------------------
    $content = Read-StoreSubmissionContent -ContentPath $ContentPath -RepositoryRoot $repositoryRoot
    $packageFile = Get-Item -LiteralPath $PackagePath
    $packageIdentity = Read-StorePackageIdentity -PackagePath $packageFile.FullName
    if ($packageIdentity.Name -ne $expectedPackageName) {
        throw "The package's identity is $($packageIdentity.Name); the Store listing is $expectedPackageName."
    }
    $packageSha256 = (Get-FileHash -LiteralPath $packageFile.FullName -Algorithm SHA256).Hash
    Write-Host "Package $($packageFile.Name): version $($packageIdentity.Version), SHA-256 $packageSha256."

    # --- 1: refuse if a submission is pending ------------------------------------------------------
    $application = Invoke-StoreApi -Method GET -Path "/applications/$ApplicationId"
    $pendingProperty = $application.PSObject.Properties['pendingApplicationSubmission']
    if ($pendingProperty -and $pendingProperty.Value -and $pendingProperty.Value.id) {
        throw "A submission ($($pendingProperty.Value.id)) is already pending for $ApplicationId. Finish or delete it in Partner Center first."
    }

    # --- 2 to 4: create, update, upload ------------------------------------------------------------
    $createdSubmissionJson = Invoke-StoreApi -Method POST -Path "/applications/$ApplicationId/submissions" -Raw
    $createdSubmission = $createdSubmissionJson | ConvertFrom-Json
    $submissionId = [string]$createdSubmission.id
    Write-Host "Created submission $submissionId."
    $committed = $false
    $archivePath = Join-Path ([System.IO.Path]::GetTempPath()) "store-upload-$submissionId.zip"
    try {
        $updateBody = New-StoreSubmissionUpdate `
            -CreatedSubmissionJson $createdSubmissionJson `
            -Content $content `
            -PackageFileName $packageFile.Name `
            -PackageVersion $packageIdentity.Version
        Invoke-StoreApi -Method PUT -Path "/applications/$ApplicationId/submissions/$submissionId" -BodyJson $updateBody | Out-Null
        Write-Host 'Updated the submission: package, text, notes and screenshots.'

        New-StoreUploadArchive -PackagePath $packageFile.FullName -Content $content -ArchivePath $archivePath
        Send-StoreUploadArchive -UploadUrl ([string]$createdSubmission.fileUploadUrl) -ArchivePath $archivePath
        Write-Host 'Uploaded the package and the screenshots.'

        if ($DryRun) {
            # The draft is read back and kept for a while so that a person can look at it in
            # Partner Center before it is deleted below; the API refuses edits made there, so
            # it is only looked at.
            $draft = Invoke-StoreApi -Method GET -Path "/applications/$ApplicationId/submissions/$submissionId"
            $draftLines = @($draft.applicationPackages | ForEach-Object { "| Package | $($_.fileName) | $($_.fileStatus) |" })
            $draftLines += @($draft.listings.($content.Language).baseListing.images | ForEach-Object { "| $($_.imageType) | $($_.fileName) | $($_.fileStatus) |" })
            Write-StoreRunSummary (@("## Draft of the dry run, as the Store holds it", "", "| Kind | File | Status |", "|---|---|---|") + $draftLines)
            Write-Host "Dry run: the draft stays for $DryRunHoldMinutes minutes, then is deleted."
            if ($DryRunHoldMinutes -gt 0) { Start-Sleep -Seconds ($DryRunHoldMinutes * 60) }
        }
        else {
            # From here the Store owns the submission; a failure no longer deletes it.
            Invoke-StoreApi -Method POST -Path "/applications/$ApplicationId/submissions/$submissionId/commit" | Out-Null
            $committed = $true
            Write-Host 'Committed. Waiting for certification to start.'
        }
    }
    catch {
        if (-not $committed) {
            Write-Warning "Deleting the draft submission $submissionId after: $($_.Exception.Message)"
            try { Invoke-StoreApi -Method DELETE -Path "/applications/$ApplicationId/submissions/$submissionId" | Out-Null }
            catch { Write-Warning "The draft $submissionId could not be deleted: $($_.Exception.Message)" }
        }
        throw
    }
    finally {
        if (Test-Path -LiteralPath $archivePath) { Remove-Item -LiteralPath $archivePath }
    }

    $summaryLines = @(
        "## Microsoft Store update"
        ""
        "| | |"
        "|---|---|"
        "| Package version | $($packageIdentity.Version) |"
        "| Package SHA-256 | ``$packageSha256`` |"
        "| Submission ID | $submissionId |"
        "| Publish mode | Manual |"
    )

    if ($DryRun) {
        Invoke-StoreApi -Method DELETE -Path "/applications/$ApplicationId/submissions/$submissionId" | Out-Null
        Write-StoreRunSummary ($summaryLines + "| Result | Dry run: the draft was created, filled, uploaded, kept for $DryRunHoldMinutes minutes and then deleted. Nothing was committed. |")
        return
    }

    # --- 5: wait until certification has started ---------------------------------------------------
    $deadline = (Get-Date).AddMinutes($PollMinutes)
    do {
        Start-Sleep -Seconds $PollIntervalSeconds
        $statusAnswer = Invoke-StoreApi -Method GET -Path "/applications/$ApplicationId/submissions/$submissionId/status"
        $outcome = Get-StoreStatusOutcome -StatusAnswer $statusAnswer
        Write-Host "Status: $($statusAnswer.status)."
    } while ($outcome -eq 'Waiting' -and (Get-Date) -lt $deadline)

    if ($outcome -eq 'Failed') {
        Write-StoreRunSummary ($summaryLines + "| Result | The Store stopped the submission at $($statusAnswer.status): $(Format-StoreStatusErrors $statusAnswer) |")
        throw "The Store stopped submission $submissionId at $($statusAnswer.status): $(Format-StoreStatusErrors $statusAnswer)"
    }
    if ($outcome -eq 'Waiting') {
        Write-StoreRunSummary ($summaryLines + "| Result | Committed; certification had not started after $PollMinutes minutes (status $($statusAnswer.status)). Look in Partner Center. |")
        throw "Certification had not started after $PollMinutes minutes."
    }
    Write-StoreRunSummary ($summaryLines + "| Result | Certification started (status $($statusAnswer.status)). After certification passes, press Publish now in Partner Center. |")
}
