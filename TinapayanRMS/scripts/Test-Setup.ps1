<#
.SYNOPSIS
    Tries setup for real on this PC (docs/adr/0023), on a test copy of TinapayanRMS beside the shop's: failures and power
    cuts at points across an install with the Recipe API, the install, a repair failing and one done, and an uninstall,
    checking each time.

.DESCRIPTION
    Run it in an administrator PowerShell, as the Windows user whose pgpass.conf has the tinapayanrms role's password,
    after scripts\Build-Installer.ps1: it uses the newest artifacts\installer\TinapayanRMS-Setup-*.exe, or -Setup. The
    test copy is setup's --test-instance: Program Files\TinapayanRMS-<Name>, the Recipe API's service
    TinapayanRMSRecipeApi<Name> on port 5297, reading as tinapayanrms_reader_<name>, the database tinapayanrms_setup<name>,
    its own registry key, Apps & features entry, firewall rule, data folder and recovery task.

    After each run it reads what the test copy has (its service, folders, registry key, entry, firewall rule, database,
    recovery task) and compares it with what it should be: nothing, after a failure or a power cut put back; all of it,
    after the install. The shop's Recipe API (its service and the status /status answers with) is read before and after:
    it must be as it was. Neither key is ever printed.

    Setup keeps the postgres password for this PC (%ProgramData%\TinapayanRMS\Postgres): where it isn't kept yet, it's
    taken from this Windows user's own pgpass.conf and given to setup (setup keeps it out of its log). At the end the test
    copy is uninstalled, and what an uninstall leaves (its database, its reader role, its data folder) taken away; setup's
    logs stay, in %ProgramData%\TinapayanRMS-<Name>\Setup\Logs.

.PARAMETER Setup
    The setup to try. Defaults to the newest artifacts\installer\TinapayanRMS-Setup-*.exe.

.PARAMETER Name
    The test copy's name. Defaults to Test.
#>
[CmdletBinding()]
param(
    [string]$Setup,
    [ValidatePattern('^[A-Za-z0-9]{1,20}$')]
    [string]$Name = 'Test'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Setup changes services, the firewall and HKLM: open PowerShell as an administrator and run this again.'
}
if (-not $Setup) {
    $Setup = (Get-ChildItem (Join-Path $repo 'artifacts\installer\TinapayanRMS-Setup-*.exe') | Where-Object Name -NotLike '*-Offline.exe' |
        Sort-Object LastWriteTime | Select-Object -Last 1).FullName
}
if (-not $Setup -or -not (Test-Path -LiteralPath $Setup)) { throw 'No setup to try: run scripts\Build-Installer.ps1 first, or give -Setup.' }
$version = (Split-Path -Leaf $Setup) -replace '^TinapayanRMS-Setup-(.+)\.exe$', '$1'

$service = "TinapayanRMSRecipeApi$Name"
$folder = Join-Path $env:ProgramFiles "TinapayanRMS-$Name"
$data = Join-Path $env:ProgramData "TinapayanRMS-$Name"
$key = "HKLM:\Software\TinapayanRMS-$Name"
$entry = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TinapayanRMS-$Name"
$database = "tinapayanrms_setup$($Name.ToLowerInvariant())"
$reader = "tinapayanrms_reader_$($Name.ToLowerInvariant())"
$psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'
$ownPass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'

# The version a Recipe API answers /status with, its key read from its settings here and never shown.
function Get-Answer([int]$Port, [string]$DataFolder) {
    try {
        $apiKey = (Get-Content -LiteralPath (Join-Path $DataFolder 'recipeapi.json') -Raw | ConvertFrom-Json).RecipeApi.Key
        $answer = Invoke-RestMethod "http://localhost:$Port/api/v1/status" -Headers @{ 'X-Api-Key' = $apiKey } -TimeoutSec 5
        if ($answer.version) { $answer.version } else { 'an earlier version, which says none' }
    }
    catch { 'no answer' }
}

# The shop's Recipe API, which no run may touch.
function Get-Shop {
    "service $((Get-Service TinapayanRMSRecipeApi -ErrorAction SilentlyContinue).Status), answers $(Get-Answer 5290 (Join-Path $env:ProgramData 'TinapayanRMS\RecipeApi'))"
}

