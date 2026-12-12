# Removes the app from this PC with everything it keeps, its data included:
# the repository's Shared\installer\scripts\Remove-App.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\Shared\installer\scripts\Remove-App.ps1') -AppFile (Join-Path $PSScriptRoot '..\installer\app.psd1') @args
if (-not $?) { exit 1 }
