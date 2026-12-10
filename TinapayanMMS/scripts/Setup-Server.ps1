<#
.SYNOPSIS
    Sets MMS Server up on the PC that holds its database: MMS's role, the service's password file and settings, its
    certificate, the firewall rule, and the Windows service.

.DESCRIPTION
    Run it once, in an administrator PowerShell, on the PC with PostgreSQL 19 (docs/plan/server.md). It's safe to run
    again: what's there already is kept.

      1. Runs Setup-Database.ps1 for the role tinapayanmms, its password going in the service's own password file,
         %ProgramData%\TinapayanMMS\Server\pgpass.conf, and writes the server's settings beside it (server.json): the
         database's connection, which names that file.
      2. Lets only the service (NT SERVICE\TinapayanMMSServer), SYSTEM and Administrators read that folder.
      3. Makes the server's certificate there (docs/adr/0003), and prints its fingerprint: each PC compares it with the
         one it's shown before trusting the server.
      4. Opens port 5292 to the local subnet on private networks (Windows Firewall rules): TCP for HTTPS, and UDP for
         setup's question on the network, which the service answers (docs/adr/0030).
      5. Installs and starts the Windows service TinapayanMMSServer, starting with Windows, run by its own virtual account.

    The MSI's Server feature runs it on its first install (-FromInstaller), with the passwords its PostgreSQL page asked
    for. Run it by hand to set a server up again, or one installed some other way. What's there already is kept.

.PARAMETER ServerExe
    MMS Server's executable. Defaults to the installed one, Program Files\TinapayanMMS\Server\TinapayanMMS.Server.exe.

.PARAMETER Port
    The port MMS Server listens on. Defaults to 5292.

.PARAMETER PostgresBin
    PostgreSQL's bin folder, with psql. Defaults to PostgreSQL 19's.

.PARAMETER PostgresPassword
    The postgres superuser's password. Without it, Setup-Database.ps1 reads it from this user's pgpass.conf, or psql asks.

.PARAMETER RolePassword
    The tinapayanmms role's password, when the role is there already and the service hasn't got it.

.PARAMETER FromInstaller
    Run by the MSI's Server feature, as SYSTEM, with nobody to ask (installer\Package.wxs): the passwords come wrapped in
    = signs (=secret=), so a command line keeps one that starts with - or ends with a backslash; a password it needs and
    wasn't given stops it, saying which; and what it does is written to setup.log in the server's folder, the passwords
    taken out.
#>
[CmdletBinding()]
param(
    [string]$ServerExe = (Join-Path $env:ProgramFiles 'TinapayanMMS\Server\TinapayanMMS.Server.exe'),
    [int]$Port = 5292,
    [string]$Database = 'tinapayanmms',
    [string]$Role = 'tinapayanmms',
    [string]$PostgresBin = 'C:\Program Files\PostgreSQL\19\bin',
    [string]$PostgresPassword,
    [string]$RolePassword,
    [switch]$FromInstaller,
    [switch]$NonInteractive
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

if ($FromInstaller) {
    # The installer's passwords, unwrapped (=secret= is secret, == is none), then the setup itself, run in this process
    # (no command line of its own) with nothing to ask, written to setup.log as nobody watches it. The log's header holds
    # the installer's command line, so each password is taken out of it before it's left.
    $unwrap = { param($wrapped) if ($wrapped -match '^=(.*)=$') { $Matches[1] } else { $wrapped } }
    $postgres = & $unwrap $PostgresPassword
    $rolePassword = & $unwrap $RolePassword
    $log = Join-Path $folder 'setup.log'
    Start-Transcript -LiteralPath $log -Force | Out-Null
    try {
        & $PSCommandPath -ServerExe $ServerExe -Port $Port -Database $Database -Role $Role -PostgresBin $PostgresBin `
            -PostgresPassword $postgres -RolePassword $rolePassword -NonInteractive
    }
    finally {
        Stop-Transcript | Out-Null
        $text = [IO.File]::ReadAllText($log)
        foreach ($secret in @($PostgresPassword, $RolePassword, $postgres, $rolePassword) | Where-Object { $_ -and $_ -ne '==' }) {
            $text = $text.Replace($secret, '*****')
        }
        [IO.File]::WriteAllText($log, $text)
    }
    return
}

# 1. The role, its password in the service's own file, and the server's settings naming it.
$databaseSetup = @{ Database = $Database; Role = $Role; PgPassFile = $passFile; PostgresBin = $PostgresBin; NonInteractive = [bool]$NonInteractive }
if ($PostgresPassword) { $databaseSetup.PostgresPassword = $PostgresPassword }
if ($RolePassword) { $databaseSetup.RolePassword = $RolePassword }
& (Join-Path $PSScriptRoot 'Setup-Database.ps1') @databaseSetup
$settings = @{
    ConnectionStrings = @{ Default = "Host=localhost;Database=$Database;Username=$Role;Passfile=$passFile" }
    Server = @{ DataFolder = $folder }
} | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path $folder 'server.json'), $settings)
# The MSI's sign that the server is set up (SERVERCONFIGURED), where its pages can read it: they can't read this folder.
$installKey = 'HKLM:\Software\TinapayanMMS'
if (-not (Test-Path -LiteralPath $installKey)) { New-Item -Path $installKey | Out-Null }
New-ItemProperty -LiteralPath $installKey -Name ServerConfigured -PropertyType DWord -Value 1 -Force | Out-Null

# 2. Only the service, SYSTEM and Administrators can read what's in the folder: the role's password and the certificate's key.
& icacls $folder /inheritance:r /grant:r "SYSTEM:(OI)(CI)F" "Administrators:(OI)(CI)F" "NT SERVICE\$($serviceName):(OI)(CI)M" | Out-Null
if ($LASTEXITCODE) { throw "Couldn't set who may read $folder ($LASTEXITCODE)." }

# 3. The certificate, made by the server itself, and its fingerprint.
$fingerprint = & $ServerExe --fingerprint "--Server:DataFolder=$folder"
if ($LASTEXITCODE) { throw "MMS Server couldn't make its certificate ($LASTEXITCODE)." }

# 4. The firewall rules: the server's port, from the shop's own network only, TCP for HTTPS and UDP for setup's question.
#    The MSI's Server feature makes ones of the same display names, which are kept.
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

Start-Service -Name $serviceName
Write-Host "MMS Server is running on port $Port."
Write-Host ''
Write-Host "Its certificate's fingerprint, for each PC to compare before trusting it:"
Write-Host "    $fingerprint"
