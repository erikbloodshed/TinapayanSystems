<#
.SYNOPSIS
    Which apps a change reaches, and why: what scripts/Check-BeforePush.ps1 and GitHub's CI check.

.DESCRIPTION
    Compares the working copy with -Since. A change under Shared/, or to a build setting at the repository's root, reaches
    all four apps and the shared projects' own tests; one in an app's folder, that app alone; one to the root's docs, none.
    Writes an object with Name and Why for each app reached. Runs on Windows and on Linux, where CI asks it.

.PARAMETER Since
    The commit to compare with: origin/main by default, as of the last fetch.

.PARAMETER App
    Only these apps, whatever changed.

.PARAMETER All
    Every app, whatever changed.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/Get-ReachedApps.ps1 -Since HEAD~3
#>
[CmdletBinding()]
param(
    [string]$Since = 'origin/main',
    [ValidateSet('TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS', 'Shared')]
    [string[]]$App,
    [switch]$All
)

$ErrorActionPreference = 'Stop'
$top = Split-Path -Parent $PSScriptRoot
$everyApp = @('Shared', 'TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS')

if ($App -or $All) {
    foreach ($name in $(if ($All) { $everyApp } else { $App })) {
        [pscustomobject]@{ Name = $name; Why = 'asked for' }
    }
    return
}

$changed = @(& git -C $top diff --no-renames --name-only $Since --)
if ($LASTEXITCODE -ne 0) {
    throw "git couldn't compare with '$Since'."
}
$changed = @($changed + @(& git -C $top ls-files --others --exclude-standard) | Where-Object { $_ } | Sort-Object -Unique)
$reachesAll = @($changed | Where-Object {
    $_ -match '^Shared/' -or $_ -match '^(Directory\.(Build|Packages)\.(props|targets)|global\.json|\.editorconfig|\.globalconfig|BannedSymbols\.txt|NuGet\.config)$'
})
foreach ($name in $everyApp) {
    # The list of the apps the setup of them all is built from is held to them by the shared projects' tests.
    $own = @($changed | Where-Object { $_.StartsWith("$name/", [StringComparison]::Ordinal) -or ($name -eq 'Shared' -and $_ -eq 'installer/apps.json') })
    if ($reachesAll.Count -gt 0) {
        [pscustomobject]@{ Name = $name; Why = "shared: $($reachesAll[0])$(if ($reachesAll.Count -gt 1) { " and $($reachesAll.Count - 1) more" })" }
    } elseif ($own.Count -gt 0) {
        [pscustomobject]@{ Name = $name; Why = "$($own.Count) of its files changed" }
    }
}
