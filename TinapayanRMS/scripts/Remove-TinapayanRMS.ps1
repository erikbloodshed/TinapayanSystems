<#
.SYNOPSIS
    Removes TinapayanRMS from this PC with everything it keeps: the app, its database, that database's backups, the Recipe
    API's settings and every Windows user's view state and log. Run it in an administrator PowerShell. Nothing of it can
    be brought back afterwards but from a backup kept somewhere else.

.DESCRIPTION
    For a trial install that's done with, or a PC that's leaving the shop. An uninstall alone keeps all of the data, so
    nothing is lost by updating or reinstalling; this is the one way that deletes it. After it lists what it would delete
    and you type the database's name to agree (or -Force), it:

    - uninstalls TinapayanRMS, the Recipe API's service with it: by setup's own copy, as Apps & features would, or for an
      install from before setup, the MSI's, found by its upgrade code. This script is one of the files it removes from
      Program Files\TinapayanRMS\Scripts: PowerShell has read it already, so it carries on;
    - drops the database, and the copies a restore, a backup's weekly proof, Undo-Update.ps1 or setup can leave beside
      it (<name>_rms_restoring, <name>_replaced, <name>_rms_proving, <name>_before_undo_<date>_<time>,
      <name>_setup_<date>_<time>), after closing it as a restore does. Of tinapayan, the database the shop's apps share
      (the repository's docs/adr/0004), it drops TinapayanRMS's section alone, rms, and what's beside it
      (rms_before_undo_<date>_<time>), and the database TinapayanRMS had to itself before, tinapayanrms, if its data was
      moved from there and it was kept read-only: the other apps' data, and the shared database itself, stay;
    - deletes that database's backups from %ProgramData%\TinapayanRMS\Backups (<name>_<date>_<time>_<kind>.backup, or
      tinapayan_rms_<date>_<time>_<kind>.backup, and a .partial one): another database's, such as a developer's on the same PC, stay;
    - deletes the Recipe API's settings, key and log (%ProgramData%\TinapayanRMS\RecipeApi), setup's logs
      (%ProgramData%\TinapayanRMS\Setup), and HKLM\Software\TinapayanRMS if the uninstall left it;
    - deletes each Windows user's %LocalAppData%\TinapayanRMS\Maui (the lists' view state, the log, the web view's folder).

    It leaves PostgreSQL's roles (tinapayanrms, tinapayanrms_reader) and each user's pgpass.conf, which another database
    of the app can use, the postgres password setup keeps for this PC's administrators (%ProgramData%\TinapayanRMS\
    Postgres), which stays with PostgreSQL, and the copies of backups in an Also Copy To folder, which can be anywhere.

.PARAMETER Database
    The database to delete, named in full: there's no default, so a database isn't deleted by leaving a name out. Without
    it, the script says which one this PC's TinapayanRMS was installed with.

.PARAMETER User
    The role that owns the database, the app's own. Its password is in this user's pgpass.conf.

.PARAMETER Force
    Delete without asking.
