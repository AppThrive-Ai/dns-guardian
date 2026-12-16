<#
.SYNOPSIS
    Functions that sign a release package through Azure Artifact Signing. Dot-sourced by
    New-TestPackage.ps1 in release mode; it does nothing when run by itself.

.DESCRIPTION
    SECURITY: no key exists on this PC. The certificate and its private key stay in Azure
    Artifact Signing; signtool sends it a digest and gets a signature back. The caller is
    identified by whatever Azure credential the environment holds (in CI, the short-lived
    token of an Azure login by OIDC, limited to the Certificate Profile Signer role on the
    one profile below). Nothing here reads, stores or prints a secret.
#>

# Where AppThrive's Artifact Signing account lives. These are names, not secrets.
$script:ReleaseSigningEndpoint = 'https://eus.codesigning.azure.net'
$script:ReleaseSigningAccount = 'appthrive-cs'
$script:ReleaseSigningProfile = 'livetech-public'
$script:ReleaseTimestampUrl = 'http://timestamp.acs.microsoft.com'

# The Publisher of a release package. Windows refuses a package whose manifest Publisher is
# not exactly the subject of the certificate that signed it, and this is the subject the
# certificate profile issues. A signature by any other subject is refused by
# Assert-ReleaseSignature, so a wrong profile cannot ship by accident.
$script:ReleasePublisher = 'CN=APPTHRIVE.AI LLC, O=APPTHRIVE.AI LLC, L=Austin, S=Texas, C=US'

# The Azure.CodeSigning.Dlib plug-in for signtool. Pinned by version and by the SHA-256 of
# the .nupkg, so a changed package on the feed is refused.
$script:ArtifactSigningClientVersion = '1.0.128'
$script:ArtifactSigningClientSha256 = '74bd7d27e6ce1051409c38d9b46bc8df0400ecd643d51ffbf2ac00869061e40b'

function Install-ArtifactSigningClient {
    <#
    .SYNOPSIS
        Downloads and unpacks the pinned signtool plug-in into a folder; returns the paths
        of its x64 library and of a metadata file naming the account and profile.
    #>
    param([Parameter(Mandatory)] [string] $DestinationDirectory)

    New-Item -ItemType Directory -Path $DestinationDirectory -Force | Out-Null
    $packagePath = Join-Path $DestinationDirectory 'client.nupkg'
    $packageUrl = "https://api.nuget.org/v3-flatcontainer/microsoft.artifactsigning.client/$script:ArtifactSigningClientVersion/microsoft.artifactsigning.client.$script:ArtifactSigningClientVersion.nupkg"
    Invoke-WebRequest -Uri $packageUrl -OutFile $packagePath -UseBasicParsing

    $actualHash = (Get-FileHash $packagePath -Algorithm SHA256).Hash
    if ($actualHash -ne $script:ArtifactSigningClientSha256.ToUpperInvariant()) {
        throw "The Artifact Signing client package has SHA-256 $actualHash, not the pinned $script:ArtifactSigningClientSha256. It was not used."
    }

    $unpackedDirectory = Join-Path $DestinationDirectory 'client'
    Expand-Archive -Path $packagePath -DestinationPath $unpackedDirectory -Force
    $libraryPath = Join-Path $unpackedDirectory 'bin\x64\Azure.CodeSigning.Dlib.dll'
    if (-not (Test-Path $libraryPath)) {
        throw "Azure.CodeSigning.Dlib.dll was not found in the Artifact Signing client package."
    }

    $metadataPath = Join-Path $DestinationDirectory 'metadata.json'
    [ordered]@{
        Endpoint               = $script:ReleaseSigningEndpoint
        CodeSigningAccountName = $script:ReleaseSigningAccount
        CertificateProfileName = $script:ReleaseSigningProfile
        # Without this, a missing credential makes signtool wait for a person at a browser
        # sign-in, which hangs a build with nobody there instead of failing it.
        ExcludeCredentials     = @('InteractiveBrowserCredential')
    } | ConvertTo-Json | Set-Content -Path $metadataPath -Encoding utf8

    return [pscustomobject]@{ LibraryPath = $libraryPath; MetadataPath = $metadataPath }
}

