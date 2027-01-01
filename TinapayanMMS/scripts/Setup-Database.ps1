<#
.SYNOPSIS
    Sets PostgreSQL up for MMS Server on the PC that holds its database: MMS's role, this Windows user's password file, and,
    from a backup, the business's data.

.DESCRIPTION
    Run it on the PC that will hold TinapayanMMS's database (docs/adr/0008), once PostgreSQL 19 is installed (EDB's
    installer). Setup-Server.ps1 runs it for the service; a developer runs it once for their own Windows user. It's safe to
    run again: what's there already is left as it is.

      1. As PostgreSQL's postgres superuser (the password given, the one setup keeps on this PC, this user's pgpass.conf,
         or psql asks for the password chosen when PostgreSQL was installed), it creates MMS's login role, tinapayanmms,
         with a new random password and the right to create databases (CREATEDB: MMS Server makes its database on its
         first start, and the tests make their own), unless it's there. In tinapayan, the database the business's apps share,
         it makes MMS's section, mms, which that role alone opens, and the database too where no app's setup has (the
         repository's docs/adr/0004).
      2. It puts the role's password in the password file (this Windows user's %APPDATA%\postgresql\pgpass.conf unless
         -PgPassFile names another), which Npgsql, psql and pg_dump read, so no setting holds it. A role made by an
         earlier run keeps its password: this asks for it once, when the file has none, and checks it.
      3. With -Backup, it restores that backup as MMS's data, only where there's none yet. A backup from when MMS had a
         database to itself is restored as that one, tinapayanmms, and MMS Server then moves it into tinapayan. Without
         -Backup, MMS Server makes its tables, empty, the first time it starts.

.PARAMETER Backup
    A TinapayanMMS backup to restore as MMS's database.

.PARAMETER Database
    The app's database. Defaults to the one the MSI's Database page set on this PC (HKLM\Software\TinapayanMMS,
    DatabaseName), or else tinapayanmms (src\TinapayanMMS.Maui\appsettings.json).

.PARAMETER Section
    MMS's section of the database, when the business's apps share it: mms in tinapayan, unless setup's test copy names its own
    shared one.

.PARAMETER Role
    MMS's role. Defaults to tinapayanmms.

.PARAMETER PgPassFile
    The password file the role's password goes in. Defaults to this Windows user's, %APPDATA%\postgresql\pgpass.conf.

.PARAMETER PostgresBin
    PostgreSQL's bin folder, with psql and pg_restore. Defaults to PostgreSQL 19's.

.PARAMETER PostgresPassword
    The postgres superuser's password, for a run nobody watches (the MSI's Server feature, through Setup-Server.ps1).
    Without it, it's read from -PostgresPassFile, or else this user's pgpass.conf, or psql asks.

