<#
.SYNOPSIS
    Builds an installable DNS Guardian MSIX package: test-signed by default, release-signed
    with -Release.

.DESCRIPTION
    Used both by developers and by CI so that there is exactly one way a test package is made.

    Steps (3 and 4 are the test path. With -Release, -Stage All or Sign signs the five
    programs and the package through Azure Artifact Signing instead of step 3, -Stage Build
    signs nothing, and step 4 writes only BUILD-INFO.txt):
      0. Publish the elevated helper as native code (ahead-of-time compiled).
      1. Stamp the package version (0.9.<BuildNumber>.0) into the manifest for this build only.
      2. Publish the app as an unsigned MSIX that contains the native helper.
      3. Create a throwaway self-signed code-signing certificate, sign the package with it,
         and delete the certificate and its private key again.
      4. Write the public certificate (.cer), install and uninstall scripts, and build
         information next to the package.

    SECURITY: the private key exists only in the current user's Windows key store for the
    duration of this script. It cannot be exported, is never placed in the output folder or
    the repository, and is deleted before the script ends. The script fails if it cannot
    confirm the deletion.
    Only the public certificate is exported. This is test signing: it proves nothing about
    who built the package and must never be used for a public release. With -Release no key
    exists on this PC at all (see the Release parameter).

.PARAMETER Release
    Release instead of test packaging. With -Stage All (the default) or Sign it is release
    signing instead of test signing; -Stage Build builds the package unsigned. The five programs in the package
    (DnsGuardian.App.exe, DnsGuardian.App.dll, DnsGuardian.Core.dll, DnsGuardian.Windows.dll,
    DnsGuardian.ElevatedHelper.exe) are signed before the package is packed, then the .msix,
    through AppThrive's Azure Artifact Signing account (build/ReleaseSigning.ps1). The
    package's Publisher becomes the release publisher, and the script fails unless all six
    signatures are valid, timestamped and made by that publisher. No test certificate is made.
    SECURITY: nothing is signed with a key on this PC; the caller needs an Azure credential
    (in CI, the OIDC login of the signing job) that holds the Certificate Profile Signer role.
    Developer and CI builds do not use this switch and need no secret.

.PARAMETER Stage
    Only with -Release. 'All' (the default) builds and signs, for a PC that holds an Azure
    login. The release workflow splits it so that no build code runs where signing access
    exists: 'Build' builds the package with the release Publisher, unsigned, in a job with no
    Azure access; 'Sign' takes that folder (-OutputDirectory), builds nothing, signs and checks
    it. Only 'Sign' needs the Azure login.

.PARAMETER Store
    Builds the unsigned upload package for the Microsoft Store (use build/New-StorePackage.ps1,
    which wraps it). The manifest takes the identity from -StoreIdentityName, -StorePublisher
    and -StorePublisherDisplayName, whose defaults are the test identity and which must be
    the values Partner Center reserved; the version is
    <StoreMajorVersion>.<StoreMinorVersion>.<BuildNumber>.0; the title bar shows the name
    alone. Nothing is signed: the Store signs the package. Not with -Release.

.PARAMETER BuildNumber
    Third part of the package version. CI passes its run number so every package is unique.

.PARAMETER Platform
    x64 or ARM64.

.PARAMETER OutputDirectory
    Folder that receives the finished package. It is deleted and recreated, except with
    -Release -Stage Sign, where it is the folder the Build stage produced: it is read, the
    package in it is signed in place, and nothing else in it is touched.

.PARAMETER AllowManagedHelper
    Builds the package with the ordinary managed helper instead of the native one. Use it
    only on a PC without the Visual Studio C++ build tools, which native compilation needs.
    SECURITY: a managed helper refuses to change DNS, so such a package can show DNS status
    and nothing more. It is marked in BUILD-INFO.txt. CI never uses this switch.

.EXAMPLE
    ./build/New-TestPackage.ps1 -BuildNumber 12
