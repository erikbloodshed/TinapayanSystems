<#
.SYNOPSIS
    The check on the PC before a push: the tests the commits and changes not yet pushed can affect, in every app they
    reach. GitHub makes the whole check of each after it (docs/adr/0010-a-quick-check-before-a-push.md).

.DESCRIPTION
    Which apps a change reaches is scripts\Get-ReachedApps.ps1's to say: one under Shared\, or to a build setting at the
    repository's root, reaches all four apps and the shared projects' own tests; one in an app's folder, that app alone;
    one to the root's docs, none. In each, one after another, scripts\Test-Changed.ps1 runs the test projects the change
    can reach; one that passed on these same changes isn't run again.

    What only GitHub checks then: the whole solution built with warnings as errors, a model change with no migration, and
    the test projects the change can't reach. -Full checks all that here too, rebuilding each app (scripts\Check-App.ps1).

    It stops at the first app that fails, and says how long each took.

.PARAMETER App
    Only these apps, whatever changed.

.PARAMETER Since
    What to compare with: origin/main by default, as of the last fetch.

.PARAMETER All
    Every app, whatever changed: with -Full, its whole check; without, what the changes can affect in it.

.PARAMETER Full
    The whole check GitHub makes, here: before a large change, or with no network to see GitHub's answer on.

.PARAMETER List
    Say which apps would be checked and why, and check nothing.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/Check-BeforePush.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/Check-BeforePush.ps1 -Full
#>
[CmdletBinding()]
param(
    [ValidateSet('TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS', 'Shared')]
    [string[]]$App,
    [string]$Since = 'origin/main',
    [switch]$All,
    [switch]$Full,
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
    if ($Full) {
        & (Join-Path $PSScriptRoot 'Check-App.ps1') $one.Name
    } else {
        & (Join-Path $PSScriptRoot 'Test-Changed.ps1') $one.Name -Since $Since
    }
    if ($LASTEXITCODE -ne 0) {
        Write-Output ''
        Write-Output "$($one.Name) failed: nothing after it was checked."
        exit 1
    }
    Write-Output "$($one.Name) passed, in $([int]$clock.Elapsed.TotalMinutes) min."
}
Write-Output ''
Write-Output $(if ($Full) { 'Every app checked passed.' } else { 'What the changes can affect passed. GitHub checks the rest after the push.' })
