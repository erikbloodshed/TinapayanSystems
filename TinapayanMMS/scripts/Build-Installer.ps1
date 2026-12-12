# Builds TinapayanMMS's setup, TinapayanMMS-Setup-<version>.exe, into artifacts\installer: the repository's scripts\Build-Setup.ps1, which says
# what it takes (-Version, -Offline, -UpdatePrerequisites), for this app and MMS Server.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
$scripts = 'Setup-Database.ps1', 'Setup-Server.ps1', 'Reset-Password.ps1', 'Undo-Update.ps1'
& (Join-Path $PSScriptRoot '..\..\scripts\Build-Setup.ps1') TinapayanMMS -Service TinapayanMMS.Server -Scripts $scripts @args
exit $LASTEXITCODE
