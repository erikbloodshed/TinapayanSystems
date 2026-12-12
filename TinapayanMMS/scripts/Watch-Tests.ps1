# Reruns one of this app's test projects on each save, by hot reload: the repository's scripts\Watch-Tests.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\scripts\Watch-Tests.ps1') TinapayanMMS @args
exit $LASTEXITCODE
