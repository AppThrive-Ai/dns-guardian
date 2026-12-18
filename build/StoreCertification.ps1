<#
.SYNOPSIS
    Functions that run the Windows App Certification Kit on a package and record its
    result in docs/store-release.md. Dot-sourced by New-StorePackage.ps1; it does nothing
    when run by itself.

.DESCRIPTION
    The kit reads the package and writes a report file. Nothing here changes the PC's
    settings or contacts a network. Running the kit needs an elevated (administrator)
    PowerShell: the kit refuses to start otherwise.
#>

$script:KitResultsBeginMarker = '<!-- store-package-kit-run:begin -->'
$script:KitResultsEndMarker = '<!-- store-package-kit-run:end -->'

function Find-CertificationKit {
    $kitPath = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\App Certification Kit\appcert.exe'
    if (-not (Test-Path $kitPath)) {
        throw "The Windows App Certification Kit was not found at $kitPath. It is part of the Windows SDK ('Windows App Certification Kit' feature)."
    }
    return $kitPath
}

function Test-IsElevated {
    $principal = New-Object System.Security.Principal.WindowsPrincipal([System.Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([System.Security.Principal.WindowsBuiltInRole]::Administrator)
}

function ConvertFrom-CertificationKitReport {
    <#
    .SYNOPSIS
        Reads the kit's XML report: the overall result, the kit's version and one entry per
        test with its name, result and whether it is optional.
    #>
    param([Parameter(Mandatory)] [string] $ReportPath)

    [xml] $report = Get-Content -LiteralPath $ReportPath -Raw
    $reportElement = $report.SelectSingleNode('/REPORT')
    if (-not $reportElement) {
        throw "$ReportPath is not a Windows App Certification Kit report (no REPORT element)."
    }

    $tests = @()
    foreach ($testElement in $report.SelectNodes('//TEST')) {
        $resultElement = $testElement.SelectSingleNode('RESULT')
        if (-not $resultElement) {
            throw "Test '$($testElement.GetAttribute('NAME'))' in $ReportPath has no RESULT element."
        }
        # The kit has written optional-ness both as an element and as an attribute.
        $optionalElement = $testElement.SelectSingleNode('OPTIONAL')
        $optionalText = if ($optionalElement) { $optionalElement.InnerText } else { $testElement.GetAttribute('OPTIONAL') }
        $tests += [pscustomobject]@{
            Name     = $testElement.GetAttribute('NAME')
            Result   = $resultElement.InnerText.Trim().ToUpperInvariant()
            Optional = $optionalText -match '^(?i:true)$'
        }
    }
    if ($tests.Count -eq 0) {
        throw "$ReportPath lists no tests."
    }

    return [pscustomobject]@{
        OverallResult = $reportElement.GetAttribute('OVERALL_RESULT')
        ToolVersion   = $reportElement.GetAttribute('TOOLSET_VERSION')
        Tests         = $tests
    }
}

function Format-CertificationResultSection {
    param(
        [Parameter(Mandatory)] $Result,
        [Parameter(Mandatory)] [string] $PackageFileName,
        [Parameter(Mandatory)] [string] $PackageVersion,
        [Parameter(Mandatory)] [string] $PackageSha256,
        [Parameter(Mandatory)] [datetime] $RunDate
    )

    $passed = @($Result.Tests | Where-Object { $_.Result -eq 'PASS' })
    $others = @($Result.Tests | Where-Object { $_.Result -ne 'PASS' })
    $lines = @(
        $script:KitResultsBeginMarker
        "### Run on the Store package, $($RunDate.ToString('yyyy-MM-dd'))"
        ''
        "Written by ``build/New-StorePackage.ps1``. Kit $($Result.ToolVersion), package ``$PackageFileName`` (version $PackageVersion, SHA-256 ``$PackageSha256``). The package is unsigned: the Store signs it, so the kit's signing test does not describe the file the Store publishes."
        ''
        "Overall result: **$($Result.OverallResult)**. $($Result.Tests.Count) tests: $($passed.Count) passed, $($others.Count) not passed."
    )
    if ($others.Count -gt 0) {
        $lines += ''
        $lines += '| Test | Result | Optional |'
        $lines += '|---|---|---|'
        foreach ($test in $others) {
            $lines += "| $($test.Name) | $($test.Result) | $(if ($test.Optional) { 'yes' } else { 'no' }) |"
        }
    }
    $lines += $script:KitResultsEndMarker
    return ($lines -join "`n")
}

function Update-StoreReleaseResults {
    <#
    .SYNOPSIS
        Replaces the section between the kit-run markers in docs/store-release.md with this
        run's result. The rest of the file is left as it is.
    #>
    param(
        [Parameter(Mandatory)] [string] $DocumentPath,
        [Parameter(Mandatory)] [string] $Section
    )

    $documentText = [System.IO.File]::ReadAllText($DocumentPath)
    $pattern = '(?s)' + [regex]::Escape($script:KitResultsBeginMarker) + '.*?' + [regex]::Escape($script:KitResultsEndMarker)
    if ($documentText -notmatch $pattern) {
        throw "$DocumentPath has no section between $($script:KitResultsBeginMarker) and $($script:KitResultsEndMarker) to record the result in."
    }
    $updatedText = [regex]::Replace($documentText, $pattern, { param($match) $Section })
    [System.IO.File]::WriteAllText($DocumentPath, $updatedText)
}

function Invoke-CertificationKit {
    <#
    .SYNOPSIS
        Runs the kit on one package file and returns the parsed report. Needs an elevated
        PowerShell. The report file is kept in ReportDirectory.
    #>
    param(
        [Parameter(Mandatory)] [string] $PackagePath,
        [Parameter(Mandatory)] [string] $ReportDirectory
    )

    if (-not (Test-IsElevated)) {
        throw 'The Windows App Certification Kit must be run from an elevated (administrator) PowerShell. Start one and run this script again, or pass -SkipCertificationKit to build the package only (nothing is then recorded).'
    }
    $kitPath = Find-CertificationKit
    New-Item -ItemType Directory -Path $ReportDirectory -Force | Out-Null
    $reportPath = Join-Path $ReportDirectory 'certification-kit-report.xml'
    if (Test-Path $reportPath) { Remove-Item $reportPath }

    & $kitPath reset | Out-Null
    & $kitPath test -appxpackagepath $PackagePath -reportoutputpath $reportPath
    if (-not (Test-Path $reportPath)) {
        throw "The kit finished (exit code $LASTEXITCODE) without writing a report to $reportPath."
    }
    return ConvertFrom-CertificationKitReport -ReportPath $reportPath
}