#>
[CmdletBinding()]
param(
    [string]$Database,
    [string]$User = 'tinapayanrms',
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$BackupsFolder = (Join-Path $env:ProgramData 'TinapayanRMS\Backups'),
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# The upgrade code of TinapayanRMS's MSI, which installed the versions before setup (docs/adr/0023).
$upgradeCode = '{4E4A8926-1F88-40FF-A780-B8EC774B5CE3}'
$setupEntryKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TinapayanRMS'
$setupData = Join-Path $env:ProgramData 'TinapayanRMS\Setup'
$registryKey = 'HKLM:\Software\TinapayanRMS'
$recipeApiData = Join-Path $env:ProgramData 'TinapayanRMS\RecipeApi'

# Where the database is on another PC (setup's "uses another PC's"), nothing here holds the data.
$holder = (Get-ItemProperty -LiteralPath 'HKLM:\Software\TinapayanRMS' -Name DatabaseServer -ErrorAction SilentlyContinue).DatabaseServer
if ($holder -and $Server -eq 'localhost') {
    throw "TinapayanRMS's database is on ${holder}: to delete the data, run this there. To take the app off this PC, uninstall it in Settings > Apps."
}

$installedName = (Get-ItemProperty -LiteralPath $registryKey -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName
if (-not $Database) {
    $hint = if ($installedName) { " This PC's TinapayanRMS was installed with the database $installedName." } else { '' }
    throw "Name the database to delete with -Database.$hint"
}
if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $User -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
# The app installed here uses another database: uninstalling it and deleting its Recipe API's settings would take what
# goes with that one, so this stops. With the app uninstalled, there's no name to compare, and any database can go.
if ($installedName -and $installedName -cne $Database) {
    throw "This PC's TinapayanRMS uses the database $installedName, not $Database. To remove it, run this with -Database $installedName; to delete $Database by itself, uninstall TinapayanRMS first."
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw 'Removing TinapayanRMS needs an administrator: open PowerShell as an administrator and run this again.'
}

$psql = Join-Path $PostgresBin 'psql.exe'
if (-not (Test-Path -LiteralPath $psql)) { throw "$psql isn't there. Pass -PostgresBin with PostgreSQL 19's bin folder." }

# A command line tool run with what it writes kept: Windows PowerShell turns a native tool's error output into errors.
function Invoke-Tool([string]$File, [string[]]$Arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = @(& $File @Arguments 2>&1 | ForEach-Object { "$_" })
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }
    [pscustomobject]@{ ExitCode = $exitCode; Output = $output }
}

# A statement on the server's maintenance database (postgres), as the app's role. --no-password, so a missing pgpass.conf
# line fails at once rather than waiting at a prompt.
function Invoke-Sql([string]$Sql, [string]$In = 'postgres') {
    $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', $User, '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-c', $Sql)
    if ($run.ExitCode -ne 0) { throw "psql failed: $($run.Output -join ' ')" }
    $run.Output
}

# Everyone out of the database, kept out, as Undo-Update.ps1 and the app's restore do: the app's role's own connections
# ended, another role's (the Recipe API's reader) waited for, for up to 30 seconds.
function Close-Database([string]$Name) {
    Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS false" | Out-Null
    $giveUpAt = (Get-Date).AddSeconds(30)
    while ($true) {
        $left = (Invoke-Sql ("SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user) FROM pg_stat_activity " +
            "WHERE datname = '$Name' AND pid <> pg_backend_pid() AND backend_type = 'client backend'")) -split '\|' | Select-Object -First 1
        if ($left -eq '0') { return }
        if ((Get-Date) -gt $giveUpAt) {
            Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS true" | Out-Null
            throw "Something else kept using $Name, so it wasn't dropped. Close it (the Recipe API, pgAdmin, TinapayanRMS on another PC), then run this again."
        }
        Start-Sleep -Milliseconds 500
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# What there is to delete.

$installer = New-Object -ComObject WindowsInstaller.Installer
$products = @($installer.RelatedProducts($upgradeCode))
# Setup's install: its entry in Apps & features, which setup marks as its own.
$setupEntry = Get-ItemProperty -LiteralPath $setupEntryKey -ErrorAction SilentlyContinue
if (-not ($setupEntry -and $setupEntry.PSObject.Properties['TinapayanRMSSetup'])) { $setupEntry = $null }

# In the database the shop's apps share, what goes is this app's section of it, and the database its data was moved from.
$shared = $Database -eq 'tinapayan'
$sections = @()
$left = @()
$beside = "((_rms)?_restoring|_replaced|(_rms)?_proving|_(before_undo|setup)_[0-9]{8}_[0-9]{6})"
if ($shared) {
    $databases = @(Invoke-Sql "SELECT datname FROM pg_database WHERE datname ~ '^tinapayan_rms_(restoring|proving)$' ORDER BY datname" | Where-Object { $_ })
    # The database the data was moved from and the copies beside it, unless it's one somebody still saves in.
    $earlier = @(Invoke-Sql "SELECT datname FROM pg_database WHERE datname = 'tinapayanrms' OR datname ~ '^tinapayanrms$beside$' ORDER BY datname" | Where-Object { $_ })
    $inUse = (Invoke-Sql ("SELECT count(*) FROM pg_database d WHERE datname = 'tinapayanrms' AND NOT EXISTS " +
        "(SELECT FROM pg_db_role_setting WHERE setdatabase = d.oid AND setrole = 0 AND 'default_transaction_read_only=on' = ANY (setconfig))")) -eq '1'
    if ($inUse) { $left = $earlier } else { $databases += $earlier }
    if ((Invoke-Sql "SELECT count(*) FROM pg_database WHERE datname = '$Database'") -eq '1') {
        $sections = @(Invoke-Sql "SELECT nspname FROM pg_namespace WHERE nspname ~ '^rms(_restoring|_replaced|_undone|_before_undo_[0-9]{8}_[0-9]{6})?$' ORDER BY nspname" -In $Database | Where-Object { $_ })
    }
}
else {
    $databases = @(Invoke-Sql "SELECT datname FROM pg_database WHERE datname = '$Database' OR datname ~ '^$Database$beside$' ORDER BY datname" | Where-Object { $_ })

    # Another app's section of the database (the repository's docs/adr/0002) would go with it.
    if ($databases -contains $Database) {
        $others = @(Invoke-Sql "SELECT nspname FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public', 'rms', 'rms_restoring') ORDER BY nspname" -In $Database | Where-Object { $_ })
        if ($others) { throw "$Database holds other apps' data too ($($others -join ', ')), so nothing was deleted." }
    }
}

# BackupRules' names: <database>_<yyyyMMdd>_<HHmmss>_<kind>.backup, and .partial while one is written. Matched in full, so
# tinapayanrms's never takes tinapayanrms_shop's. The shared database's are named after the app's section too.
$named = if ($shared) { @('tinapayan_rms') + @($databases | Where-Object { $_ -eq 'tinapayanrms' }) } else { @($Database) }
$backupPattern = '^(' + (($named | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')_\d{8}_\d{6}_[a-z-]+\.backup(\.partial)?$'
$backups = @(if (Test-Path -LiteralPath $BackupsFolder) {
    Get-ChildItem -LiteralPath $BackupsFolder -File | Where-Object { $_.Name -cmatch $backupPattern }
})

# Each Windows user's folder of the app's, from the profiles Windows knows.
$profiles = @(Get-CimInstance Win32_UserProfile | Where-Object { -not $_.Special -and $_.LocalPath } | ForEach-Object { $_.LocalPath })
$viewStates = @($profiles | ForEach-Object { Join-Path $_ 'AppData\Local\TinapayanRMS\Maui' } | Where-Object { Test-Path -LiteralPath $_ })

Write-Host 'This deletes, for good:'
if ($setupEntry) { Write-Host "  TinapayanRMS $($setupEntry.DisplayVersion), installed by setup, and its Recipe API service if it has one" }
if ($products) { Write-Host "  TinapayanRMS, installed by its MSI ($($products.Count) product), and its Recipe API service if it has one" }
$sections | ForEach-Object { Write-Host "  TinapayanRMS's section $_ of the database $Database, and not the other apps'" }
if ($databases) { $databases | ForEach-Object { Write-Host "  the database $_" } } elseif (-not $sections) { Write-Host "  (no database named $Database, or beside it, on $Server)" }
Write-Host "  $($backups.Count) backup(s) of $($named -join ' and ') in $BackupsFolder"
if (Test-Path -LiteralPath $recipeApiData) { Write-Host "  the Recipe API's key, settings and log, $recipeApiData" }
if (Test-Path -LiteralPath $setupData) { Write-Host "  setup's logs, $setupData" }
$viewStates | ForEach-Object { Write-Host "  $_" }
if ($left) { Write-Host "Not the database$(if ($left.Count -gt 1) { 's' }) $($left -join ', '), which is still saved in: run this with -Database tinapayanrms to delete that data too." }
Write-Host 'Not PostgreSQL''s roles, nor each user''s pgpass.conf, nor copies in an Also Copy To folder.'

if (-not $Force) {
    $typed = Read-Host "Type the database's name, $Database, to delete all of this"
    if ($typed -cne $Database) {
        Write-Host 'Nothing was deleted.'
        return
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# The app first, so nothing on this PC opens the database while it goes.

if ($setupEntry) {
    Write-Host "Uninstalling TinapayanRMS $($setupEntry.DisplayVersion)..."
    $cached = ($setupEntry.QuietUninstallString -split '"')[1]
    $remove = Start-Process -FilePath $cached -ArgumentList '--uninstall', '--yes' -Wait -PassThru
    if ($remove.ExitCode -ne 0) {
        throw "Uninstalling TinapayanRMS failed (setup's exit code $($remove.ExitCode)), so nothing else was deleted. Close the app, then run this again."
    }
}

foreach ($product in $products) {
    Write-Host "Uninstalling TinapayanRMS ($product)..."
    $remove = Start-Process msiexec.exe -ArgumentList '/x', $product, '/passive', '/norestart' -Wait -PassThru
    if ($remove.ExitCode -notin 0, 3010) {
        throw "Uninstalling TinapayanRMS failed (msiexec exit code $($remove.ExitCode)), so nothing else was deleted. Close the app, then run this again."
    }
}

if ($sections) {
    # The app's own sessions ended; another role's (the Recipe API's reader) are out of it within seconds, and the drop waits.
    Write-Host "Dropping TinapayanRMS's section of $Database..."
    $leave = 'SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid();'
    Invoke-Sql "$leave DROP SCHEMA $($sections -join ', ') CASCADE" -In $Database | Out-Null
}

foreach ($name in $databases) {
    Write-Host "Dropping $name..."
    Close-Database $name
    Invoke-Sql "DROP DATABASE `"$name`"" | Out-Null
}

$backups | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
if ($backups) { Write-Host "Deleted $($backups.Count) backup(s)." }
if ((Test-Path -LiteralPath $BackupsFolder) -and -not (Get-ChildItem -LiteralPath $BackupsFolder -Force)) {
    Remove-Item -LiteralPath $BackupsFolder -Force
}

if (Test-Path -LiteralPath $recipeApiData) {
    Remove-Item -LiteralPath $recipeApiData -Recurse -Force
    Write-Host "Deleted $recipeApiData."
}
if (Test-Path -LiteralPath $setupData) {
    Remove-Item -LiteralPath $setupData -Recurse -Force
    Write-Host "Deleted $setupData."
}
$shared = Join-Path $env:ProgramData 'TinapayanRMS'
if ((Test-Path -LiteralPath $shared) -and -not (Get-ChildItem -LiteralPath $shared -Force)) {
    Remove-Item -LiteralPath $shared -Force
}
# The postgres password setup keeps stays with PostgreSQL: in %ProgramData%\Tinapayan\Postgres, the shop's apps' one place,
# or, from a setup before 2026-12-12, in %ProgramData%\TinapayanRMS\Postgres, and then so does the value in this key
# that says it's kept: the next setup on this PC asks for it no more than this one did.
if (Test-Path -LiteralPath $registryKey) {
    if ((Get-ItemProperty -LiteralPath $registryKey).PSObject.Properties['PostgresPasswordKept']) {
        Get-Item -LiteralPath $registryKey | Select-Object -ExpandProperty Property | Where-Object { $_ -ne 'PostgresPasswordKept' } |
            ForEach-Object { Remove-ItemProperty -LiteralPath $registryKey -Name $_ }
    }
    else {
        Remove-Item -LiteralPath $registryKey -Recurse -Force
    }
}

foreach ($folder in $viewStates) {
    Remove-Item -LiteralPath $folder -Recurse -Force
    $parent = Split-Path -Parent $folder
    if (-not (Get-ChildItem -LiteralPath $parent -Force)) { Remove-Item -LiteralPath $parent -Force }
    Write-Host "Deleted $folder."
}

Write-Host ''
Write-Host "TinapayanRMS and its data are gone from this PC$(if ($left) { ", but for $($left -join ', ')" })."
