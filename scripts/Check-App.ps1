<#
.SYNOPSIS
    The whole check of one app: no build warning, no model change without its migration, every test passing. GitHub's
    CI runs it in two parts side by side, and scripts/Check-BeforePush.ps1 -Full on the PC for each app reached.

.DESCRIPTION
    Only the app's window, and the tests that read it, need the MAUI workload, which takes minutes to install on a new
    machine. So the check comes apart there, and the two parts together are the whole:

    - Window: the whole solution built with warnings as errors, and the test projects that read the window's assembly.
    - Tests:  every other test project built, with warnings as errors, and run, and the missing-migration check. It needs
      no workload.

    NuGet's vulnerability audit only reports. It ends with 1 at the first thing that fails.

.PARAMETER App
    The app's folder, or Shared for the shared projects' own tests.

.PARAMETER Part
    Window, Tests, or All (the default): the whole check in one build.

.PARAMETER BinaryLog
    Where to write the build's binary log. None by default.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/Check-App.ps1 TinapayanBMS -Part Tests
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS', 'Shared')]
    [string]$App,
    [ValidateSet('All', 'Window', 'Tests')]
    [string]$Part = 'All',
    [string]$BinaryLog
)

$ErrorActionPreference = 'Stop'
$folder = Join-Path (Split-Path -Parent $PSScriptRoot) $App
$solution = Join-Path $folder "$App.slnx"

function Stop-Failed([string]$What) {
    Write-Output ''
    Write-Output "$App failed: $What."
    exit 1
}

# A solution filter holding only these projects, so one dotnet command builds or runs them together.
function New-Filter([IO.FileInfo[]]$Projects, [string]$Name) {
    $filter = Join-Path ([IO.Path]::GetTempPath()) "$App.Check-App.$Name.slnf"
    $content = [ordered]@{
        path     = $solution
        projects = @($Projects | ForEach-Object { $_.FullName.Substring($folder.Length + 1) })
    }
    ConvertTo-Json @{ solution = $content } -Depth 3 | Set-Content -LiteralPath $filter -Encoding UTF8
    $filter
}

$build = $solution
$test = $solution
if ($Part -ne 'All') {
    $projects = @(Get-ChildItem -Path (Join-Path $folder 'tests/*/*.Tests.csproj'))
    $readsWindow = @($projects | Where-Object {
        (Get-Content -LiteralPath $_.FullName -Raw) -match '<ProjectReference [^>]*(\.Maui|Tinapayan\.Shared\.Windows)\.csproj'
    })
    $others = @($projects | Where-Object { $readsWindow.FullName -notcontains $_.FullName })
    if ($Part -eq 'Window') {
        $test = if ($readsWindow.Count -gt 0) { New-Filter $readsWindow 'Window' }
    } else {
        $build = $test = New-Filter $others 'Tests'
    }
}

Push-Location $folder
try {
    $arguments = @('--no-incremental', '-warnaserror', '-warnnotaserror:NU1900,NU1901,NU1902,NU1903,NU1904', '--nologo', '-v', 'quiet')
    if ($BinaryLog) {
        $arguments += "-bl:$BinaryLog"
    }
    & dotnet build $build @arguments
    if ($LASTEXITCODE -ne 0) {
        Stop-Failed 'the build, with warnings as errors'
    }
    if ($Part -ne 'Window' -and (Test-Path -LiteralPath (Join-Path $folder '.config/dotnet-ef.json'))) {
        & dotnet ef migrations has-pending-model-changes --no-build
        if ($LASTEXITCODE -ne 0) {
            Stop-Failed 'a model change has no migration'
        }
    }
    if ($test) {
        & dotnet test --solution $test --no-build
        if ($LASTEXITCODE -ne 0) {
            Stop-Failed 'its tests'
        }
    }
} finally {
    Pop-Location
}