function Invoke-ReleaseSign {
    <#
    .SYNOPSIS
        Signs files through Artifact Signing with SHA-256 and a trusted timestamp.
        Needs an Azure credential in the environment; fails if signtool fails.
    #>
    param(
        [Parameter(Mandatory)] [string] $SignToolPath,
        [Parameter(Mandatory)] $SigningClient,
        [Parameter(Mandatory)] [string[]] $Path
    )

    & $SignToolPath sign /v /fd SHA256 /tr $script:ReleaseTimestampUrl /td SHA256 `
        /dlib $SigningClient.LibraryPath /dmdf $SigningClient.MetadataPath @Path
    if ($LASTEXITCODE -ne 0) {
        throw "signtool failed with exit code $LASTEXITCODE while signing through Artifact Signing."
    }
}

function Assert-ReleaseSignature {
    <#
    .SYNOPSIS
        Fails unless a file's signature is valid, timestamped and made by the release
        publisher. Use it on every signed file, whatever signtool reported.
    #>
    param(
        [Parameter(Mandatory)] [string] $Path,
        [string] $ExpectedSubject = $script:ReleasePublisher
    )

    $signature = Get-AuthenticodeSignature -FilePath $Path
    $name = Split-Path $Path -Leaf
    if ($signature.Status -ne 'Valid') {
        throw "$name is not validly signed: $($signature.Status) $($signature.StatusMessage)"
    }
    if ($signature.SignerCertificate.Subject -ne $ExpectedSubject) {
        throw "$name is signed by '$($signature.SignerCertificate.Subject)', not by '$ExpectedSubject'."
    }
    if (-not $signature.TimeStamperCertificate) {
        throw "$name has no trusted timestamp, so its signature would stop being valid when the short-lived certificate expires."
    }
}

# The signing stage runs in a job that builds nothing. It gets signtool and makeappx from this
# pinned package, not from the build job's output, so code that ran during the build cannot
# supply the tools that hold the signing access.
$script:SdkBuildToolsVersion = '10.0.28000.3231'
$script:SdkBuildToolsSha256 = '8a4264ae5b6294fbe74718f954fe276a5ee88c0df2b2483a6e5f53ce2be963d0'
# The tools' folder inside that package. Named exactly, never searched for.
$script:SdkBuildToolsBinFolder = '10.0.28000.0'

function Install-SigningTools {
    <#
    .SYNOPSIS
        Downloads the pinned Windows SDK build tools and returns the paths of signtool.exe
        and makeappx.exe.
    #>
    param([Parameter(Mandatory)] [string] $DestinationDirectory)

    New-Item -ItemType Directory -Path $DestinationDirectory -Force | Out-Null
    $packagePath = Join-Path $DestinationDirectory 'buildtools.nupkg'
    $packageUrl = "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.buildtools/$script:SdkBuildToolsVersion/microsoft.windows.sdk.buildtools.$script:SdkBuildToolsVersion.nupkg"
    Invoke-WebRequest -Uri $packageUrl -OutFile $packagePath -UseBasicParsing
    $actualHash = (Get-FileHash $packagePath -Algorithm SHA256).Hash
    if ($actualHash -ne $script:SdkBuildToolsSha256.ToUpperInvariant()) {
        throw "The Windows SDK build tools package has SHA-256 $actualHash, not the pinned $script:SdkBuildToolsSha256. It was not used."
    }

    $unpackedDirectory = Join-Path $DestinationDirectory 'buildtools'
    Expand-Archive -Path $packagePath -DestinationPath $unpackedDirectory -Force
    $toolsDirectory = Join-Path $unpackedDirectory "bin\$script:SdkBuildToolsBinFolder\x64"
    $signToolPath = Join-Path $toolsDirectory 'signtool.exe'
    $makeAppxPath = Join-Path $toolsDirectory 'makeappx.exe'
    foreach ($toolPath in $signToolPath, $makeAppxPath) {
        if (-not (Test-Path $toolPath)) { throw "$toolPath was not found in the Windows SDK build tools package." }
    }
    return [pscustomobject]@{ SignToolPath = $signToolPath; MakeAppxPath = $makeAppxPath }
}

function Invoke-ReleasePackageSigning {
    <#
    .SYNOPSIS
        Unpacks an unsigned release package, signs its five programs, packs it again, signs
        the package, and checks all six signatures. Replaces the package file in place; on
        any failure deletes it, so a half-signed package is never mistaken for a release.
    #>
    param(
        [Parameter(Mandatory)] [string] $PackagePath,
        [Parameter(Mandatory)] [string] $SignToolPath,
        [Parameter(Mandatory)] [string] $MakeAppxPath,
        [Parameter(Mandatory)] [string] $WorkDirectory
    )

    try {
        $signingClient = Install-ArtifactSigningClient -DestinationDirectory (Join-Path $WorkDirectory '_signing-client')
        $layoutDirectory = Join-Path $WorkDirectory '_package-layout'
        $makeAppxOutput = & $MakeAppxPath unpack /o /p $PackagePath /d $layoutDirectory 2>&1
        if ($LASTEXITCODE -ne 0) {
            $makeAppxOutput | Out-String | Write-Host
            throw "makeappx unpack failed with exit code $LASTEXITCODE."
        }

        $programNames = 'DnsGuardian.App.exe', 'DnsGuardian.App.dll', 'DnsGuardian.Core.dll', 'DnsGuardian.Windows.dll', 'DnsGuardian.ElevatedHelper.exe'
        $programPaths = foreach ($programName in $programNames) {
            $programPath = Join-Path $layoutDirectory $programName
            if (-not (Test-Path $programPath)) {
                throw "$programName was not found in the package, so it could not be signed."
            }
            $programPath
        }
        Write-Host 'Signing the programs through Artifact Signing...'
        Invoke-ReleaseSign -SignToolPath $SignToolPath -SigningClient $signingClient -Path $programPaths
        foreach ($programPath in $programPaths) { Assert-ReleaseSignature -Path $programPath }

        # makeappx writes a fresh block map and content types, so the old ones are removed.
        foreach ($generatedName in 'AppxBlockMap.xml', 'AppxSignature.p7x', '[Content_Types].xml') {
            Remove-Item -LiteralPath (Join-Path $layoutDirectory $generatedName) -Force -ErrorAction SilentlyContinue
        }
        Remove-Item $PackagePath
        $makeAppxOutput = & $MakeAppxPath pack /o /d $layoutDirectory /p $PackagePath 2>&1
        if ($LASTEXITCODE -ne 0) {
            $makeAppxOutput | Out-String | Write-Host
            throw "makeappx pack failed with exit code $LASTEXITCODE."
        }

        Write-Host 'Signing the package through Artifact Signing...'
        Invoke-ReleaseSign -SignToolPath $SignToolPath -SigningClient $signingClient -Path @($PackagePath)
        Assert-ReleaseSignature -Path $PackagePath

        Remove-Item $layoutDirectory, (Join-Path $WorkDirectory '_signing-client') -Recurse -Force
    }
    catch {
        Remove-Item $PackagePath -Force -ErrorAction SilentlyContinue
        throw
    }
}
