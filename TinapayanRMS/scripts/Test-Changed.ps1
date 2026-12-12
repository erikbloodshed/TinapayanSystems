# Runs only this app's test projects a change can reach: the repository's scripts\Test-Changed.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\scripts\Test-Changed.ps1') TinapayanRMS @args
exit $LASTEXITCODE
