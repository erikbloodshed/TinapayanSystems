# Runs this app's window under dotnet watch, a screen's change shown as it's saved, by hot reload: the repository's scripts\Watch-App.ps1, which says what it takes, for this app.
# A script that stops on an error has to end as a failure here too, not as the 0 of one that ran.
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot '..\..\scripts\Watch-App.ps1') TinapayanSMS @args
exit $LASTEXITCODE