.PARAMETER PostgresPassFile
    A password file with the postgres superuser's password. Defaults to the one a setup of the business's apps keeps on this
    PC, %ProgramData%\Tinapayan\Postgres\pgpass.conf (the repository's docs/adr/0003), or where an earlier one kept it
    (TinapayanMMS's, TinapayanRMS's), when it's there and this user can read it.

.PARAMETER RolePassword
    The role's password, when the role is there already and -PgPassFile hasn't got it: for a run nobody watches.

.PARAMETER ResetUnknownRolePassword
    When the role is there already and nobody's password file here has its password, gives it a new one as postgres,
    rather than asking for it: setup's run (TinapayanMMS-Setup.exe). A developer's tools that had the old one
    must be given the new one, which this says.

.PARAMETER NonInteractive
    Asks nothing: a password it needs and wasn't given stops it, saying which.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\Setup-Database.ps1 -Backup E:\Backups\tinapayanmms_20261124_000512_auto.backup
#>
[CmdletBinding()]
param(
    [string]$Backup,
    [string]$Database = $(if ($installed = (Get-ItemProperty -LiteralPath 'HKLM:\Software\TinapayanMMS' -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName) { $installed } else { 'tinapayanmms' }),
    [string]$Section = $(if ($Database -eq 'tinapayan') { 'mms' }),
    [string]$Role = 'tinapayanmms',
    [string]$Server = 'localhost',
    [int]$Port = 5432,
    [string]$PgPassFile = (Join-Path $env:APPDATA 'postgresql\pgpass.conf'),
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [string]$PostgresPassword,
    [string]$PostgresPassFile = $(foreach ($place in 'Tinapayan', 'TinapayanMMS', 'TinapayanRMS') {
            $kept = Join-Path $env:ProgramData "$place\Postgres\pgpass.conf"
            if (Test-Path -LiteralPath $kept -ErrorAction SilentlyContinue) { $kept; break }
        }),
    [string]$RolePassword,
    [switch]$ResetUnknownRolePassword,
    [switch]$NonInteractive
)

$ErrorActionPreference = 'Stop'

if ($Section -and $Section -cnotmatch '^[a-z_]+$') { throw "A section's name here is small letters." }
if ($Database -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$' -or $Role -cnotmatch '^[A-Za-z_][A-Za-z0-9_]*$') {
    throw 'A database or role name here is letters, digits and underscores.'
}
$psql = Join-Path $PostgresBin 'psql.exe'
$pgRestore = Join-Path $PostgresBin 'pg_restore.exe'
foreach ($tool in $psql, $pgRestore) {
    if (-not (Test-Path -LiteralPath $tool)) { throw "$tool isn't there. Install PostgreSQL 19, or pass -PostgresBin with its bin folder." }
}
if ($Backup) { $Backup = (Resolve-Path -LiteralPath $Backup).Path }
$PgPassFile = [IO.Path]::GetFullPath($PgPassFile)
# The postgres password setup keeps, when it's there and this user may read it (an administrator, SYSTEM).
$keptPostgres = $PostgresPassFile -and (Test-Path -LiteralPath $PostgresPassFile) -and
    [bool](Get-Content -LiteralPath $PostgresPassFile -ErrorAction SilentlyContinue)

# A command line tool run with what it writes kept: Windows PowerShell turns a native tool's error output into errors.
# As the app's role, the tools read -PgPassFile (PGPASSFILE); as postgres, the user's own password file, or psql asks.
function Invoke-Tool([string]$File, [string[]]$Arguments, [switch]$AsRole, [string]$Typed) {
    $previous = $ErrorActionPreference
    $previousFile = $env:PGPASSFILE
    $ErrorActionPreference = 'Continue'
    try {
        if ($AsRole) { $env:PGPASSFILE = $PgPassFile }
        $output = if ($Typed) { @($Typed | & $File @Arguments 2>&1 | ForEach-Object { "$_" }) } else { @(& $File @Arguments 2>&1 | ForEach-Object { "$_" }) }
        $exitCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
        $env:PGPASSFILE = $previousFile
    }
    [pscustomobject]@{ ExitCode = $exitCode; Output = $output }
}

# The SQL goes in through standard input, as a role's password is in it: any program here can read another's command line.
function Invoke-AsPostgres([string]$Sql, [string]$In = 'postgres') {
    if (-not $PostgresPassword -and -not $keptPostgres -and -not $NonInteractive) {
        # Not through Invoke-Tool: psql may need to ask for postgres's password, on this console.
        $result = $Sql | & $psql -h $Server -p $Port -U postgres -d $In -v ON_ERROR_STOP=1 -q -At -f -
        if ($LASTEXITCODE -ne 0) { throw "psql as postgres failed (exit code $LASTEXITCODE)." }
        return $result
    }

    # Nobody to ask, or the password kept: the password given, or the kept file's, never a prompt.
    $previous = $env:PGPASSWORD
    $previousFile = $env:PGPASSFILE
    try {
        if ($PostgresPassword) { $env:PGPASSWORD = $PostgresPassword }
        elseif ($keptPostgres) { $env:PGPASSFILE = $PostgresPassFile }
        $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', 'postgres', '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-f', '-') -Typed $Sql
    }
    finally {
        $env:PGPASSWORD = $previous
        $env:PGPASSFILE = $previousFile
    }
    if ($run.ExitCode -ne 0) {
        if (($run.Output -join ' ') -match 'password authentication failed|no password supplied') {
            if (-not $PostgresPassword -and $keptPostgres) {
                throw "PostgreSQL refused the postgres password kept in ${PostgresPassFile}: it was changed since. Put the new one in that file's line, then try again."
            }
            throw "PostgreSQL refused the password given for its postgres account. Check it (it was chosen when PostgreSQL was installed), then try again."
        }
        throw "psql as postgres failed: $($run.Output -join ' ')"
    }
    $run.Output
}

function Invoke-AsRole([string]$Sql, [string]$In = 'postgres') {
    $run = Invoke-Tool $psql @('-h', $Server, '-p', "$Port", '-U', $Role, '-d', $In, '--no-password', '-q', '-v', 'ON_ERROR_STOP=1', '-At', '-c', $Sql) -AsRole
    if ($run.ExitCode -ne 0) { throw "psql as $Role failed: $($run.Output -join ' ')" }
    $run.Output
}

# The role's line in the password file, in place of any other for the same server, port and role; every other line kept.
function Set-PasswordLine([string]$Password) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $PgPassFile) | Out-Null
    $existing = if (Test-Path -LiteralPath $PgPassFile) { @(Get-Content -LiteralPath $PgPassFile) } else { @() }
    $kept = @($existing | Where-Object { $_ -notmatch "^$([regex]::Escape($Server)):$($Port):\*:$([regex]::Escape($Role)):" })
    Set-Content -LiteralPath $PgPassFile -Value ($kept + "${Server}:${Port}:*:${Role}:$Password") -Encoding ascii
}

