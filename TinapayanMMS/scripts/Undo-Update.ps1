<#
.SYNOPSIS
    Goes back from an update that went wrong: puts the data back as it was just before the update, keeps the updated data
    aside, and installs the older version.

.DESCRIPTION
    The first time a new version of MMS Server starts, it backs the data up (a "Before update" backup) and then brings it
    up to its version. An older version won't open data a newer one has updated, and the MSI won't install an older version
    over a newer one. So to go back, on the PC that holds the database, in an administrator PowerShell:

      1. It stops the MMS Server service (TinapayanMMSServer), so nothing is using the data. The apps on the other PCs say
         they can't reach it until it's back.
      2. It asks first, saying when the backup it puts back was taken. Then the data as it is now (updated) is renamed
         aside, to <database>_before_undo_<date>_<time>, and kept: what was saved since the update is there, to copy back
         by hand if it's needed. The newest Before update backup of the database in the backups folder (or -Backup) is
         restored as the database, all or nothing. If it fails, the updated data gets its name back.
         In tinapayan, the database the business's apps share (the repository's docs/adr/0004), it's MMS's section alone that
         goes aside, to mms_before_undo_<date>_<time>, and the other apps stay open. Where the update was the one that
         moved the data into tinapayan, there's nothing to restore: tinapayanmms, the database it was moved from and kept
         read-only, is let be written to again, and MMS Server's settings (server.json) name it again.
      3. With -Setup, the installed TinapayanMMS is uninstalled (by setup's own copy, as Apps & features would, and any
         MSI from before setup too), and the older setup run with nothing to ask, as this PC was: the server's PC, which
         starts the service again. -Msi does the same with an older version's MSI, for a version from before setup.
         Without either, it says how, and leaves the service stopped: started, the newer version would update the data
         again.
      4. It says what's left for the other PCs: each one updated since then has to go back too, as MMS Server refuses an
         app of another version (docs/adr/0002).

    It reaches PostgreSQL as the server's role, with the password in the service's own file,
    %ProgramData%\TinapayanMMS\Server\pgpass.conf (or this user's own pgpass.conf, without that file). Drop the database
    set aside once it's no longer needed (the last line says how).

.PARAMETER Setup
    The older version's setup (TinapayanMMS-Setup-<version>.exe), to install in place of the one installed.

.PARAMETER Msi
    The older version's MSI, for a version from before setup (docs/adr/0031), to install in place of the one installed.

.PARAMETER Backup
    The backup to put back. Defaults to the newest Before update backup of the database in -BackupsFolder.

.PARAMETER Database
    MMS Server's database. Defaults to the one in its settings (server.json), else tinapayan.

.PARAMETER User
    The PostgreSQL role to work as, the database's owner. Defaults to tinapayanmms, the server's.

.PARAMETER Port
    PostgreSQL's port. Defaults to the one in MMS Server's settings (%ProgramData%\TinapayanMMS\Server\server.json),
    else 5432.

.PARAMETER BeforeTheMove
    Go back to the database the data was moved from as it came into tinapayan, though the version installed now isn't known
    to be the one that moved it. What was saved since the move isn't in it: it stays in the section set aside.

.PARAMETER Force
    Go ahead without asking.
#>
[CmdletBinding()]
param(
    [string]$Setup,
    [string]$Msi,
    [string]$Backup,
    [string]$Database,
    [string]$User = 'tinapayanmms',
    [string]$Server = 'localhost',
    [int]$Port,
    [string]$BackupsFolder = (Join-Path $env:ProgramData 'TinapayanMMS\Backups'),
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [switch]$BeforeTheMove,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# The upgrade code of TinapayanMMS's MSI, which installed the versions before setup (docs/adr/0031).
$upgradeCode = '{DA828E82-35A7-4A48-B7F7-9ED54684B7B9}'
if ($Setup -and $Msi) {
    throw 'Give -Setup or -Msi, not both: -Msi is for a version from before setup.'
}

# PostgreSQL's port and the database, as MMS Server reaches them (setup and Setup-Server.ps1 write Port= when it isn't 5432).
$settingsFile = Join-Path $env:ProgramData 'TinapayanMMS\Server\server.json'
$connection = if (Test-Path -LiteralPath $settingsFile) { (Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json).ConnectionStrings.Default }
if (-not $PSBoundParameters.ContainsKey('Port')) { $Port = if ($connection -match '(^|;)\s*Port\s*=\s*(\d+)') { [int]$Matches[2] } else { 5432 } }
if (-not $Database) { $Database = if ($connection -match '(^|;)\s*Database\s*=\s*([^;]+)') { $Matches[2].Trim() } else { 'tinapayan' } }
if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $User -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
$psql = Join-Path $PostgresBin 'psql.exe'
$pgRestore = Join-Path $PostgresBin 'pg_restore.exe'
foreach ($tool in $psql, $pgRestore) {
    if (-not (Test-Path -LiteralPath $tool)) { throw "$tool isn't there. Pass -PostgresBin with PostgreSQL 19's bin folder." }
}

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'This stops a Windows service (and installs the older version with -Setup or -Msi): open PowerShell as an administrator and run this again.'
}
if ($Setup) {
    $Setup = (Resolve-Path -LiteralPath $Setup).Path
}
if ($Msi) {
    $Msi = (Resolve-Path -LiteralPath $Msi).Path
}

# The server's own password file, which only the service, SYSTEM and administrators can read (Setup-Server.ps1).
$servicePass = Join-Path $env:ProgramData 'TinapayanMMS\Server\pgpass.conf'
if (Test-Path -LiteralPath $servicePass) {
    $env:PGPASSFILE = $servicePass
}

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

# A statement on the server's maintenance database (postgres), as the app's role: where a database is renamed, made and
# dropped; or in the database -In names, for what's done to the app's section. --no-password, so a missing pgpass.conf
# line fails at once rather than waiting at a prompt.
function Invoke-Sql([string]$Sql, [string]$In = 'postgres') {
    $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', $User, '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-c', $Sql)
    if ($run.ExitCode -ne 0) { throw "psql failed: $($run.Output -join ' ')" }
    $run.Output
}

function Test-Database([string]$Name) { (Invoke-Sql "SELECT count(*) FROM pg_database WHERE datname = '$Name'") -eq '1' }

# Everyone out of the database, kept out: the server role's own connections are ended, and another role's waited for, for
# up to 30 seconds.
function Close-Database([string]$Name) {
    Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS false" | Out-Null
    $giveUpAt = (Get-Date).AddSeconds(30)
    while ($true) {
        # As the app's restore asks it (DatabaseBackups.DisconnectEveryoneAsync): how many are in it, ending the role's own.
        $left = (Invoke-Sql ("SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user) FROM pg_stat_activity " +
            "WHERE datname = '$Name' AND pid <> pg_backend_pid() AND backend_type = 'client backend'")) -split '\|' | Select-Object -First 1
        if ($left -eq '0') { return }
        if ((Get-Date) -gt $giveUpAt) {
            Invoke-Sql "ALTER DATABASE `"$Name`" WITH ALLOW_CONNECTIONS true" | Out-Null
            throw "Something else kept using $Name, so nothing was changed. Close it (pgAdmin, a psql window), then run this again."
        }
        Start-Sleep -Milliseconds 500
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# The backup to put back.

# In the database the business's apps share (the repository's docs/adr/0004), only this app's section of it is put back, and its
# backups are named after both.
$shared = $Database -eq 'tinapayan'
$earlier = 'tinapayanmms'
$backToEarlier = $false
$named = if ($shared) { "${Database}_mms" } else { $Database }

if ($Backup) {
    $Backup = (Resolve-Path -LiteralPath $Backup).Path
}
else {
    # BackupRules' names: <database>_<yyyyMMdd>_<HHmmss>_before-update.backup, which sort by when they were taken.
    $found = Get-ChildItem -LiteralPath $BackupsFolder -Filter "${named}_*_before-update.backup" -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match "^$([regex]::Escape($named))_\d{8}_\d{6}_before-update\.backup$" } |
        Sort-Object Name | Select-Object -Last 1
    # Where the version installed is the one that moved the data into the shared database, the one it was moved from is the
    # way back, whatever backups of the section are there: they're from before an earlier undoing.
    if ($shared -and (Test-Database $earlier)) {
        $isKept = Invoke-Sql ("SELECT count(*) FROM pg_db_role_setting WHERE setdatabase = (SELECT oid FROM pg_database WHERE datname = '$earlier') " +
            "AND setrole = 0 AND 'default_transaction_read_only=on' = ANY (setconfig)")
        # Only from the version that moved it, which setup recorded: a later one that changed nothing in the data took no
        # backup either, and going back past the move would lose all that's been saved since.
        $movedBy = (Get-ItemProperty -LiteralPath 'HKLM:\Software\TinapayanMMS' -Name DataMovedBy -ErrorAction SilentlyContinue).DataMovedBy
        $installed = (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TinapayanMMS' -Name DisplayVersion -ErrorAction SilentlyContinue).DisplayVersion
        $backToEarlier = $isKept -eq '1' -and ($BeforeTheMove -or ($movedBy -and $movedBy -eq $installed))
        if ($isKept -eq '1' -and -not $backToEarlier -and -not $found) {
            throw ("The update to the version installed now$(if ($installed) { " ($installed)" }) changed nothing in the data, so there's none to put back, and nothing was changed: " +
                "uninstall TinapayanMMS in Settings > Apps, then run the older setup. To go back to before the data was moved into $Database$(if ($movedBy) { " (by $movedBy)" }), losing what was saved since, run this with -BeforeTheMove.")
        }
        if ($backToEarlier -or $BeforeTheMove) {
            $found = Get-ChildItem -LiteralPath $BackupsFolder -Filter "${earlier}_*_before-update.backup" -ErrorAction SilentlyContinue |
                Where-Object { $backToEarlier -and $_.Name -match "^$([regex]::Escape($earlier))_\d{8}_\d{6}_before-update\.backup$" } |
                Sort-Object Name | Select-Object -Last 1
        }
    }
    if (-not $found) {
        throw "There's no Before update backup of $Database in $BackupsFolder, so there's nothing to go back to. Pass -Backup with the backup to put back."
    }
    $Backup = $found.FullName
}
$takenAt = if ([IO.Path]::GetFileName($Backup) -match '_(\d{8}_\d{6})_') {
    [datetime]::ParseExact($Matches[1], 'yyyyMMdd_HHmmss', [Globalization.CultureInfo]::InvariantCulture)
} else { (Get-Item -LiteralPath $Backup).LastWriteTime }

# A file pg_restore can't read is refused before anything changes, as the app refuses it.
$listing = Invoke-Tool $pgRestore @('--list', $Backup)
if ($listing.ExitCode -ne 0 -or -not ($listing.Output -match 'dbname:')) {
    throw "$Backup isn't a backup of a whole database, so nothing was changed."
}

if (-not (Test-Database $Database)) {
    throw "There's no database $Database on this server, so there's nothing to go back from. To put a backup on a new PC, use Setup-Database.ps1 -Backup."
}

if ($shared) {
    # A backup of the app's section alone, which is all that goes back into the shared database.
    if (-not $backToEarlier -and -not ($listing.Output -match '\sSCHEMA - mms ')) {
        throw "$Backup is of a database TinapayanMMS had to itself, not of its section of $Database, so nothing was changed. To put it back, use Setup-Database.ps1 -Backup, which says what to set aside first."
    }
    $aside = 'mms_before_undo_{0}' -f (Get-Date -Format 'yyyyMMdd_HHmmss')
}
else {
    # Another app's section of the database (the repository's docs/adr/0002) would go aside with this app's, and its backup
    # doesn't hold it.
    $others = Invoke-Sql "SELECT nspname FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname NOT IN ('information_schema', 'public', 'mms', 'mms_restoring') ORDER BY nspname" -In $Database
    if ($others) {
        throw "$Database holds other apps' data too ($($others -join ', ')), which this would set aside with TinapayanMMS's, so nothing was changed. Move them to a database of their own first."
    }
    $aside = '{0}_before_undo_{1}' -f $Database, (Get-Date -Format 'yyyyMMdd_HHmmss')
}

Write-Host "This puts back MMS Server's data as it was on $($takenAt.ToString('MMMM d, yyyy \a\t h:mm tt')), from:"
Write-Host "  $(if ($backToEarlier) { "the database $earlier, which it was moved from and which was kept read-only" } else { $Backup })"
Write-Host "Anything saved since then isn't in it. The data as it is now is kept aside, as $(if ($shared) { "the section $aside of the database $Database" } else { "the database $aside" })."
Write-Host 'MMS Server is stopped first: the apps on every PC lose it until it''s back.'
if ($Setup -or $Msi) { Write-Host "Then TinapayanMMS is uninstalled, and $($Setup + $Msi) installed." }
if (-not $Force) {
    $answer = Read-Host 'Go ahead? (y/n)'
    if ($answer -notmatch '^(y|yes)$') { Write-Host 'Nothing was changed.'; exit 1 }
}

# ---------------------------------------------------------------------------------------------------------------------
# MMS Server stopped, so nothing is using the data, nor updates it again as it starts.

$service = Get-Service -Name 'TinapayanMMSServer' -ErrorAction SilentlyContinue
if ($service -and $service.Status -ne 'Stopped') {
    Write-Host 'Stopping MMS Server...'
    Stop-Service -Name 'TinapayanMMSServer'
}

# ---------------------------------------------------------------------------------------------------------------------
# The data: the updated database aside, the backup restored in its place.

if ($shared) {
    # The app's own sessions ended, so none is left half way through the data as it's renamed; the other apps' stay open.
    Write-Host "Setting the updated data aside as $aside..."
    $leave = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid(); "
    Invoke-Sql "$leave ALTER SCHEMA mms RENAME TO `"$aside`"" -In $Database | Out-Null
    try {
        if ($backToEarlier) {
            # An empty section, so that version's next update moves the data in again, with what's saved until then.
            Invoke-Sql 'CREATE SCHEMA mms' -In $Database | Out-Null
            Invoke-Sql "ALTER DATABASE `"$earlier`" RESET default_transaction_read_only" | Out-Null
            Invoke-Sql ("DO `$`$ BEGIN IF (SELECT shobj_description(oid, 'pg_database') LIKE 'Moved into %' FROM pg_database WHERE datname = '$earlier') " +
                "THEN COMMENT ON DATABASE `"$earlier`" IS NULL; END IF; END `$`$") | Out-Null
        }
        else {
            Write-Host 'Restoring the backup...'
            $restore = Invoke-Tool $pgRestore @('-h', $Server, '-p', "$Port", '-U', $User, '--no-password', '--no-owner', '--no-privileges',
                '--exit-on-error', '--single-transaction', '--dbname', $Database, $Backup)
            if ($restore.ExitCode -ne 0) { throw "pg_restore failed: $($restore.Output -join ' ')" }
        }
    }
    catch {
        Write-Host 'It failed: the updated data gets its place back.'
        # Closed to saves again, as the next try knows it by.
        if ($backToEarlier) { try { Invoke-Sql "ALTER DATABASE `"$earlier`" SET default_transaction_read_only = on" | Out-Null } catch { Write-Warning "$($_.Exception.Message)" } }
        Invoke-Sql "DROP SCHEMA IF EXISTS mms CASCADE; ALTER SCHEMA `"$aside`" RENAME TO mms" -In $Database | Out-Null
        throw
    }
}
else {
    Write-Host "Setting the updated data aside as $aside..."
    Close-Database $Database
    try {
        Invoke-Sql "ALTER DATABASE `"$Database`" RENAME TO `"$aside`"" | Out-Null
    }
    catch {
        Invoke-Sql "ALTER DATABASE `"$Database`" WITH ALLOW_CONNECTIONS true" | Out-Null
        throw
    }
    Invoke-Sql "ALTER DATABASE `"$aside`" WITH ALLOW_CONNECTIONS true" | Out-Null

    Write-Host 'Restoring the backup...'
    try {
        Invoke-Sql "CREATE DATABASE `"$Database`" TEMPLATE template0 ENCODING 'UTF8'" | Out-Null
        # As the app restores one: all or nothing, its objects the restoring role's own.
        $restore = Invoke-Tool $pgRestore @('-h', $Server, '-p', "$Port", '-U', $User, '--no-password', '--no-owner', '--no-privileges',
            '--exit-on-error', '--single-transaction', '--dbname', $Database, $Backup)
        if ($restore.ExitCode -ne 0) { throw "pg_restore failed: $($restore.Output -join ' ')" }
    }
    catch {
        Write-Host 'The restore failed: the updated data gets its name back.'
        if (Test-Database $Database) {
            Close-Database $Database
            Invoke-Sql "DROP DATABASE `"$Database`"" | Out-Null
        }
        Close-Database $aside
        Invoke-Sql "ALTER DATABASE `"$aside`" RENAME TO `"$Database`"" | Out-Null
        Invoke-Sql "ALTER DATABASE `"$Database`" WITH ALLOW_CONNECTIONS true" | Out-Null
        throw
    }
}
Write-Host "Restored. The data is as it was on $($takenAt.ToString('MMMM d, yyyy \a\t h:mm tt'))."

# MMS Server's settings name the database it has to itself again, where the data is back there, as the older version knows
# no other; the rest of them are kept.
$updated = $Database
if ($backToEarlier) {
    $Database = $earlier
    if ($connection) {
        $settings = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
        $settings.ConnectionStrings.Default = $connection -replace '(^|;)\s*Database\s*=\s*[^;]+', "`${1}Database=$earlier"
        $settings.PSObject.Properties.Remove('Database')
        [IO.File]::WriteAllText($settingsFile, ($settings | ConvertTo-Json -Depth 8))
        Write-Host "MMS Server's settings name the database $earlier again."
    }
}

# ---------------------------------------------------------------------------------------------------------------------
# The app.

# Where its service was, this is the server's PC: the older version is installed as one.
$hasServer = [bool]$service
$serverAddress = (Get-ItemProperty -LiteralPath 'HKLM:\Software\TinapayanMMS' -ErrorAction SilentlyContinue).ServerAddress
if ($Setup -or $Msi) {
    # Setup's install, uninstalled by setup's own copy (its entry in Apps & features), which takes MMS Server's service with it.
    $entry = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TinapayanMMS' -ErrorAction SilentlyContinue
    if ($entry -and $entry.PSObject.Properties['TinapayanMMSSetup']) {
        Write-Host "Uninstalling TinapayanMMS $($entry.DisplayVersion)..."
        $cached = ($entry.QuietUninstallString -split '"')[1]
        $remove = Start-Process -FilePath $cached -ArgumentList '--uninstall', '--yes' -Wait -PassThru
        if ($remove.ExitCode -ne 0) { throw "Uninstalling TinapayanMMS failed (setup's exit code $($remove.ExitCode)). The data is restored: uninstall it from Settings > Apps, then run $($Setup + $Msi)." }
    }
    # An MSI installed on its own, as versions before setup were.
    $installer = New-Object -ComObject WindowsInstaller.Installer
    foreach ($product in @($installer.RelatedProducts($upgradeCode))) {
        Write-Host "Uninstalling TinapayanMMS ($product)..."
        $remove = Start-Process msiexec.exe -ArgumentList '/x', $product, '/passive', '/norestart' -Wait -PassThru
        if ($remove.ExitCode -notin 0, 3010) { throw "Uninstalling TinapayanMMS failed (msiexec exit code $($remove.ExitCode)). The data is restored: uninstall it from Settings > Apps, then run $($Setup + $Msi)." }
    }
}
if ($Setup) {
    $given = if ($hasServer) { @('--server') } else { @('--workstation', $serverAddress) }
    Write-Host "Installing $Setup..."
    $install = Start-Process -FilePath $Setup -ArgumentList (@($given) + '--yes') -Wait -PassThru
    if ($install.ExitCode -notin 0, 3010) { throw "Installing $Setup failed (setup's exit code $($install.ExitCode)). The data is restored: run $Setup to install it." }
    Write-Host 'Installed.'
}
elseif ($Msi) {
    $features = if ($hasServer) { 'ADDLOCAL=ALL' } else { $null }
    Write-Host "Installing $Msi..."
    $install = Start-Process msiexec.exe -ArgumentList (@('/i', "`"$Msi`"", $features, '/passive', '/norestart') | Where-Object { $_ }) -Wait -PassThru
    if ($install.ExitCode -notin 0, 3010) { throw "Installing $Msi failed (msiexec exit code $($install.ExitCode)). The data is restored: open $Msi to install it." }
    Write-Host 'Installed.'
}
else {
    Write-Host ''
    Write-Host 'Now install the older version. MMS Server is left stopped: started, the newer version would update the data again.'
    Write-Host '  Uninstall TinapayanMMS from Settings > Apps, then run the older setup, in an administrator PowerShell, with'
    Write-Host '  --server --yes. For a version from before setup, an MSI: msiexec /i <the older msi> ADDLOCAL=ALL.'
}

# The app on them would say to run the newer setup here (docs/adr/0002), which would only repeat the update.
Write-Host ''
Write-Host 'On every other PC that was updated: uninstall TinapayanMMS from Settings > Apps, then run the older setup there too.'
Write-Host "  MMS Server refuses a newer app. Don't run the newer setup here, though the app on them says to."

Write-Host ''
if ($shared) {
    Write-Host "The updated data is kept as the section $aside of the database $updated. Once it's no longer needed, drop it:"
    Write-Host "  & `"$psql`" -h $Server -U $User -d $updated -c 'DROP SCHEMA `"$aside`" CASCADE'"
}
else {
    Write-Host "The updated data is kept as the database $aside. Once it's no longer needed, drop it:"
    Write-Host "  & `"$psql`" -h $Server -U $User -d postgres -c 'DROP DATABASE `"$aside`"'"
}
