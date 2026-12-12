<#
.SYNOPSIS
    The check before a push, for every app the commits and changes not yet pushed reach. There's no CI, so this is what
    keeps a change to Shared\ from breaking an app nobody opened.

.DESCRIPTION
    For each app, one after another: its whole solution rebuilt with warnings as errors (NuGet's vulnerability audit only
    reporting), no model change without its migration, and its whole test suite. A change under Shared\, or to a build
    setting at the repository's root, reaches all four apps and the shared projects' own tests; one in an app's folder,
    that app alone; one to the root's docs, none. It stops at the first app that fails, and says how long each took.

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
$top = Split-Path -Parent $PSScriptRoot
$everyApp = @('Shared', 'TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS' |
    Where-Object { Test-Path -LiteralPath (Join-Path $top "$_\$_.slnx") })

$why = [ordered]@{}
if ($App -or $All) {
    foreach ($name in $(if ($All) { $everyApp } else { $App })) {
        $why[$name] = 'asked for'
    }
} else {
    $changed = @(& git -C $top diff --no-renames --name-only $Since --)
    if ($LASTEXITCODE -ne 0) {
        throw "git couldn't compare with '$Since'."
    }
    $changed = @($changed + @(& git -C $top ls-files --others --exclude-standard) | Where-Object { $_ } | Sort-Object -Unique)
    $reachesAll = @($changed | Where-Object {
        $_ -match '^Shared/' -or $_ -match '^(Directory\.(Build|Packages)\.(props|targets)|global\.json|\.editorconfig|\.globalconfig|BannedSymbols\.txt|NuGet\.config)$'
    })
    foreach ($name in $everyApp) {
        $own = @($changed | Where-Object { $_.StartsWith("$name/", [StringComparison]::Ordinal) })
        if ($reachesAll.Count -gt 0) {
            $why[$name] = "shared: $($reachesAll[0])$(if ($reachesAll.Count -gt 1) { " and $($reachesAll.Count - 1) more" })"
        } elseif ($own.Count -gt 0) {
            $why[$name] = "$($own.Count) of its files changed"
        }
    }
}

if ($why.Count -eq 0) {
    Write-Output "Nothing changed since $Since reaches an app, so there's nothing to check."
    return
}
foreach ($name in $why.Keys) {
    Write-Output ('  {0,-14} {1}' -f $name, $why[$name])
}
if ($List) {
    return
}

function Stop-Failed([string]$Name, [string]$What) {
    Write-Output ''
    Write-Output "$Name failed: $What."
    exit 1
}

foreach ($name in $why.Keys) {
    $folder = Join-Path $top $name
    $solution = Join-Path $folder "$name.slnx"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Write-Output ''
    Write-Output "== $name"
    Push-Location $folder
    try {
        & dotnet build $solution --no-incremental -warnaserror '-warnnotaserror:NU1900,NU1901,NU1902,NU1903,NU1904' --nologo -v quiet
        if ($LASTEXITCODE -ne 0) {
            Stop-Failed $name 'the build, with warnings as errors'
        }
        if (Test-Path -LiteralPath (Join-Path $folder '.config\dotnet-ef.json')) {
            & dotnet ef migrations has-pending-model-changes --no-build
            if ($LASTEXITCODE -ne 0) {
                Stop-Failed $name 'a model change has no migration'
            }
        }
        & dotnet test --solution $solution --no-build
        if ($LASTEXITCODE -ne 0) {
            Stop-Failed $name 'its tests'
        }
    } finally {
        Pop-Location
    }
    Write-Output "$name passed, in $([int]$clock.Elapsed.TotalMinutes) min."
}
Write-Output ''
Write-Output 'Every app checked passed.'
