<#
.SYNOPSIS
    Sets MMS Server up on the PC that holds its database: MMS's role, the service's password file and settings, its
    certificate, the firewall rule, and the Windows service.

.DESCRIPTION
    Run it once, in an administrator PowerShell, on the PC with PostgreSQL 19 (docs/plan/server.md). It's safe to run
    again: what's there already is kept.

      1. Runs Setup-Database.ps1 for the role tinapayanmms, its password going in the service's own password file,
         %ProgramData%\TinapayanMMS\Server\pgpass.conf, and writes the server's settings beside it (server.json): the
         database's connection, which names that file, and PostgreSQL's port when it isn't 5432. The database is
         tinapayan, which the business's apps share, each in its own section (the repository's docs/adr/0004): where MMS had
         one to itself, tinapayanmms, MMS Server moves the data in as it next starts. A postgres password given
         is kept for the next time, as setup keeps the one it makes (%ProgramData%\Tinapayan\Postgres\pgpass.conf,
         for administrators alone, the repository's docs/adr/0003), so it's never asked again on this PC.
      2. Lets only the service (NT SERVICE\TinapayanMMSServer), SYSTEM and Administrators read that folder, and the
         backups folder, %ProgramData%\TinapayanMMS\Backups: each backup is the whole database (docs/adr/0031).
      3. Makes the server's certificate there (docs/adr/0003), and prints its fingerprint: each PC compares it with the
         one it's shown before trusting the server. Setup shows it too, from HKLM\Software\TinapayanMMS.
      4. Opens port 5292 to the local subnet on private networks (Windows Firewall rules): TCP for HTTPS, and UDP for
         setup's question on the network, which the service answers (docs/adr/0030).
      5. Installs and starts the Windows service TinapayanMMSServer, starting with Windows, run by its own virtual account
         (with -NoStart, it's left for setup to start once the database is up to date).

    Setup (TinapayanMMS-Setup.exe, docs/adr/0031) sets the server up itself as it installs it; run this by hand to set a
    server up again, or one installed some other way. What's there already is kept.

.PARAMETER ServerExe
    MMS Server's executable. Defaults to the installed one, Program Files\TinapayanMMS\Server\TinapayanMMS.Server.exe.

.PARAMETER Port
    The port MMS Server listens on. Defaults to 5292.

.PARAMETER Database
    The database MMS Server keeps the business's data in. Defaults to tinapayan, the one the business's apps share.

.PARAMETER PostgresBin
    PostgreSQL's bin folder, with psql. Defaults to PostgreSQL 19's.

.PARAMETER PostgresPort
    The port PostgreSQL 19 listens on. Defaults to 5432, PostgreSQL's own, which MMS Server reaches it on without naming
    it, and setup installs it on (docs/adr/0031).

.PARAMETER PostgresPassword
    The postgres superuser's password. Without it, Setup-Database.ps1 reads the one setup keeps, or this user's
    pgpass.conf, or psql asks. One given is kept, for administrators alone.

.PARAMETER RolePassword
    The tinapayanmms role's password, when the role is there already and the service hasn't got it.

.PARAMETER NoStart
    Leaves the service stopped, for the database to be brought up to date first (TinapayanMMS.Server.exe
    --update-database), as setup does (docs/adr/0031).

#>
[CmdletBinding()]
param(
    [string]$ServerExe = (Join-Path $env:ProgramFiles 'TinapayanMMS\Server\TinapayanMMS.Server.exe'),
    [int]$Port = 5292,
    [string]$Database = 'tinapayan',
    [string]$Role = 'tinapayanmms',
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [int]$PostgresPort,
    [string]$PostgresPassword,
    [string]$RolePassword,
    [switch]$ResetUnknownRolePassword,
    [switch]$NonInteractive,
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this in an administrator PowerShell: it sets up a Windows service and a firewall rule.'
}

if (-not (Test-Path -LiteralPath $ServerExe)) {
    throw "MMS Server isn't at $ServerExe. Install it first, or name it with -ServerExe."
}

$serviceName = 'TinapayanMMSServer'
$folder = Join-Path $env:ProgramData 'TinapayanMMS\Server'
$passFile = Join-Path $folder 'pgpass.conf'
New-Item -ItemType Directory -Force -Path $folder | Out-Null

# PostgreSQL's port: 5432, its own, unless one is given. Never the one its installation names in the registry, which
# goes stale: EDB's installer writes it once, and a PostgreSQL moved to 5432 after (as a new major version is, put
# beside the old one on 5433 first) still names 5433 there.
if (-not $PostgresPort) { $PostgresPort = 5432 }
Write-Host "PostgreSQL 19 is on port $PostgresPort."

# 1. The role, its password in the service's own file, and the server's settings naming it.
$databaseSetup = @{ Database = $Database; Role = $Role; Port = $PostgresPort; PgPassFile = $passFile; PostgresBin = $PostgresBin; NonInteractive = [bool]$NonInteractive }
if ($PostgresPassword) { $databaseSetup.PostgresPassword = $PostgresPassword }
if ($RolePassword) { $databaseSetup.RolePassword = $RolePassword }
if ($ResetUnknownRolePassword) { $databaseSetup.ResetUnknownRolePassword = $true }
& (Join-Path $PSScriptRoot 'Setup-Database.ps1') @databaseSetup
$connection = "Host=localhost;$(if ($PostgresPort -ne 5432) { "Port=$PostgresPort;" })Database=$Database;Username=$Role;Passfile=$passFile"
$settings = @{
    ConnectionStrings = @{ Default = $connection }
    Server = @{ DataFolder = $folder }
}
# Where the data is moved from as MMS Server starts, when the shared database holds none of it yet.
if ($Database -eq 'tinapayan') { $settings.Database = @{ MoveFrom = 'tinapayanmms' } }
$settings = $settings | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path $folder 'server.json'), $settings)
# The sign that the server is set up, where setup reads it before it has an administrator's rights: it can't read this folder.
$installKey = 'HKLM:\Software\TinapayanMMS'
if (-not (Test-Path -LiteralPath $installKey)) { New-Item -Path $installKey | Out-Null }
New-ItemProperty -LiteralPath $installKey -Name ServerConfigured -PropertyType DWord -Value 1 -Force | Out-Null

