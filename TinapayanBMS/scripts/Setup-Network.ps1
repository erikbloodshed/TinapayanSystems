<#
.SYNOPSIS
    Lets several PCs share TinapayanPreweigh's one database: opens it to the shop's network on the PC that holds it, and
    points another PC's Preweigh at it.

.DESCRIPTION
    Run it twice: once with -Server on the PC whose PostgreSQL 18 server holds the database (where Setup-Database.ps1 ran),
    then once with -Client on each other PC that runs Preweigh. It's safe to run again: what's already set is left alone.

    -Server, in an administrator PowerShell (it changes PostgreSQL's settings and Windows Firewall):
      1. Has PostgreSQL listen on every address, not only this PC's own (listen_addresses = '*', by ALTER SYSTEM).
      2. Lets the tinapayanpreweigh role reach the tinapayanpreweigh database from the local subnet, with its password
         (a "host ... samenet scram-sha-256" line in pg_hba.conf).
      3. Opens TCP port 5432 to the local subnet on private networks (a Windows Firewall rule).
      4. Restarts the PostgreSQL service, which listen_addresses needs, and says this PC's name and addresses.
    The role's password is in this PC's %APPDATA%\postgresql\pgpass.conf (the tinapayanpreweigh line); each client needs it.

    -Client, on another PC:
      1. Asks for the role's password, and adds it to this Windows user's pgpass.conf for the server's name, so no
         connection string carries it.
      2. Points Preweigh's appsettings.json at the server (Host=), the one given by -AppSettings.
      3. Checks that the database answers.

.PARAMETER Server
    This PC holds the database: open it to the network.

.PARAMETER Client
    This PC runs Preweigh against the database on -ServerHost.

.PARAMETER ServerHost
    With -Client: the name or address of the PC holding the database, as this PC reaches it ("office-pc", "192.168.1.20").

.PARAMETER AppSettings
    With -Client: the appsettings.json Preweigh runs with. Defaults to the repo's, which every build copies beside the app.

.PARAMETER PsqlFolder
    Where psql.exe is. Defaults to PostgreSQL 18's install folder.

.PARAMETER ServiceName
    With -Server: PostgreSQL's Windows service. Defaults to the PostgreSQL 18 installer's.
#>
[CmdletBinding(DefaultParameterSetName = 'Server')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Server')]
    [switch]$Server,

    [Parameter(Mandatory, ParameterSetName = 'Client')]
    [switch]$Client,

    [Parameter(Mandatory, ParameterSetName = 'Client')]
    [string]$ServerHost,

    [Parameter(ParameterSetName = 'Client')]
    [string]$AppSettings = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\TinapayanPreweigh.UI\appsettings.json'),

    [string]$PsqlFolder = 'C:\Program Files\PostgreSQL\18\bin',

    [Parameter(ParameterSetName = 'Server')]
    [string]$ServiceName = 'postgresql-x64-18'
)

$ErrorActionPreference = 'Stop'
$psql = Join-Path $PsqlFolder 'psql.exe'
$role = 'tinapayanpreweigh'
$database = 'tinapayanpreweigh'
$port = 5432
$pgpass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'

if (-not (Test-Path $psql)) {
    throw "psql.exe isn't in $PsqlFolder. Pass -PsqlFolder with the folder PostgreSQL 18's bin is in."
}

if ($Server) {
    $principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Run -Server in an administrator PowerShell: it changes PostgreSQL''s settings and Windows Firewall.'
    }

    function Invoke-AsPostgres([string]$Sql) {
        $result = & $psql -h localhost -U postgres -d postgres -v ON_ERROR_STOP=1 -At -c $Sql
        if ($LASTEXITCODE -ne 0) {
            throw "psql failed (exit code $LASTEXITCODE) running: $Sql"
        }
        return $result
    }

    # 1. Every address, so the other PCs reach it; pg_hba.conf still decides who may connect.
    if ((Invoke-AsPostgres 'SHOW listen_addresses') -eq '*') {
        Write-Host 'PostgreSQL listens on every address already.'
    }
    else {
        Invoke-AsPostgres "ALTER SYSTEM SET listen_addresses = '*'" | Out-Null
        Write-Host 'PostgreSQL will listen on every address once restarted.'
    }

    # 2. The role, to its database, from the local subnet only, with its password.
    $hba = Invoke-AsPostgres 'SHOW hba_file'
    $line = "host    $database    $role    samenet    scram-sha-256"
    if ((Get-Content $hba) -match "^\s*host\s+$database\s+$role\s+samenet\s") {
        Write-Host "pg_hba.conf lets $role in from the local subnet already."
    }
    else {
        Add-Content -Path $hba -Value @('', '# TinapayanPreweigh: its role, to its database, from the shop''s network (scripts/Setup-Network.ps1).', $line) -Encoding ascii
        Write-Host "Added to ${hba}: $line"
    }

    # 3. The port, to the local subnet, on private networks only.
    $ruleName = 'TinapayanPreweigh database (PostgreSQL)'
    if (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue) {
        Write-Host "The firewall rule '$ruleName' is there already."
    }
    else {
        New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $port -Profile Private -RemoteAddress LocalSubnet -Action Allow | Out-Null
        Write-Host "Added the firewall rule '$ruleName': TCP $port from the local subnet, private networks only."
    }

    # 4. listen_addresses takes a restart; pg_hba.conf a reload, which the restart does too.
    Write-Host "Restarting $ServiceName..."
    Restart-Service -Name $ServiceName
    $addresses = (Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' }).IPAddress
    Write-Host ''
    Write-Host "Done. The other PCs reach this one as $env:COMPUTERNAME, or $($addresses -join ', ')."
    Write-Host "On each, run: powershell -ExecutionPolicy Bypass -File scripts\Setup-Network.ps1 -Client -ServerHost $env:COMPUTERNAME"
    Write-Host "It asks for $role's password: the end of the $role line in $pgpass on this PC."
    return
}

# -Client: the password for the server's name, then the app pointed there.
$secure = Read-Host -AsSecureString "$role's password (the end of its line in pgpass.conf on $ServerHost)"
$password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
if ($password -notmatch '^[A-Za-z0-9]+$') {
    throw 'That isn''t the password Setup-Database.ps1 made: it''s letters and digits only.'
}

New-Item -ItemType Directory -Force (Split-Path $pgpass) | Out-Null
$existing = if (Test-Path $pgpass) { Get-Content $pgpass } else { @() }
$kept = @($existing | Where-Object { $_ -notmatch "^$([regex]::Escape($ServerHost)):${port}:\*:${role}:" })
Set-Content -Path $pgpass -Value ($kept + "${ServerHost}:${port}:*:${role}:$password") -Encoding ascii
Write-Host "Added $role's password for $ServerHost to $pgpass."

if (-not (Test-Path $AppSettings)) {
    throw "There's no appsettings.json at $AppSettings. Pass -AppSettings with the one Preweigh runs with."
}

$settings = Get-Content $AppSettings -Raw | ConvertFrom-Json
$settings.ConnectionStrings.Default = "Host=$ServerHost;Database=$database;Username=$role"
$settings | ConvertTo-Json -Depth 5 | Set-Content -Path $AppSettings -Encoding utf8
Write-Host "Pointed $AppSettings at $ServerHost. Build or copy it beside the app for it to take effect."

$answer = & $psql -h $ServerHost -p $port -U $role -d $database -At -c 'SELECT count(*) FROM component_groups'
if ($LASTEXITCODE -ne 0) {
    throw "The database on $ServerHost didn't answer. Check that -Server was run there, that both PCs are on the same private network, and the password."
}

Write-Host "Done: the database on $ServerHost answered ($answer component groups)."
