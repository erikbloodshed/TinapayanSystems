# Sets PostgreSQL up for the app on a new PC, or for another Windows user, and restores a backup onto it:
# the repository's Shared\installer\scripts\Setup-Database.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\Shared\installer\scripts\Setup-Database.ps1') -AppFile (Join-Path $PSScriptRoot '..\installer\app.psd1') @args
if (-not $?) { exit 1 }
