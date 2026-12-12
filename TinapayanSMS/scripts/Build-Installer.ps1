# Builds TinapayanSMS's setup, TinapayanSMS-Setup-<version>.exe, into artifacts\installer: the repository's scripts\Build-Setup.ps1, which says
# what it takes (-Version, -Offline, -UpdatePrerequisites), for this app and its Sales Order API.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\scripts\Build-Setup.ps1') TinapayanSMS -Service TinapayanSMS.SalesOrderApi @args
exit $LASTEXITCODE
