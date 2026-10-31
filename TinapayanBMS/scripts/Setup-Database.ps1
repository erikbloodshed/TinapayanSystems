<#
.SYNOPSIS
    Creates TinapayanPreweigh's PostgreSQL role and database on this PC, and brings the database up to date.

.DESCRIPTION
    Run once on the PC whose PostgreSQL 18 server holds Preweigh's database (the same server as TinapayanRMS's is fine).
    It's safe to run again: what's already there is left alone, and the migrations are applied again.

      1. As the postgres superuser (from pgpass.conf, or psql asks for its password), creates the login role
         tinapayanpreweigh (LOGIN CREATEDB: the tests make databases of their own) with a new random password, unless the
         role is there already.
      2. Adds that password to this Windows user's %APPDATA%\postgresql\pgpass.conf, which Npgsql, psql and dotnet ef read,
         so no connection string carries it. A role already there keeps its password and its line.
      3. Creates the database tinapayanpreweigh, owned by the role, unless it's there already.
      4. Applies the migrations (dotnet ef database update).

.PARAMETER PsqlFolder
    Where psql.exe is. Defaults to PostgreSQL 18's install folder.
#>
[CmdletBinding()]
param(
    [string]$PsqlFolder = 'C:\Program Files\PostgreSQL\18\bin'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$psql = Join-Path $PsqlFolder 'psql.exe'
$role = 'tinapayanpreweigh'
$database = 'tinapayanpreweigh'
$pgpass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'

function Invoke-AsPostgres([string]$Sql) {
    $result = & $psql -h localhost -U postgres -d postgres -v ON_ERROR_STOP=1 -At -c $Sql
    if ($LASTEXITCODE -ne 0) {
        throw "psql failed (exit code $LASTEXITCODE) running: $Sql"
    }
    return $result
}

if (-not (Test-Path $psql)) {
    throw "psql.exe isn't in $PsqlFolder. Pass -PsqlFolder with the folder PostgreSQL 18's bin is in."
}

if ((Invoke-AsPostgres "SELECT 1 FROM pg_roles WHERE rolname = '$role'") -eq '1') {
    Write-Host "The role $role is there already: its password is left as it is."
}
else {
    # Letters and digits only, so it needs no quoting in SQL or in pgpass.conf.
    $chars = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $bytes = [byte[]]::new(32)
    # Create().GetBytes rather than Fill, which Windows PowerShell's .NET Framework doesn't have.
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $password = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })

    Invoke-AsPostgres "CREATE ROLE $role LOGIN CREATEDB PASSWORD '$password'" | Out-Null
    Write-Host "Created the role $role."

    New-Item -ItemType Directory -Force (Split-Path $pgpass) | Out-Null
    $existing = if (Test-Path $pgpass) { Get-Content $pgpass } else { @() }
    $kept = @($existing | Where-Object { $_ -notmatch "^localhost:5432:\*:${role}:" })
    Set-Content -Path $pgpass -Value ($kept + "localhost:5432:*:${role}:$password") -Encoding ascii
    Write-Host "Added its password to $pgpass."
}

if ((Invoke-AsPostgres "SELECT 1 FROM pg_database WHERE datname = '$database'") -eq '1') {
    Write-Host "The database $database is there already."
}
else {
    Invoke-AsPostgres "CREATE DATABASE $database OWNER $role" | Out-Null
    Write-Host "Created the database $database."
}

Write-Host 'Applying the migrations...'
Push-Location $repo
try {
    dotnet ef database update --project src/TinapayanPreweigh.Infrastructure
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet ef database update failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

Write-Host ''
Write-Host 'The database is ready. Check it with:'
Write-Host "  & `"$psql`" -h localhost -U $role -d $database -c `"SELECT name FROM component_groups ORDER BY sort_order`""
