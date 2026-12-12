# Sets up the app's API's Windows service on this PC by hand:
# the repository's Shared\installer\scripts\Setup-Api.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\Shared\installer\scripts\Setup-Api.ps1') -AppFile (Join-Path $PSScriptRoot '..\installer\app.psd1') @args
if (-not $?) { exit 1 }