function Invoke-Psql([string]$Sql) {
    $env:PGPASSFILE = $ownPass
    & $psql -h localhost -U tinapayanrms -d postgres --no-password -At -c $Sql
}

# Whether the test copy's recovery task is there. schtasks says on its error output when it isn't, which Windows
# PowerShell, with errors set to stop, takes for a failure of the script's own once redirected: read with errors let
# through here, by its exit code alone.
function Test-RecoveryTask {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        schtasks.exe /Query /TN "TinapayanRMS-$Name setup recovery" *> $null
        $LASTEXITCODE -eq 0
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

# What the test copy has on this PC, in one line.
function Get-TestCopy {
    $rules = @(Get-NetFirewallRule -DisplayName "TinapayanRMS ($Name) Recipe API" -ErrorAction SilentlyContinue).Count
    $hasDatabase = (Invoke-Psql "SELECT count(*) FROM pg_database WHERE datname = '$database'") -eq '1'
    $task = Test-RecoveryTask
    "service:$([bool](Get-Service $service -ErrorAction SilentlyContinue)) folder:$(Test-Path $folder) staged:$(Test-Path "$folder.new") aside:$(Test-Path "$folder.rollback") " +
    "key:$(Test-Path $key) entry:$(Test-Path $entry) rules:$rules database:$hasDatabase task:$task"
}

$results = [Collections.Generic.List[string]]::new()
function Test-That([string]$What, [bool]$Ok, [string]$Seen = '') {
    $line = "$(if ($Ok) { 'PASS' } else { 'FAIL' })  $What$(if (-not $Ok -and $Seen) { "  (saw: $Seen)" })"
    $results.Add($line)
    Write-Host $line -ForegroundColor $(if ($Ok) { 'Green' } else { 'Red' })
}

# Setup run as IT runs it, what it says shown and kept ($said) for the checks; its exit code returned. It writes UTF-8.
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$said = @()
function Invoke-Setup([string[]]$Arguments) {
    $lines = @(& $Setup @Arguments --yes --test-instance $Name)
    $code = $LASTEXITCODE
    $lines | Out-Host
    $script:said = $lines
    $code
}

# Whether the last run got to the point it was made to fail or stop dead at: an exit code alone doesn't say, as setup
# also ends with 1603 when it refuses the PC before it changes anything. A refusal stops the script, saying why, as
# nothing after it could be tried either.
function Test-Reached([string]$Point, [string]$How) {
    $text = $said -join "`n"
    if ($text.Contains("made to $How at `"$Point`"")) { return $true }
    $refused = @($said | Where-Object { $_ -like '==>*' }) -join ' '
    if ($text.Contains('Nothing was changed')) {
        throw "Setup refused this PC before it changed anything, so nothing could be tried: $refused"
    }
    $false
}

# The postgres password, given where setup doesn't keep it yet; kept out of this script's output.
$given = @()
if (-not (Test-Path (Join-Path $env:ProgramData 'TinapayanRMS\Postgres\pgpass.conf'))) {
    $line = Get-Content -LiteralPath $ownPass -ErrorAction SilentlyContinue | Where-Object { $_ -match '^(localhost|\*):(5432|\*):\*:postgres:(.+)$' } | Select-Object -First 1
    if (-not $line) { throw "Neither setup's kept postgres password nor a postgres line in ${ownPass}: give setup the password once by hand." }
    $null = $line -match '^(localhost|\*):(5432|\*):\*:postgres:(.+)$'
    $given = @('--postgres-password', ($Matches[3] -replace '\\(.)', '$1'))
}
$install = @('--database', $database, '--recipe-api') + $given

$shop = Get-Shop
$nothing = Get-TestCopy
Write-Host "Trying $Setup as the test copy TinapayanRMS-$Name. The shop's Recipe API: $shop."
Test-That 'the test copy isn''t there to begin with' ($nothing -eq 'service:False folder:False staged:False aside:False key:False entry:False rules:0 database:False task:False') $nothing

# 1. An install failing at points across it, each put back.
foreach ($point in 'reader role', 'settings written', 'swap in', 'registry DatabaseName', 'service started', 'recipe api answered') {
    $code = Invoke-Setup ($install + @('--fail-after', $point))
    Test-That "an install failing at '$point' gets there and ends 1603" ((Test-Reached $point 'fail') -and $code -eq 1603) "$code"
    $left = Get-TestCopy
    Test-That "... and leaves nothing" ($left -eq $nothing) $left
}

# 2. Power cuts: setup stopped dead, the next setup (as Windows would start it) putting it back.
foreach ($point in 'settings written', 'swap aside', 'service started') {
    $null = Invoke-Setup ($install + @('--fail-after', $point, '--crash'))
    Test-That "a power cut at '$point' gets there and leaves a recovery task" ((Test-Reached $point 'stop dead') -and (Get-TestCopy) -match 'task:True') (Get-TestCopy)
    $code = Invoke-Setup @('--recover')
    $left = Get-TestCopy
    Test-That "... which puts everything back" ($code -eq 0 -and $left -eq $nothing) "$code $left"
}

# 3. The install, a repair failing and put back, a repair done.
$code = Invoke-Setup $install
$installed = Get-TestCopy
$testData = Join-Path $data 'RecipeApi'
Test-That 'the install ends 0' ($code -eq 0) "$code"
Test-That '... with everything there and no recovery task' ($installed -eq 'service:True folder:True staged:False aside:False key:True entry:True rules:1 database:True task:False') $installed
Test-That "... and the test copy's Recipe API answers as $version" ((Get-Answer 5297 $testData) -eq $version) (Get-Answer 5297 $testData)
$code = Invoke-Setup @('--repair', '--fail-after', 'service started')
Test-That 'a repair failing gets there, ends 1603 and leaves the install as it was, answering' ((Test-Reached 'service started' 'fail') -and $code -eq 1603 -and (Get-TestCopy) -eq $installed -and (Get-Answer 5297 $testData) -eq $version) "$code $(Get-TestCopy) $(Get-Answer 5297 $testData)"
$code = Invoke-Setup @('--repair')
Test-That 'a repair ends 0, answering' ($code -eq 0 -and (Get-Answer 5297 $testData) -eq $version) "$code $(Get-Answer 5297 $testData)"

# 4. The uninstall, as Apps & features runs it: the data stays.
if (Test-Path -LiteralPath $entry) {
    $quiet = (Get-ItemProperty -LiteralPath $entry).QuietUninstallString
    $cached = ($quiet -split '"')[1]
    & $cached --uninstall --yes --test-instance $Name | Out-Host
    $code = $LASTEXITCODE
    $left = Get-TestCopy
    Test-That 'the uninstall ends 0 and leaves the data alone' ($code -eq 0 -and $left -eq 'service:False folder:False staged:False aside:False key:True entry:False rules:0 database:True task:False') "$code $left"
}
else {
    Test-That 'the uninstall runs from Apps & features'' entry' $false 'there''s no entry: the install didn''t happen'
}

# The shop's Recipe API, as it was.
$after = Get-Shop
Test-That 'the shop''s Recipe API is as it was' ($after -eq $shop) $after

# What the uninstall leaves, as it leaves the shop's data: taken away, for a test copy. Its reader role goes as postgres,
# with the password setup keeps.
Invoke-Psql "DROP DATABASE IF EXISTS `"$database`" WITH (FORCE)" | Out-Null
$env:PGPASSFILE = Join-Path $env:ProgramData 'TinapayanRMS\Postgres\pgpass.conf'
& $psql -h localhost -U postgres -d postgres --no-password -c "DROP ROLE IF EXISTS `"$reader`"" | Out-Null
foreach ($left in 'RecipeApi', 'Setup\Rollback') {
    Remove-Item -LiteralPath (Join-Path $data $left) -Recurse -Force -ErrorAction SilentlyContinue
}
Remove-Item -LiteralPath $key -Recurse -Force -ErrorAction SilentlyContinue

$failed = @($results | Where-Object { $_ -like 'FAIL*' }).Count
Write-Host "`n$($results.Count - $failed) passed, $failed failed. Setup's logs are in $data\Setup\Logs."
exit $(if ($failed) { 1 } else { 0 })
