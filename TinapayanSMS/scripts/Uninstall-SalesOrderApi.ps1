# Removes the app's API from this PC, with its key:
# the repository's Shared\installer\scripts\Uninstall-Api.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\Shared\installer\scripts\Uninstall-Api.ps1') -AppFile (Join-Path $PSScriptRoot '..\installer\app.psd1') @args
if (-not $?) { exit 1 }
