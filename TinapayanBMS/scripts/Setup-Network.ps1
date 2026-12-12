<#
.SYNOPSIS
    Lets several PCs share TinapayanBMS's one database: opens it to the shop's network on the PC that holds it, and
    points another PC's TinapayanBMS at it.

.DESCRIPTION
    Run it twice: once with -Server on the PC whose PostgreSQL 19 server holds the database (where Setup-Database.ps1 ran),
    then once with -Client on each other PC that runs TinapayanBMS. It's safe to run again: what's already set is left alone.

    -Server, in an administrator PowerShell (it changes PostgreSQL's settings and Windows Firewall):
      1. Has PostgreSQL listen on every address, not only this PC's own (listen_addresses = '*', by ALTER SYSTEM).
      2. Lets the tinapayanbms role reach the tinapayanbms database from the local subnet, with its password
         (a "host ... samenet scram-sha-256" line in pg_hba.conf).
      3. Opens TCP port 5432 to the local subnet on private networks (a Windows Firewall rule).
      4. Restarts the PostgreSQL service, which listen_addresses needs, and says this PC's name and addresses.
    The role's password is in this PC's %APPDATA%\postgresql\pgpass.conf (the tinapayanbms line); each client needs it.

    -Client, on another PC:
      1. Asks for the role's password, and adds it to this Windows user's pgpass.conf for the server's name, so no
         connection string carries it.
      2. Points the installed TinapayanBMS at the server: the Server line of the installation.ini the MSI wrote beside the
         app (-InstallFolder), and the server the MSI keeps for its next update (HKLM\Software\TinapayanBMS). The MSI's
         Database page sets the same on an install; this is for a PC installed before the server was known.
      3. Checks that the database answers.
    -Client changes Program Files and HKLM, so it needs an administrator PowerShell, run as the Windows user who opens the
    app (whose pgpass.conf gets the password).

.PARAMETER Server
    This PC holds the database: open it to the network.

.PARAMETER Client
    This PC runs TinapayanBMS against the database on -ServerHost.

.PARAMETER ServerHost
    With -Client: the name or address of the PC holding the database, as this PC reaches it ("office-pc", "192.168.1.20").

.PARAMETER InstallFolder
    With -Client: where the MSI installed TinapayanBMS. Defaults to Program Files\TinapayanBMS.

.PARAMETER PsqlFolder
    Where psql.exe is. Defaults to PostgreSQL 19's install folder.

.PARAMETER ServiceName
    With -Server: PostgreSQL's Windows service. Defaults to the PostgreSQL 19 installer's.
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
    [string]$InstallFolder = (Join-Path $env:ProgramFiles 'TinapayanBMS'),

    [string]$PsqlFolder = 'C:\Program Files\PostgreSQL\19\bin',

    [Parameter(ParameterSetName = 'Server')]
    [string]$ServiceName = 'postgresql-x64-19'
)

$ErrorActionPreference = 'Stop'
$psql = Join-Path $PsqlFolder 'psql.exe'
$role = 'tinapayanbms'
$database = 'tinapayanbms'
$port = 5432
$pgpass = Join-Path $env:APPDATA 'postgresql\pgpass.conf'

if (-not (Test-Path $psql)) {
    throw "psql.exe isn't in $PsqlFolder. Pass -PsqlFolder with the folder PostgreSQL 19's bin is in."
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
        Add-Content -Path $hba -Value @('', '# TinapayanBMS: its role, to its database, from the shop''s network (scripts/Setup-Network.ps1).', $line) -Encoding ascii
        Write-Host "Added to ${hba}: $line"
    }

    # 3. The port, to the local subnet, on private networks only.
    $ruleName = 'TinapayanBMS database (PostgreSQL)'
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

if (-not (Test-Path (Join-Path $InstallFolder 'TinapayanBMS.Maui.exe'))) {
    throw "TinapayanBMS isn't installed in $InstallFolder. Install its MSI (its Database page can name the server itself), or pass -InstallFolder."
}

# The Server line under [Database], in place of any there was; the database's name as the MSI set it.
$ini = Join-Path $InstallFolder 'installation.ini'
$lines = @(if (Test-Path $ini) { Get-Content $ini } else { '[Database]' })
$section = ''
$kept = foreach ($line in $lines) {
    if ($line -match '^\s*\[(.+)\]\s*$') { $section = $Matches[1] }
    if ($section -eq 'Database' -and $line -match '^\s*Server\s*=') { continue }
    $line
}
if (-not ($kept -match '^\s*\[Database\]\s*$')) { $kept = @($kept) + '[Database]' }
$at = [array]::IndexOf(@($kept), ($kept -match '^\s*\[Database\]\s*$' | Select-Object -First 1))
$kept = @($kept)[0..$at] + "Server=$ServerHost" + @($kept | Select-Object -Skip ($at + 1))
Set-Content -Path $ini -Value $kept -Encoding ascii
New-Item -Path 'HKLM:\Software\TinapayanBMS' -Force | Out-Null
Set-ItemProperty -Path 'HKLM:\Software\TinapayanBMS' -Name DatabaseServer -Value $ServerHost
if ($name = (Get-ItemProperty -LiteralPath 'HKLM:\Software\TinapayanBMS' -Name DatabaseName -ErrorAction SilentlyContinue).DatabaseName) {
    $database = $name
}
Write-Host "Pointed TinapayanBMS in $InstallFolder at $ServerHost ($ini). It takes effect the next time the app opens."

$answer = & $psql -h $ServerHost -p $port -U $role -d "dbname=$database options=-csearch_path=bms,public" -At -c 'SELECT count(*) FROM component_groups'
if ($LASTEXITCODE -ne 0) {
    throw "The database on $ServerHost didn't answer. Check that -Server was run there, that both PCs are on the same private network, and the password."
}

Write-Host "Done: the database on $ServerHost answered ($answer component groups)."