#>
[CmdletBinding()]
param(
    [ValidateRange(0, 65535)]
    [int] $BuildNumber = 0,

    [ValidateSet('x64', 'ARM64')]
    [string] $Platform = 'x64',

    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts\test-package'),

    [switch] $AllowManagedHelper,

    [switch] $Release,

    [ValidateSet('All', 'Build', 'Sign')]
    [string] $Stage = 'All',

    [switch] $Store,

    [string] $StoreIdentityName = 'AppThrive.DnsGuardian',

    [string] $StorePublisher = 'CN=DNS Guardian Test Signing',

    [string] $StorePublisherDisplayName = 'AppThrive.Ai',

    [ValidateRange(1, 65535)]
    [int] $StoreMajorVersion = 1,

    [ValidateRange(0, 65535)]
    [int] $StoreMinorVersion = 0
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$appProjectPath = Join-Path $repositoryRoot 'src\DnsGuardian.App\DnsGuardian.App.csproj'
$helperProjectPath = Join-Path $repositoryRoot 'src\DnsGuardian.ElevatedHelper\DnsGuardian.ElevatedHelper.csproj'
$helperFileName = 'DnsGuardian.ElevatedHelper.exe'
$packageManifestPath = Join-Path $repositoryRoot 'src\DnsGuardian.App\Package.appxmanifest'
# A Store package's first part must be 1 or more and its fourth part 0 (Microsoft's package
# version rules); the Store uses the fourth part itself. The build number stays the third part.
$packageVersion = if ($Store) { "$StoreMajorVersion.$StoreMinorVersion.$BuildNumber.0" } else { "0.9.$BuildNumber.0" }
$runtimeIdentifier = "win-$($Platform.ToLowerInvariant())"

. (Join-Path $PSScriptRoot 'ReleaseSigning.ps1')
if ($Release -and $AllowManagedHelper) {
    throw 'A release package must contain the native helper. -Release and -AllowManagedHelper cannot be combined.'
}
if ($Release -and $env:DNSGUARDIAN_SCREENSHOT_STATES -eq 'true') {
    throw 'DNSGUARDIAN_SCREENSHOT_STATES is set. A release package must never show simulated states.'
}

if ($Stage -ne 'All' -and -not $Release) {
    throw '-Stage is only for -Release.'
}
if ($Store -and ($Release -or $AllowManagedHelper)) {
    throw '-Store cannot be combined with -Release or -AllowManagedHelper. A Store package is unsigned (the Store signs it) and must contain the native helper.'
}
if ($Store -and $env:DNSGUARDIAN_SCREENSHOT_STATES -eq 'true') {
    throw 'DNSGUARDIAN_SCREENSHOT_STATES is set. A Store package must never show simulated states.'
}
$isPublicPackage = $Release -or $Store

if ($Release -and $Stage -eq 'Sign') {
    # Builds nothing: the folder is the output of the Build stage, handed over by a job that
    # has no signing access and is not trusted to sign. Anything beyond the two files the
    # Build stage writes is refused, and everything this stage unpacks or runs lives in a new
    # folder outside it, so handed-over files can never stand in for the signing tools.
    $handedOverNames = @(Get-ChildItem -Path $OutputDirectory -Force | ForEach-Object { $_.Name })
    $packagesToSign = @(Get-ChildItem -Path $OutputDirectory -Force -File -Filter 'DnsGuardian_*.msix')
    $unexpectedNames = @($handedOverNames | Where-Object {
            $_ -ne 'BUILD-INFO.txt' -and $_ -notlike 'DnsGuardian_*.msix' })
    if ($packagesToSign.Count -ne 1 -or $handedOverNames.Count -ne 2 -or $unexpectedNames.Count -ne 0 -or
        'BUILD-INFO.txt' -notin $handedOverNames) {
        throw "$OutputDirectory must hold exactly one DnsGuardian_*.msix and BUILD-INFO.txt, and nothing else. Found: $($handedOverNames -join ', ')."
    }
    $packagePath = $packagesToSign[0].FullName
    $signingWorkDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "dnsguardian-signing-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Path $signingWorkDirectory | Out-Null

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
    try {
        $manifestReader = New-Object System.IO.StreamReader(($archive.GetEntry('AppxManifest.xml')).Open())
        $manifestText = $manifestReader.ReadToEnd()
        $manifestReader.Dispose()
    }
    finally { $archive.Dispose() }
    if ($manifestText -notmatch [regex]::Escape("Publisher=`"$script:ReleasePublisher`"")) {
        throw 'The package to sign does not have the release Publisher; it was not built by the Build stage of -Release.'
    }

    try {
        $signingTools = Install-SigningTools -DestinationDirectory (Join-Path $signingWorkDirectory 'tools')
        Invoke-ReleasePackageSigning -PackagePath $packagePath -SignToolPath $signingTools.SignToolPath -MakeAppxPath $signingTools.MakeAppxPath -WorkDirectory $signingWorkDirectory
    }
    finally {
        Remove-Item $signingWorkDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }

    $buildInfoPath = Join-Path $OutputDirectory 'BUILD-INFO.txt'
    $signedHash = (Get-FileHash $packagePath -Algorithm SHA256).Hash
    (Get-Content $buildInfoPath) `
        -replace '^Product:.*', 'Product:        DNS Guardian (release, signed by AppThrive.AI LLC)' `
        -replace '^SHA-256:.*', "SHA-256:        $signedHash" |
        Set-Content $buildInfoPath
    Write-Host "Release package signed in $OutputDirectory"
    return
}

# Must equal the Publisher attribute in Package.appxmanifest, or Windows refuses the package.
$testCertificateSubject = 'CN=DNS Guardian Test Signing'

function Find-SignTool {
    # signtool.exe ships in the Microsoft.Windows.SDK.BuildTools NuGet package the build
    # already restores, so no separate Windows SDK installation is required.
    $nugetPackagesRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
    $buildToolsRoot = Join-Path $nugetPackagesRoot 'microsoft.windows.sdk.buildtools'
    $signToolPath = Get-ChildItem -Path $buildToolsRoot -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName

    if (-not $signToolPath) {
        throw "signtool.exe was not found under $buildToolsRoot. Run 'dotnet restore' first."
    }

    return $signToolPath
}

if (Test-Path $OutputDirectory) {
    # The folder is deleted and rebuilt. Refuse to delete a folder this script did not create.
    $isEarlierTestPackage = Test-Path (Join-Path $OutputDirectory 'BUILD-INFO.txt')
    $isEmpty = -not (Get-ChildItem -Path $OutputDirectory -Force | Select-Object -First 1)
    if (-not ($isEarlierTestPackage -or $isEmpty)) {
        throw "$OutputDirectory exists and is not an earlier test package. Choose an empty or new folder."
    }
    Remove-Item $OutputDirectory -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path
$buildOutputDirectory = Join-Path $OutputDirectory '_build'

# --- 0: publish the elevated helper as native code -------------------------------------------
# SECURITY (docs/security-model.md, release gate 1): only a natively compiled helper may
# change DNS. It has no .NET runtime, so environment variables that make the runtime load
# other code have nothing to act on.
$nativeHelperPath = $null
if ($AllowManagedHelper) {
    Write-Warning 'Building with the managed helper. This package will NOT be able to change DNS settings.'
}
else {
    $nativeHelperDirectory = Join-Path $OutputDirectory '_native-helper'
    Write-Host "Publishing the elevated helper as native code ($Platform)..."
    & dotnet publish $helperProjectPath `
        --configuration Release `
        --runtime $runtimeIdentifier `
        -p:Platform=$Platform `
        -p:DnsGuardianBuildNumber=$BuildNumber `
        --output $nativeHelperDirectory `
        --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Publishing the native helper failed with exit code $LASTEXITCODE. Native compilation needs the Visual Studio C++ build tools ('Desktop development with C++'). On a PC without them, -AllowManagedHelper builds a package that cannot change DNS."
    }

    $nativeHelperPath = Join-Path $nativeHelperDirectory $helperFileName
    if (-not (Test-Path $nativeHelperPath)) {
        throw "The native helper was not produced at $nativeHelperPath."
    }

    # Proof that the helper is really native: it must run with nothing beside it. A managed
    # helper cannot start without its .dll and the .NET runtime. Started without a pipe
    # name the helper does nothing and exits with code 2 (InvalidCommandLine).
    $isolatedDirectory = Join-Path $OutputDirectory '_native-helper-alone'
    New-Item -ItemType Directory -Path $isolatedDirectory | Out-Null
    Copy-Item $nativeHelperPath $isolatedDirectory
    $isolatedRun = Start-Process -FilePath (Join-Path $isolatedDirectory $helperFileName) -Wait -PassThru -WindowStyle Hidden
    if ($isolatedRun.ExitCode -ne 2) {
        throw "The published helper did not run on its own (exit code $($isolatedRun.ExitCode)), so it is not a self-sufficient native executable."
    }
    Remove-Item $isolatedDirectory -Recurse -Force
}

# --- 1 and 2: stamp the version, publish, and always restore the manifest -----------------
$originalManifestText = [System.IO.File]::ReadAllText($packageManifestPath)
$versionPattern = '(<Identity\b[^>]*?\bVersion=")[^"]+(")'
if ($originalManifestText -notmatch $versionPattern) {
    throw 'Could not find the Identity Version attribute in Package.appxmanifest.'
}

try {
    $stampedManifestText = [regex]::Replace($originalManifestText, $versionPattern, "`${1}$packageVersion`${2}")

    # Windows installs a package only when this Publisher equals the signing certificate's
    # subject, so a release build replaces the test subject for this build only.
    # A Store build takes the identity Partner Center reserved. The test identity stays the
    # default, so a package built without those values is recognisable and cannot be uploaded.
    if ($Store) {
        foreach ($identityAttribute in @(@('Name', $StoreIdentityName), @('Publisher', $StorePublisher))) {
            $attributePattern = "(<Identity\b[^>]*?\b$($identityAttribute[0])=`")[^`"]+(`")"
            if ($stampedManifestText -notmatch $attributePattern) {
                throw "Could not find the Identity $($identityAttribute[0]) attribute in Package.appxmanifest."
            }
            $stampedManifestText = [regex]::Replace($stampedManifestText, $attributePattern, { param($match) $match.Groups[1].Value + [System.Security.SecurityElement]::Escape($identityAttribute[1]) + $match.Groups[2].Value })
        }
        $displayNamePattern = '(<PublisherDisplayName>)[^<]*(</PublisherDisplayName>)'
        if ($stampedManifestText -notmatch $displayNamePattern) {
            throw 'Could not find PublisherDisplayName in Package.appxmanifest.'
        }
        $stampedManifestText = [regex]::Replace($stampedManifestText, $displayNamePattern, { param($match) $match.Groups[1].Value + [System.Security.SecurityElement]::Escape($StorePublisherDisplayName) + $match.Groups[2].Value })
    }

    if ($Release) {
        $publisherPattern = '(<Identity\b[^>]*?\bPublisher=")[^"]+(")'
        if ($stampedManifestText -notmatch $publisherPattern) {
            throw 'Could not find the Identity Publisher attribute in Package.appxmanifest.'
        }
        $stampedManifestText = [regex]::Replace($stampedManifestText, $publisherPattern, "`${1}$script:ReleasePublisher`${2}")
    }

    # A build with the screenshot states (ScreenshotStates.cs) is a package of its own,
    # named apart, so that it installs beside the ordinary package: it never replaces
    # it, never shares its data, and is removed on its own. Its name says what it is
    # wherever Windows lists it.
    if ($env:DNSGUARDIAN_SCREENSHOT_STATES -eq 'true') {
        if ($stampedManifestText -notmatch 'Name="AppThrive\.DnsGuardian"' -or $stampedManifestText -notmatch '<DisplayName>DNS Guardian</DisplayName>') {
            throw 'Could not find the package name or display name in Package.appxmanifest.'
        }
        $stampedManifestText = $stampedManifestText.Replace('Name="AppThrive.DnsGuardian"', 'Name="AppThrive.DnsGuardian.Screenshots"')
        $stampedManifestText = $stampedManifestText.Replace('<DisplayName>DNS Guardian</DisplayName>', '<DisplayName>DNS Guardian (screenshots)</DisplayName>')
        $stampedManifestText = $stampedManifestText.Replace('DisplayName="DNS Guardian"', 'DisplayName="DNS Guardian (screenshots)"')
    }
    [System.IO.File]::WriteAllText($packageManifestPath, $stampedManifestText)

    $publishArguments = @(
        'publish', $appProjectPath,
        '--configuration', 'Release',
        '--runtime', $runtimeIdentifier,
        "-p:Platform=$Platform",
        "-p:DnsGuardianBuildNumber=$BuildNumber",
        '-p:GenerateAppxPackageOnBuild=true',
        '-p:AppxBundle=Never',
        '-p:UapAppxPackageBuildMode=SideloadOnly',
        "-p:AppxPackageDir=$buildOutputDirectory\",
        '--nologo')
    if ($isPublicPackage) {
        # A release or Store package is for the public: the title bar shows the name alone.
        $publishArguments += '-p:DnsGuardianPublicPackage=true'
    }
    if ($nativeHelperPath) {
        $publishArguments += "-p:DnsGuardianNativeHelperPath=$nativeHelperPath"
    }

    Write-Host "Publishing DNS Guardian $packageVersion ($Platform)..."
    & dotnet @publishArguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }
}
finally {
    [System.IO.File]::WriteAllText($packageManifestPath, $originalManifestText)
}

$builtPackage = Get-ChildItem -Path $buildOutputDirectory -Recurse -Filter '*.msix' |
    Where-Object { $_.FullName -notmatch '\\Dependencies\\' } |
    Select-Object -First 1
if (-not $builtPackage) {
    throw 'The build did not produce an MSIX package.'
}

$packageFileName = "DnsGuardian_${packageVersion}_${Platform}.msix"
$packagePath = Join-Path $OutputDirectory $packageFileName
Copy-Item $builtPackage.FullName $packagePath

# --- 2b: a package that can show simulated states is never one to hand out ------------------
# src/DnsGuardian.App/ScreenshotStates.cs is compiled in only on a developer's own PC, to take
# screenshots of states that PC is not in. This looks at what was actually built, whatever
# the reason it got there: CI fails on it, and a local build must carry a version below
# every CI build (which start at 1001), so that a CI package always installs over it.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$packageArchive = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
try {
    $appAssemblyEntry = $packageArchive.Entries | Where-Object { $_.FullName -eq 'DnsGuardian.App.dll' } | Select-Object -First 1
    if (-not $appAssemblyEntry) {
        throw 'DnsGuardian.App.dll was not found in the package, so it could not be checked for the screenshot states.'
    }
    $assemblyStream = $appAssemblyEntry.Open()
    $assemblyBytes = New-Object System.IO.MemoryStream
    $assemblyStream.CopyTo($assemblyBytes)
    $assemblyStream.Dispose()
    $assemblyText = [System.Text.Encoding]::ASCII.GetString($assemblyBytes.ToArray())
    $containsScreenshotStates = $assemblyText.Contains('ScreenshotStates')
    # The AssemblyMetadata key the project adds under DnsGuardianPublicPackage; ASCII, as its blob is UTF-8.
    $isMarkedPublicPackage = $assemblyText.Contains('DnsGuardianPublicPackage')
}
finally {
    $packageArchive.Dispose()
}

$isBuiltByCi = $env:GITHUB_ACTIONS -eq 'true' -or $env:CI -eq 'true'
if ($containsScreenshotStates -and $isBuiltByCi) {
    Remove-Item $packagePath
    throw 'This package contains ScreenshotStates, which can show states the PC is not in. CI must never build such a package.'
}
if ($isBuiltByCi -and $env:DNSGUARDIAN_SCREENSHOT_STATES -eq 'true') {
    Remove-Item $packagePath
    throw 'DNSGUARDIAN_SCREENSHOT_STATES is set in CI. It is for a developer''s own local build only.'
}
if ($containsScreenshotStates -and $BuildNumber -ge 1000) {
    Remove-Item $packagePath
    throw "A local build with ScreenshotStates must have a build number below 1000 (this one: $BuildNumber), so that every CI package installs over it."
}
if ($isPublicPackage -and -not $isMarkedPublicPackage) {
    Remove-Item $packagePath
    throw 'This public package is not marked as a public package, so its title bar would show "Preview". Check that -p:DnsGuardianPublicPackage=true reached the build.'
}
if ($containsScreenshotStates) {
    Write-Warning 'This package contains ScreenshotStates and can show simulated states. It is for taking screenshots on this PC only. Do not give it to anyone.'
}

# --- 2c: the package must not depend on the Windows App Runtime ------------------------------
# The app is built with the Windows App SDK self-contained (WindowsAppSDKSelfContained), so the
# runtime travels inside the package. A package that still declares the framework dependency
# could not be installed by winget (it installs without administrator rights and its validation
# cannot install that framework package), so this refuses to produce one.
$packageArchive = [System.IO.Compression.ZipFile]::OpenRead($packagePath)
try {
    $manifestEntry = $packageArchive.Entries | Where-Object { $_.FullName -eq 'AppxManifest.xml' } | Select-Object -First 1
    if (-not $manifestEntry) {
        throw 'AppxManifest.xml was not found in the package.'
    }
    $manifestReader = New-Object System.IO.StreamReader($manifestEntry.Open())
    $builtManifestText = $manifestReader.ReadToEnd()
    $manifestReader.Dispose()
    $unusedAiMetadataEntries = @($packageArchive.Entries | Where-Object { $_.Name -eq 'Microsoft.Windows.Internal.AI.Generative.winmd' })
}
finally {
    $packageArchive.Dispose()
}
if ($builtManifestText -match 'WindowsAppRuntime') {
    Remove-Item $packagePath
    throw 'The package declares a dependency on the Windows App Runtime. It must be built with WindowsAppSDKSelfContained.'
}
# The Windows App Certification Kit reports Microsoft's own AI metadata file as invalid, and the
# app does not use it, so DnsGuardian.App.csproj leaves it out (LeaveOutUnusedAiMetadata). If a
# Windows App SDK update renames the build step this relies on, the file returns silently; this
# refuses to produce such a package.
if ($unusedAiMetadataEntries.Count -gt 0) {
    Remove-Item $packagePath
    throw 'The package contains Microsoft.Windows.Internal.AI.Generative.winmd, which DnsGuardian.App.csproj leaves out. Check that LeaveOutUnusedAiMetadata still takes effect.'
}
# --- 3: sign -------------------------------------------------------------------------------
if ($Store) {
    # Nothing to sign: the Store signs the uploaded package with its own certificate.
}
elseif ($Release) {
    if ($Stage -eq 'All') {
        $signToolPath = Find-SignTool
        $makeAppxPath = Join-Path (Split-Path $signToolPath -Parent) 'makeappx.exe'
        Invoke-ReleasePackageSigning -PackagePath $packagePath -SignToolPath $signToolPath -MakeAppxPath $makeAppxPath -WorkDirectory $OutputDirectory
    }
}
else {
    $signToolPath = Find-SignTool
    $publicCertificatePath = Join-Path $OutputDirectory 'DnsGuardian-TestSigning.cer'
    $testCertificate = $null

    function Remove-TestSigningCertificates {
        # Removes every certificate with the test subject, including one left by an interrupted run.
        Get-ChildItem 'Cert:\CurrentUser\My' |
            Where-Object { $_.Subject -eq $testCertificateSubject } |
            ForEach-Object { Remove-Item -Path $_.PSPath -DeleteKey }
    }

    Remove-TestSigningCertificates

    try {
        $testCertificate = New-SelfSignedCertificate `
            -Type Custom `
            -Subject $testCertificateSubject `
            -FriendlyName 'DNS Guardian test signing (temporary)' `
            -KeyUsage DigitalSignature `
            -KeyExportPolicy NonExportable `
            -CertStoreLocation 'Cert:\CurrentUser\My' `
            -NotAfter (Get-Date).AddDays(30) `
            -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')

        Export-Certificate -Cert $testCertificate -FilePath $publicCertificatePath | Out-Null

        Write-Host 'Signing the package with a temporary test certificate...'
        & $signToolPath sign /fd SHA256 /sha1 $testCertificate.Thumbprint $packagePath
        if ($LASTEXITCODE -ne 0) {
            throw "signtool failed with exit code $LASTEXITCODE."
        }
    }
    finally {
        # The private key is deleted with the certificate, so nothing can be signed with it later.
        # A key that survives would let anything be signed as this package's publisher, so a
        # failed deletion stops the script instead of passing silently.
        Remove-TestSigningCertificates
        if (Get-ChildItem 'Cert:\CurrentUser\My' | Where-Object { $_.Subject -eq $testCertificateSubject }) {
            throw "The temporary signing certificate could not be removed. Delete '$testCertificateSubject' from the current user's Personal certificate store."
        }
    }
}

Remove-Item $buildOutputDirectory -Recurse -Force
if ($nativeHelperPath) {
    Remove-Item (Split-Path $nativeHelperPath -Parent) -Recurse -Force
}

# --- 4: instructions and build information ----------------------------------------------------
# A release package needs no certificate installed and no test scripts: Windows trusts it.
if (-not $isPublicPackage) {
    Copy-Item (Join-Path $PSScriptRoot 'test-package\Install-DnsGuardianTestPackage.ps1') $OutputDirectory
    Copy-Item (Join-Path $PSScriptRoot 'test-package\Uninstall-DnsGuardianTestPackage.ps1') $OutputDirectory
    Copy-Item (Join-Path $PSScriptRoot 'test-package\README.txt') $OutputDirectory
}

$sourceCommit = (& git -C $repositoryRoot rev-parse HEAD 2>$null)
$packageHash = (Get-FileHash $packagePath -Algorithm SHA256).Hash
@(
    "Product:        $(if ($Store) { 'DNS Guardian (Store upload package, unsigned: the Store signs it)' } elseif ($Release -and $Stage -eq 'Build') { 'DNS Guardian (release, not yet signed)' } elseif ($Release) { 'DNS Guardian (release, signed by AppThrive.AI LLC)' } else { 'DNS Guardian (test package, not a public release)' })"
    "Version:        $packageVersion"
    "Platform:       $Platform"
    "Helper:         $(if ($nativeHelperPath) { 'native (able to change DNS settings)' } else { 'managed (NOT able to change DNS settings)' })"
    "Package:        $packageFileName"
    "SHA-256:        $packageHash"
    "Source commit:  $sourceCommit"
    "Built (UTC):    $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm'))"
) | Set-Content (Join-Path $OutputDirectory 'BUILD-INFO.txt')

Write-Host ''
Write-Host "$(if ($Store) { 'Store' } elseif ($Release) { 'Release' } else { 'Test' }) package ready in $OutputDirectory"
Get-ChildItem $OutputDirectory | Select-Object Name, @{ Name = 'SizeKB'; Expression = { [int]($_.Length / 1KB) } } | Format-Table -AutoSize
