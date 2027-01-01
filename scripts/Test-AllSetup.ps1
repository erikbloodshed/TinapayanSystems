<#
.SYNOPSIS
    Tries the setup of all the business's apps for real on this PC, on test copies beside the business's: all four installed at
    once, nothing done where they're up to date, the older ones updated, and one that can't be changed stopping the rest.

.DESCRIPTION
    Run it in an administrator PowerShell, as the Windows user whose pgpass.conf has the apps' passwords, after
    scripts\Build-AllSetup.ps1, on a PC whose setup keeps the postgres password (%ProgramData%\Tinapayan\Postgres). The
    test copies are the apps' own setups' (--test-instance): Program Files\<App>-<Name>, all in the database
    tinapayan_setup<name>. That each app's setup puts back what fails or is cut short is that app's Test-Setup.ps1's to try.

    The business's installs, services and data (each app's count of updates) are read before and after: they must be as they
    were. At the end the test copies are uninstalled, and what an uninstall leaves of them is taken away: their database,
    roles, registry keys, data folders (setup's logs stay) and the Before-update backups they put in the apps' own folders.

.PARAMETER Setup
    The setup to try. Defaults to the newest artifacts\installer\TinapayanSystems-Setup-*.exe.

.PARAMETER Name
    The test copies' name. Defaults to Test.
#>
[CmdletBinding()]
param(
    [string]$Setup,
    [ValidatePattern('^[A-Za-z0-9]{1,20}$')]
    [string]$Name = 'Test'
)

$ErrorActionPreference = 'Stop'
$top = Split-Path -Parent $PSScriptRoot
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Setup changes services, the firewall and HKLM: open PowerShell as an administrator and run this again.'
}
if (-not $Setup) {
    $Setup = (Get-ChildItem (Join-Path $top 'artifacts\installer\TinapayanSystems-Setup-*.exe') | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
}
if (-not $Setup -or -not (Test-Path -LiteralPath $Setup)) { throw 'No setup to try: run scripts\Build-AllSetup.ps1 first, or give -Setup.' }
$apps = (Get-Content -LiteralPath (Join-Path $top 'installer\apps.json') -Raw | ConvertFrom-Json).apps.name
$suffix = "setup$($Name.ToLowerInvariant())"
$database = "tinapayan_$suffix"
$uninstallKeys = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
$runFolder = Join-Path $env:ProgramData 'TinapayanSetup\Run'
$psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'
$keptPass = @('Tinapayan') + $apps | ForEach-Object { Join-Path $env:ProgramData "$_\Postgres\pgpass.conf" } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $keptPass) { throw "No setup has kept this PC's postgres password (%ProgramData%\Tinapayan\Postgres): try an app's own setup first." }
$started = Get-Date

# Setup writes UTF-8.
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# The SQL goes in by psql's input: an argument loses the quotes round a name in Windows PowerShell, and in some in PowerShell 7.
function Get-Postgres([string]$Sql, [string]$In = 'postgres') {
    $env:PGPASSFILE = $keptPass
    $Sql | & $psql -h localhost -U postgres -d $In --no-password -q -At -v ON_ERROR_STOP=1 -f -
}

function Get-Shown([string]$Copy) { (Get-ItemProperty -LiteralPath "$uninstallKeys\$Copy" -ErrorAction SilentlyContinue).DisplayVersion }

# Every version the test copies show, in the apps' order.
function Get-Copies { ($apps | ForEach-Object { "$_ $(Get-Shown "$_-$Name")" }) -join ', ' }

function Get-Sections { Get-Postgres "SELECT string_agg(nspname, ',' ORDER BY nspname) FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public')" $database }

