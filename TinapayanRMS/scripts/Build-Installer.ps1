# Builds TinapayanRMS's setup, TinapayanRMS-Setup-<version>.exe, into artifacts\installer: the repository's scripts\Build-Setup.ps1, which says
# what it takes (-Version, -Offline, -UpdatePrerequisites), for this app and its Recipe API.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
$scripts = 'Setup-Database.ps1', 'New-DatabaseReader.ps1', 'Setup-RecipeApi.ps1', 'Reset-Password.ps1', 'Undo-Update.ps1',
    'Uninstall-RecipeApi.ps1', 'Remove-TinapayanRMS.ps1'
& (Join-Path $PSScriptRoot '..\..\scripts\Build-Setup.ps1') TinapayanRMS -Service TinapayanRMS.RecipeApi -Scripts $scripts @args
exit $LASTEXITCODE