# The postgres password given, kept for the next setup, as setup keeps the one it makes: for administrators and SYSTEM
# alone, its line for any port (this PC has one PostgreSQL 19), so no setup of the business's apps asks for it again. A folder there someone else made is
# taken away first, as anyone may make one in ProgramData.
if ($PostgresPassword) {
    $shared = Join-Path $env:ProgramData 'Tinapayan'
    $keptFolder = Join-Path $shared 'Postgres'
    foreach ($keeper in @{ Path = $shared; Users = @('*S-1-5-32-545:RX') }, @{ Path = $keptFolder; Users = @() }) {
        if (Test-Path -LiteralPath $keeper.Path) {
            $owner = (Get-Acl -LiteralPath $keeper.Path).GetOwner([Security.Principal.SecurityIdentifier]).Value
            if ($owner -notin 'S-1-5-18', 'S-1-5-32-544') { Remove-Item -LiteralPath $keeper.Path -Recurse -Force }
        }
        New-Item -ItemType Directory -Force -Path $keeper.Path | Out-Null
        & icacls $keeper.Path /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' @($keeper.Users) | Out-Null
        if (-not $LASTEXITCODE) { & icacls $keeper.Path /setowner '*S-1-5-32-544' | Out-Null }
        if ($LASTEXITCODE) { throw "Couldn't set who may read $($keeper.Path) ($LASTEXITCODE)." }
    }
    $escaped = $PostgresPassword.Replace('\', '\\').Replace(':', '\:')
    [IO.File]::WriteAllText((Join-Path $keptFolder 'pgpass.conf'), "localhost:*:*:postgres:$escaped`r`n", [Text.UTF8Encoding]::new($false))
    $sharedKey = 'HKLM:\Software\Tinapayan'
    if (-not (Test-Path -LiteralPath $sharedKey)) { New-Item -Path $sharedKey | Out-Null }
    New-ItemProperty -LiteralPath $sharedKey -Name PostgresPasswordKept -PropertyType DWord -Value 1 -Force | Out-Null
    Write-Host "Kept the postgres password in $keptFolder, for this PC's administrators."
}

# 2. Only the service, SYSTEM and Administrators can read what's in the folder: the role's password and the certificate's key.
& icacls $folder /inheritance:r /grant:r "SYSTEM:(OI)(CI)F" "Administrators:(OI)(CI)F" "NT SERVICE\$($serviceName):(OI)(CI)M" | Out-Null
if ($LASTEXITCODE) { throw "Couldn't set who may read $folder ($LASTEXITCODE)." }
#    The backups the same way, the ones there already included: each is the whole database, which no other Windows user
#    of this PC may read, nor add a file among them for Undo-Update.ps1 to restore.
$backups = Join-Path $env:ProgramData 'TinapayanMMS\Backups'
New-Item -ItemType Directory -Force -Path $backups | Out-Null
& icacls $backups /inheritance:r /grant:r "SYSTEM:(OI)(CI)F" "Administrators:(OI)(CI)F" "NT SERVICE\$($serviceName):(OI)(CI)M" | Out-Null
if ($LASTEXITCODE) { throw "Couldn't set who may read $backups ($LASTEXITCODE)." }

# 3. The certificate, made by the server itself, and its fingerprint, which setup's last page shows from HKLM.
$fingerprint = & $ServerExe --fingerprint "--Server:DataFolder=$folder"
if ($LASTEXITCODE) { throw "MMS Server couldn't make its certificate ($LASTEXITCODE)." }
New-ItemProperty -LiteralPath $installKey -Name ServerCertificateFingerprint -PropertyType String -Value "$fingerprint".Trim() -Force | Out-Null

# 4. The firewall rules: the server's port, from the business's own network only, TCP for HTTPS and UDP for setup's question.
#    Setup makes ones of the same display names, which are kept.
if (-not (Get-NetFirewallRule -Name $serviceName -ErrorAction SilentlyContinue) -and
    -not (Get-NetFirewallRule -DisplayName 'TinapayanMMS Server' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name $serviceName -DisplayName 'TinapayanMMS Server' -Direction Inbound -Protocol TCP -LocalPort $Port `
        -RemoteAddress LocalSubnet -Profile Private -Action Allow | Out-Null
}
$discoveryRule = "$($serviceName)Discovery"
if (-not (Get-NetFirewallRule -Name $discoveryRule -ErrorAction SilentlyContinue) -and
    -not (Get-NetFirewallRule -DisplayName 'TinapayanMMS Server (setup finding it)' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name $discoveryRule -DisplayName 'TinapayanMMS Server (setup finding it)' -Direction Inbound -Protocol UDP `
        -LocalPort $Port -RemoteAddress LocalSubnet -Profile Private -Action Allow | Out-Null
}

# 5. The service, by its own virtual account, starting with Windows.
if (-not (Get-Service -Name $serviceName -ErrorAction SilentlyContinue)) {
    & sc.exe create $serviceName binPath= "`"$ServerExe`"" start= auto obj= "NT SERVICE\$serviceName" DisplayName= 'TinapayanMMS Server' | Out-Null
    if ($LASTEXITCODE) { throw "Couldn't install the service ($LASTEXITCODE)." }
    & sc.exe description $serviceName 'MMS Server: the TinapayanMMS app on every PC reaches its database through it.' | Out-Null
}

if ($NoStart) {
    Write-Host 'MMS Server is set up, and left stopped for setup to start once the database is up to date.'
}
else {
    # The data brought up to the server's version first (moved into the shared database, where it's still in its own), as
    # setup does: that can take longer than Windows gives a service to start. One running already starts again, on the
    # settings just written.
    Stop-Service -Name $serviceName
    & $ServerExe --update-database "--Server:DataFolder=$folder"
    if ($LASTEXITCODE) { throw "MMS Server couldn't bring $Database up to its version ($LASTEXITCODE), so it wasn't started." }
    Start-Service -Name $serviceName
    Write-Host "MMS Server is running on port $Port."
}
Write-Host ''
Write-Host "Its certificate's fingerprint, for each PC to compare before trusting it:"
Write-Host "    $fingerprint"
