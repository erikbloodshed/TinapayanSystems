# Clears the app's password, for when it's been forgotten:
# the repository's Shared\installer\scripts\Reset-Password.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\Shared\installer\scripts\Reset-Password.ps1') -AppFile (Join-Path $PSScriptRoot '..\installer\app.psd1') @args
if (-not $?) { exit 1 }
