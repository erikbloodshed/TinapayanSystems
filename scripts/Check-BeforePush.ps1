<#
.SYNOPSIS
    The whole check on the PC, for every app the commits and changes not yet pushed reach: what keeps a change to Shared\
    from breaking an app nobody opened. GitHub's CI makes the same check after the push (docs/adr/0009-ci-in-parallel.md).

.DESCRIPTION
    For each app, one after another (scripts\Check-App.ps1): its whole solution rebuilt with warnings as errors (NuGet's
    vulnerability audit only reporting), no model change without its migration, and its whole test suite. Which apps a
    change reaches is scripts\Get-ReachedApps.ps1's to say: one under Shared\, or to a build setting at the repository's
    root, reaches all four apps and the shared projects' own tests; one in an app's folder, that app alone; one to the
    root's docs, none. It stops at the first app that fails, and says how long each took.

.PARAMETER App
    Only these apps, whatever changed.

.PARAMETER Since
    What to compare with: origin/main by default, as of the last fetch.

.PARAMETER All
    Every app, whatever changed.

.PARAMETER List
    Say which apps would be checked and why, and check nothing.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/Check-BeforePush.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS', 'Shared')]
    [string[]]$App,
    [string]$Since = 'origin/main',
    [switch]$All,
    [switch]$List
)

$ErrorActionPreference = 'Stop'
$ask = if ($All) { @{ All = $true } } elseif ($App) { @{ App = $App } } else { @{ Since = $Since } }
$reached = @(& (Join-Path $PSScriptRoot 'Get-ReachedApps.ps1') @ask)

if ($reached.Count -eq 0) {
    Write-Output "Nothing changed since $Since reaches an app, so there's nothing to check."
    return
}
foreach ($one in $reached) {
    Write-Output ('  {0,-14} {1}' -f $one.Name, $one.Why)
}
if ($List) {
    return
}

foreach ($one in $reached) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Write-Output ''
    Write-Output "== $($one.Name)"
    & (Join-Path $PSScriptRoot 'Check-App.ps1') $one.Name
    if ($LASTEXITCODE -ne 0) {
        exit 1
    }
    Write-Output "$($one.Name) passed, in $([int]$clock.Elapsed.TotalMinutes) min."
}
Write-Output ''
Write-Output 'Every app checked passed.'