# What the business has, which no run may touch. What can't be read stops the try-out: nothing would show a change to it.
function Get-LiveApps {
    $versions = ($apps | ForEach-Object { "$_ $(Get-Shown $_)" }) -join ', '
    $services = (Get-Service Tinapayan* | Where-Object Name -NotLike "*$Name" | ForEach-Object { "$($_.Name) $($_.Status)" }) -join ', '
    $updates = if ((Get-Postgres "SELECT count(*) FROM pg_database WHERE datname = 'tinapayan'") -eq '1') {
        ($apps | ForEach-Object {
            $section = $_.Substring('Tinapayan'.Length).ToLowerInvariant()
            $there = Get-Postgres "SELECT count(*) FROM pg_tables WHERE schemaname = '$section' AND tablename = '__EFMigrationsHistory'" 'tinapayan'
            if ($LASTEXITCODE -ne 0) { throw "The business's database couldn't be read, so nothing could tell whether a run changed it." }
            $history = "$section.`"__EFMigrationsHistory`""
            if ($there -eq '1') { "$section $(Get-Postgres "SELECT count(*) FROM $history" 'tinapayan')" }
        }) -join ', '
    }
    if ($LASTEXITCODE -ne 0) { throw "The business's database couldn't be read, so nothing could tell whether a run changed it." }
    "$versions; $services; updates: $updates"
}

function Remove-Leftovers {
    $problems = @()
    $roles = $apps | ForEach-Object { $_.ToLowerInvariant() }
    foreach ($left in @($database) + ($roles | ForEach-Object { "${_}_$suffix" })) { $null = Get-Postgres "DROP DATABASE IF EXISTS `"$left`" WITH (FORCE)" }
    foreach ($left in $roles | ForEach-Object { "${_}_$suffix", "${_}_reader_$($Name.ToLowerInvariant())" }) { $null = Get-Postgres "DROP ROLE IF EXISTS `"$left`"" }
    foreach ($app in $apps) {
        # Through the hive's own handle, as setup deletes: Windows can refuse Remove-Item even for an administrator.
        $hive = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', 'Registry64')
        try { $hive.DeleteSubKeyTree("Software\$app-$Name", $false) } catch { $problems += "the key of $app-$Name`: $($_.Exception.Message)" } finally { $hive.Dispose() }
        $data = Join-Path $env:ProgramData "$app-$Name"
        $left = @(Get-ChildItem -LiteralPath $data -Force -ErrorAction SilentlyContinue | Where-Object Name -NE 'Setup') +
            @(Get-ChildItem -LiteralPath (Join-Path $data 'Setup') -Force -ErrorAction SilentlyContinue | Where-Object Name -NE 'Logs') +
            @(Get-ChildItem -LiteralPath (Join-Path $env:ProgramData "$app\Backups") -Filter "*_${suffix}_*" -File -ErrorAction SilentlyContinue | Where-Object LastWriteTime -GE $started)
        foreach ($one in $left) {
            try { Remove-Item -LiteralPath $one.FullName -Recurse -Force } catch { $problems += "$($one.FullName): $($_.Exception.Message)" }
        }
    }
    $problems
}

$results = [Collections.Generic.List[string]]::new()
function Test-That([string]$What, [bool]$Ok, [string]$Seen = '') {
    $line = "$(if ($Ok) { 'PASS' } else { 'FAIL' })  $What$(if (-not $Ok -and $Seen) { "  (saw: $Seen)" })"
    $results.Add($line)
    Write-Host $line -ForegroundColor $(if ($Ok) { 'Green' } else { 'Red' })
}

function Invoke-Setup([string[]]$Arguments) {
    & $Setup @Arguments --yes --test-instance $Name | Out-Host
    $LASTEXITCODE
}

# Setup takes an app whose entry says 1.0.0 for an older one.
function Set-Older([string[]]$Which) {
    foreach ($app in $Which) { Set-ItemProperty -LiteralPath "$uninstallKeys\$app-$Name" -Name DisplayVersion -Value '1.0.0' }
}

$there = @($apps | Where-Object { (Test-Path -LiteralPath "$uninstallKeys\$_-$Name") -or (Test-Path -LiteralPath (Join-Path $env:ProgramData "$_-$Name\Setup\journal.jsonl")) })
if ($there) { throw "A test copy is installed, or its setup didn't finish: $($there -join ', '). Uninstall it (Settings > Apps), then run this again." }
foreach ($problem in Remove-Leftovers) { Write-Warning "An earlier run's leftover couldn't be taken away: $problem" }

$live = Get-LiveApps
Write-Host "Trying $Setup as test copies named $Name. The business's: $live."

# 1. Told nothing of where the data is, it changes nothing.
$code = Invoke-Setup @()
$copies = Get-Copies
Test-That 'a first install not told where the data is ends 1603, with nothing installed' ($code -eq 1603 -and $copies -notmatch '\d') "$code $copies"

# 2. All of them, from one run.
$code = Invoke-Setup @('--this-pc')
$copies = Get-Copies
$sections = Get-Sections
$folders = @($apps | Where-Object { Test-Path -LiteralPath (Join-Path $env:ProgramFiles "$_-$Name") }).Count
Test-That 'one run installs them all' ($code -eq 0 -and $folders -eq $apps.Count -and ([regex]::Matches($copies, '1\.0\.\d+')).Count -eq $apps.Count) "$code $copies"
Test-That '... in one database, a section each' ($sections -eq 'bms,mms,rms,sms') $sections
$installed = $copies

# 3. Run again, with nothing to update.
$code = Invoke-Setup @()
$copies = Get-Copies
Test-That 'run again, it ends 0 and leaves them as they are' ($code -eq 0 -and $copies -eq $installed) "$code $copies"

# 4. The older ones alone.
Set-Older $apps[1], $apps[3]
$code = Invoke-Setup @()
$copies = Get-Copies
Test-That 'run where two are older, it brings them up to date' ($code -eq 0 -and $copies -eq $installed) "$code $copies"

# 5. One that's open can't be changed: it's left as it was, the ones after it aren't reached, the one before it stays done.
Set-Older $apps[0], $apps[1], $apps[2]
$exe = (Get-ChildItem -LiteralPath (Join-Path $env:ProgramFiles "$($apps[1])-$Name") -Filter '*.Maui.exe').FullName
$open = [IO.File]::Open($exe, 'Open', 'Read', 'Read')
try { $code = Invoke-Setup @() } finally { $open.Dispose() }
$shown = ($apps[0..2] | ForEach-Object { if ((Get-Shown "$_-$Name") -eq '1.0.0') { 'older' } else { 'updated' } }) -join ','
Test-That 'one that''s open is left as it was and stops those after it, those before it staying done' ($code -eq 1602 -and $shown -eq 'updated,older,older') "$code $shown"
$code = Invoke-Setup @('--apps', "$($apps[2]),$($apps[1])")
$copies = Get-Copies
Test-That '... and closed, a run naming the two left does them' ($code -eq 0 -and $copies -eq $installed) "$code $copies"
$runLeft = @(Get-ChildItem -LiteralPath $runFolder -Recurse -File -ErrorAction SilentlyContinue).Count
Test-That 'none of the apps'' setups is left in its Run folder' ($runLeft -eq 0) "$runLeft files"

# 6. The test copies uninstalled, each by its own setup, as Apps & features does, and what that leaves taken away.
foreach ($app in $apps) {
    if (Test-Path -LiteralPath "$uninstallKeys\$app-$Name") {
        $cached = ((Get-ItemProperty -LiteralPath "$uninstallKeys\$app-$Name").QuietUninstallString -split '"')[1]
        & $cached --uninstall --yes --test-instance $Name | Out-Host
        Test-That "$app's test copy uninstalls by itself" ($LASTEXITCODE -eq 0 -and -not (Get-Shown "$app-$Name")) "$LASTEXITCODE"
    }
}
Start-Sleep -Seconds 8
$problems = @(Remove-Leftovers)
Test-That 'what the uninstalls leave is taken away' ($problems.Count -eq 0) ($problems -join '; ')
$after = Get-LiveApps
Test-That 'the business''s apps, services and data are as they were' ($after -eq $live) $after

$failed = @($results | Where-Object { $_ -like 'FAIL*' }).Count
Write-Host "`n$($results.Count - $failed) passed, $failed failed. The logs are in $env:ProgramData\TinapayanSetup\Logs, and each app's in its test copy's Setup\Logs."
exit $(if ($failed) { 1 } else { 0 })
