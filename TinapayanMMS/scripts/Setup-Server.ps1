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
      4. Opens TCP port 5292 to the local subnet on private networks (a Windows Firewall rule).
      5. Installs and starts the Windows service TinapayanMMSServer, starting with Windows, run by its own virtual account.

    The MSI's Server feature installs the server's files, the service and the firewall rule; run this once after its first
    install for the rest. What the MSI made is kept.

.PARAMETER ServerExe
    MMS Server's executable. Defaults to the installed one, Program Files\TinapayanMMS\Server\TinapayanMMS.Server.exe.

.PARAMETER Port
    The port MMS Server listens on. Defaults to 5292.
#>
[CmdletBinding()]
param(
    [string]$ServerExe = (Join-Path $env:ProgramFiles 'TinapayanMMS\Server\TinapayanMMS.Server.exe'),
    [int]$Port = 5292,
    [string]$Database = 'tinapayanmms',
    [string]$Role = 'tinapayanmms'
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

# 1. The role, its password in the service's own file, and the server's settings naming it.
& (Join-Path $PSScriptRoot 'Setup-Database.ps1') -Database $Database -Role $Role -PgPassFile $passFile
$settings = @{
    ConnectionStrings = @{ Default = "Host=localhost;Database=$Database;Username=$Role;Passfile=$passFile" }
    Server = @{ DataFolder = $folder }
} | ConvertTo-Json -Depth 4
[IO.File]::WriteAllText((Join-Path $folder 'server.json'), $settings)

# 2. Only the service, SYSTEM and Administrators can read what's in the folder: the role's password and the certificate's key.
& icacls $folder /inheritance:r /grant:r "SYSTEM:(OI)(CI)F" "Administrators:(OI)(CI)F" "NT SERVICE\$($serviceName):(OI)(CI)M" | Out-Null
if ($LASTEXITCODE) { throw "Couldn't set who may read $folder ($LASTEXITCODE)." }

# 3. The certificate, made by the server itself, and its fingerprint.
$fingerprint = & $ServerExe --fingerprint "--Server:DataFolder=$folder"
if ($LASTEXITCODE) { throw "MMS Server couldn't make its certificate ($LASTEXITCODE)." }

# 4. The firewall rule: the server's port, from the shop's own network only. The MSI's Server feature makes one of the same
#    display name, which is kept.
if (-not (Get-NetFirewallRule -Name $serviceName -ErrorAction SilentlyContinue) -and
    -not (Get-NetFirewallRule -DisplayName 'TinapayanMMS Server' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name $serviceName -DisplayName 'TinapayanMMS Server' -Direction Inbound -Protocol TCP -LocalPort $Port `
        -RemoteAddress LocalSubnet -Profile Private -Action Allow | Out-Null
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