function Test-PasswordLine {
    (Test-Path -LiteralPath $PgPassFile) -and
        [bool](Get-Content -LiteralPath $PgPassFile | Where-Object { $_ -match "^($([regex]::Escape($Server))|\*):($Port|\*):\*:$([regex]::Escape($Role)):" })
}

# Letters and digits only, so it needs no quoting in SQL or in pgpass.conf. Create().GetBytes, which Windows PowerShell's
# .NET Framework has.
function New-Password {
    $chars = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $bytes = [byte[]]::new(32)
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
}

# ---------------------------------------------------------------------------------------------------------------------
# The role, and this user's password for it.

if ((Invoke-AsPostgres "SELECT count(*) FROM pg_roles WHERE rolname = '$Role'") -eq '1') {
    Write-Host "The role $Role is there already."
    # The service's own file (Setup-Server.ps1) on a PC where this Windows user already has the role's password, as a
    # developer's PC does: it's taken from this user's own pgpass.conf, and checked below, rather than asked for.
    $ownFile = Join-Path $env:APPDATA 'postgresql\pgpass.conf'
    $own = if (-not (Test-PasswordLine) -and $PgPassFile -ne [IO.Path]::GetFullPath($ownFile) -and (Test-Path -LiteralPath $ownFile)) {
        Get-Content -LiteralPath $ownFile | Where-Object { $_ -match "^($([regex]::Escape($Server))|\*):($Port|\*):\*:$([regex]::Escape($Role)):(.+)$" } |
            ForEach-Object { $Matches[3] } | Select-Object -First 1
    }
    if ($RolePassword) {
        if ($RolePassword -match '[:\\]') { throw "A password with : or \ in it needs escaping in pgpass.conf: add $Role's line to $PgPassFile by hand." }
        Set-PasswordLine $RolePassword
        Write-Host "Put the $Role password given in $PgPassFile."
    }
    elseif ($own) {
        Set-PasswordLine $own
        Write-Host "Put $Role's password, from $ownFile, in $PgPassFile."
    }
    if (-not (Test-PasswordLine) -and $ResetUnknownRolePassword) {
        # Nobody here has its password: it gets a new one, which goes in the file. Whoever had the old one needs this one.
        $password = New-Password
        Invoke-AsPostgres "ALTER ROLE $Role PASSWORD '$password'" | Out-Null
        Set-PasswordLine $password
        Write-Warning "Nobody's password file here had $Role's password, so it was given a new one, in $PgPassFile. A developer's tools that had the old one need this one."
    }
    if (-not (Test-PasswordLine) -and $NonInteractive) {
        throw "The PostgreSQL account $Role is there already, and MMS Server doesn't have its password. Give it with -RolePassword (it's in pgpass.conf of the Windows user who set it up), or run this with -ResetUnknownRolePassword to give the role a new one."
    }
    if (-not (Test-PasswordLine)) {
        $secure = Read-Host "Type $Role's password (it's in pgpass.conf of the Windows user who first ran this)" -AsSecureString
        $typed = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
        if ($typed -match '[:\\]') { throw 'A password with : or \ in it needs escaping in pgpass.conf: add its line by hand.' }
        Set-PasswordLine $typed
        Write-Host "Put it in $PgPassFile."
    }
}
else {
    $password = New-Password
    Invoke-AsPostgres "CREATE ROLE $Role LOGIN CREATEDB PASSWORD '$password'" | Out-Null
    Set-PasswordLine $password
    Write-Host "Created the role $Role, and put its password in $PgPassFile."
}

