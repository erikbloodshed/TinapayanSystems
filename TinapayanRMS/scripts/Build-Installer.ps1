# Builds TinapayanRMS's setup, TinapayanRMS-Setup-<version>.exe, into artifacts\installer: the repository's scripts\Build-Setup.ps1, which says
# what it takes (-Version, -Offline, -UpdatePrerequisites), for this app and its Recipe API.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\scripts\Build-Setup.ps1') TinapayanRMS -Service TinapayanRMS.RecipeApi @args
exit $LASTEXITCODE
