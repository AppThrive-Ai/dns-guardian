<#
.SYNOPSIS
    Sends one package to the Microsoft Store as an update of DNS Guardian, through the
    documented Microsoft Store submission API, and stops once certification has started.

.DESCRIPTION
    Steps, each one documented call:
      1. Read the app. Refuse if a submission is already pending: it is somebody's work in
         progress, and the API would refuse a second one.
      2. Create a submission (the Store copies the last published one).
      3. Update it: the package replaces the old one; the description, features, release
         notes, notes for certification and ten captioned screenshots come from
         docs/store/submission.json; publish mode is Manual.
      4. Upload the ZIP of the package and screenshots to the address the Store gave.
      5. Commit, then poll the status until certification has started.
    With -DryRun it does steps 1 to 4, keeps the draft for -DryRunHoldMinutes so that it can be
    looked at in Partner Center, then deletes it and does not commit. A draft that
    was created is also deleted when any step before the commit fails, so a failed run never
    leaves a pending submission behind.

    It makes no other call. It needs STORE_ACCESS_TOKEN in the environment (the workflow
    obtains it with Get-StoreAccessToken); it takes no secret as a parameter.

    Publishing stays a person's click in Partner Center ("Publish now") because the publish
    mode is Manual and the API has no call for it.

.PARAMETER PackagePath
    The unsigned Store .msix built by build/New-StorePackage.ps1.

.PARAMETER ApplicationId
    The Store ID of the app.

.PARAMETER ContentPath
    The file with the listing text and screenshots, docs/store/submission.json by default.

.PARAMETER DryRun
    Does everything except the commit, keeps the draft for DryRunHoldMinutes, then deletes it.

.PARAMETER DryRunHoldMinutes
    How long a dry run's draft stays for a look in Partner Center. The access token lives 60
    minutes, and the upload and the delete come on top of this wait.

.PARAMETER PollMinutes
    How long to wait for certification to start. The access token lives 60 minutes.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PackagePath,
    [ValidatePattern('^[0-9A-Z]{12}$')] [string] $ApplicationId = '9PCCX9SJX4HS',
    [string] $ContentPath = (Join-Path $PSScriptRoot '..\docs\store\submission.json'),
    [switch] $DryRun,
    [ValidateRange(0, 30)] [int] $DryRunHoldMinutes = 15,
    [ValidateRange(1, 50)] [int] $PollMinutes = 40
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'StoreSubmission.ps1')

$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Invoke-StoreUpdate -PackagePath $PackagePath -ApplicationId $ApplicationId -ContentPath $ContentPath `
    -RepositoryRoot $repositoryRoot -DryRun:$DryRun -DryRunHoldMinutes $DryRunHoldMinutes -PollMinutes $PollMinutes