# The database the business's apps share, and this app's section of it, as setup makes them: postgres's, as whichever app's role
# made it would own the others' place. A database of the app's own it makes itself, as it opens.
$shared = [bool]$Section
$earlier = 'tinapayanmms'
if ($shared) {
    if ((Invoke-AsPostgres "SELECT count(*) FROM pg_database WHERE datname = '$Database'") -ne '1') {
        Invoke-AsPostgres "CREATE DATABASE `"$Database`" TEMPLATE template0 ENCODING 'UTF8'" | Out-Null
        Invoke-AsPostgres "REVOKE ALL ON DATABASE `"$Database`" FROM PUBLIC; REVOKE ALL ON SCHEMA public FROM PUBLIC;" -In $Database | Out-Null
        Write-Host "Made the database $Database, for the business's apps."
    }
    Invoke-AsPostgres "SET client_min_messages = warning; GRANT CONNECT, CREATE, TEMPORARY ON DATABASE `"$Database`" TO `"$Role`"; CREATE SCHEMA IF NOT EXISTS $Section AUTHORIZATION `"$Role`";" -In $Database | Out-Null
}

# The password file's line works: the app will get in as this user.
try {
    Invoke-AsRole 'SELECT 1' | Out-Null
}
catch {
    if ($RolePassword) {
        throw "PostgreSQL refused the password given for its $Role account. Check it (it's in pgpass.conf of the Windows user who set it up), then try again."
    }
    throw "$Role couldn't sign in to PostgreSQL with the password in $PgPassFile. Put the right one in its line, then run this again. ($($_.Exception.Message))"
}
Write-Host "$Role signs in to PostgreSQL with the password in $PgPassFile."

# ---------------------------------------------------------------------------------------------------------------------
# The data, from a backup.

if ($Backup) {
    # A file pg_restore can't read is refused before anything is made, as the app refuses it.
    $listing = Invoke-Tool $pgRestore @('--list', $Backup)
    if ($listing.ExitCode -ne 0 -or -not ($listing.Output -match 'dbname:')) {
        throw "$Backup isn't a backup of a whole database, so nothing was restored."
    }

    # Into the shared database goes a backup of the app's section. One from before it had one goes back as the database it's
    # of, and is moved in from there.
    $isSection = [bool]($listing.Output -match "\sSCHEMA - $Section ")
    $into = if ($shared -and -not $isSection) { $earlier } else { $Database }
    $intoSection = $shared -and $into -eq $Database
    $held = if ($shared) { Invoke-AsRole "SELECT count(*) FROM pg_tables WHERE schemaname = '$Section'" -In $Database } else { '0' }
    if ($held -ne '0' -or (-not $intoSection -and (Invoke-AsRole "SELECT count(*) FROM pg_database WHERE datname = '$into'") -eq '1')) {
        throw "TinapayanMMS's data is in the database $(if ($held -ne '0') { $Database } else { $into }) already, so the backup wasn't restored. To replace it, stop MMS Server, set what's there aside with the line below, then run this again:`n" +
            $(if ($held -ne '0') { "  & `"$psql`" -h $Server -p $Port -U $Role -d $Database -c 'ALTER SCHEMA $Section RENAME TO ${Section}_set_aside'" }
                else { "  & `"$psql`" -h $Server -p $Port -U $Role -d postgres -c 'ALTER DATABASE `"$into`" RENAME TO `"${into}_set_aside`"'" })
    }

    Write-Host "Restoring $Backup as $into..."
    # The section is made by the backup, all or nothing, so an empty one gives way to it.
    if ($intoSection) { Invoke-AsRole "DROP SCHEMA IF EXISTS $Section" -In $into | Out-Null }
    else { Invoke-AsRole "CREATE DATABASE `"$into`" TEMPLATE template0 ENCODING 'UTF8'" | Out-Null }
    # As the app restores one: all or nothing, its objects the role's own, whoever owned them where it was taken.
    $restore = Invoke-Tool $pgRestore @('-h', $Server, '-p', "$Port", '-U', $Role, '--no-password', '--no-owner', '--no-privileges',
        '--exit-on-error', '--single-transaction', '--dbname', $into, $Backup) -AsRole
    if ($restore.ExitCode -ne 0) {
        if ($intoSection) { Invoke-AsRole "CREATE SCHEMA IF NOT EXISTS $Section" -In $into | Out-Null }
        else { Invoke-AsRole "DROP DATABASE IF EXISTS `"$into`"" | Out-Null }
        throw "The backup couldn't be restored, so nothing of it was left: $($restore.Output -join ' ')"
    }
    if ($into -ne $Database) { Write-Host "Restored. MMS Server moves it into $Database the first time it starts, after a backup of its own." }
    else { Write-Host "Restored. The first time MMS Server starts, it brings the data up to its version if the backup is from an earlier one." }
}

Write-Host ''
Write-Host "PostgreSQL is ready for TinapayanMMS's database $Database. Start MMS Server: it makes the database if it isn't there."
