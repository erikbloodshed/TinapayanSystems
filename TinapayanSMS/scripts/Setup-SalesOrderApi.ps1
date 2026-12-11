<#
.SYNOPSIS
    Sets up the Sales Order API's Windows service on this PC, the one that holds the database: its key, the role it reads
    the database as, and that role's password. Run it in an administrator PowerShell.

.DESCRIPTION
    The Sales Order API comes with the app's MSI, as a Windows service its Sales Order API feature installs, on the PC
    that holds the database only: tick it on the MSI's features page, or msiexec /i <msi> ADDLOCAL=ALL, once. Each later
    MSI updates it with the app, keeping the feature. This gives the service what it knows of this PC, once, as
    TinapayanRMS's Setup-RecipeApi.ps1 does for its Recipe API:

    - %ProgramData%\TinapayanSMS\SalesOrderApi, which only the administrators, SYSTEM and the service (NT SERVICE\
      TinapayanSMSSalesOrderApi) can read; every user can open it to reach its logs folder, which they can read.
    - salesorderapi.json there, with the key TinapayanBMS sends (SalesOrderApi:Key) and the role it reads as
      (Database:ReadOnlyUser), set on what the file already holds, so any other setting in it stays. A first setup makes
      the key and shows it, to go into TinapayanBMS's Settings > Sales Order API on each PC that takes the orders.
      Running it again keeps the key and the role that are there.
    - pgpass.conf there, with the role's line from this Windows user's own %APPDATA%\postgresql\pgpass.conf, as the
      service has no profile of its own. New-DatabaseReader.ps1 put the reader's there; when it gives the role a new
      password, run this again to copy it.

    It then restarts the service and checks that the service itself is what listens on the port and that it answers with
    the key. The MSI opens the port to the local subnet, on private networks only.

.PARAMETER ReadOnlyUser
    The PostgreSQL role the API reads the database as, such as tinapayansms_reader, which New-DatabaseReader.ps1 makes:
    one that can read and never write. Kept in salesorderapi.json, so running this again without it keeps the one set.
    With none ever set, the API reads as the app's own role, in read-only transactions.

.PARAMETER PasswordFile
    The pgpass.conf to copy the role's password from. Defaults to this Windows user's, which is where
    New-DatabaseReader.ps1 and Setup-Database.ps1 put it.
#>
[CmdletBinding()]
param(
    [string]$ReadOnlyUser,
    [string]$PasswordFile = (Join-Path $env:APPDATA 'postgresql\pgpass.conf')
)

$ErrorActionPreference = 'Stop'
$serviceName = 'TinapayanSMSSalesOrderApi'
$serviceAccount = "NT SERVICE\$serviceName"
$dataFolder = Join-Path $env:ProgramData 'TinapayanSMS\SalesOrderApi'
$settingsFile = Join-Path $dataFolder 'salesorderapi.json'
$servicePasswordFile = Join-Path $dataFolder 'pgpass.conf'
$logs = Join-Path $dataFolder 'logs'

function Read-Json([string]$Path, [string]$What) {
    try {
        Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    }
    catch {
        throw "Couldn't read $Path, $What`: $($_.Exception.Message)"
    }
}

function Set-Setting($Settings, [string]$Section, [string]$Name, [string]$Value) {
    if (-not $Settings.$Section) {
        $Settings | Add-Member -NotePropertyName $Section -NotePropertyValue ([pscustomobject]@{}) -Force
    }
    $Settings.$Section | Add-Member -NotePropertyName $Name -NotePropertyValue $Value -Force
}

function Write-Utf8([string]$Path, [string]$Text) {
    # Without a byte order mark, which is what PowerShell 5.1's own UTF-8 would put at the start of the file.
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding $false))
}

function New-ApiKey {
    $bytes = New-Object byte[] 32
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $random.GetBytes($bytes)
    }
    finally {
        $random.Dispose()
    }
    -join ($bytes | ForEach-Object { $_.ToString('x2') })
}

function Invoke-Icacls([string[]]$Arguments) {
    & icacls.exe @Arguments | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "icacls $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

# The process listening on the port, or none.
function Get-PortOwner([int]$Port) {
    Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue |
        Select-Object -ExpandProperty OwningProcess -First 1
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw 'Setting up the Sales Order API needs an administrator: open PowerShell as an administrator and run this again.'
}

$service = Get-CimInstance Win32_Service -Filter "Name = '$serviceName'"
if (-not $service) {
    throw "The Sales Order API isn't installed on this PC. Install the app's MSI with it, in this administrator PowerShell: msiexec /i <the msi> ADDLOCAL=ALL (or tick Sales Order API on its features page, from Settings > Apps > TinapayanSMS > Modify). Then run this again."
}
$installFolder = Split-Path -Parent ($service.PathName.Trim('"'))

# Read before anything changes: a file that can't be read might hold a key TinapayanBMS already uses, so it isn't
# replaced.
$settings = $null
if (Test-Path -LiteralPath $settingsFile) {
    $settings = Read-Json $settingsFile "which holds the Sales Order API's key. Put it right or delete it, then run this again"
}
if (-not $settings) {
    $settings = [pscustomobject]@{}
}
$key = $settings.SalesOrderApi.Key
$readsAs = $settings.Database.ReadOnlyUser
if ($ReadOnlyUser) {
    $readsAs = $ReadOnlyUser.Trim()
}

# The role it signs in as: the reader, or else the app's own, as appsettings.json beside the service names it.
$signsInAs = $readsAs
if (-not $signsInAs) {
    $connection = (Read-Json (Join-Path $installFolder 'appsettings.json') 'the database the Sales Order API reads. Install the MSI again to put it back').ConnectionStrings.Default
    if ($connection -match '(?i)(?:^|;)\s*(?:Username|User ID|UserId|User)\s*=\s*([^;]+)') {
        $signsInAs = $Matches[1].Trim()
    }
    else {
        throw "Couldn't find the role the app signs in as in $installFolder\appsettings.json."
    }
}

# Its password, from this user's file: pgpass.conf's lines are host:port:database:role:password.
$passwordLines = @()
if (Test-Path -LiteralPath $PasswordFile) {
    $passwordLines = @(Get-Content -LiteralPath $PasswordFile | Where-Object { ($_ -split ':')[3] -ceq $signsInAs })
}
if (-not $passwordLines) {
    if ($readsAs) {
        throw "$PasswordFile has no password for $signsInAs. Run New-DatabaseReader.ps1 first, as this Windows user, or pass -PasswordFile."
    }
    throw "$PasswordFile has no password for $signsInAs. Run Setup-Database.ps1 first, as this Windows user, or pass -PasswordFile."
}

# The port it listens on: 5291, or the one its settings give Kestrel.
$port = 5291
if ("$($settings.Kestrel.Endpoints.Http.Url)" -match ':(\d+)/?$') {
    $port = [int]$Matches[1]
}

# The folder only the administrators, SYSTEM and the service can read, which every user can open (this folder only: list
# and traverse) to reach the logs, which the service writes and every user can read. What it held before is reset to
# follow it. Made before the files, so they're never readable by more.
New-Item -ItemType Directory -Force -Path $logs | Out-Null
Invoke-Icacls @($dataFolder, '/inheritance:r', '/grant:r', '*S-1-5-32-544:(OI)(CI)F', '*S-1-5-18:(OI)(CI)F', "${serviceAccount}:(OI)(CI)RX", '*S-1-5-32-545:(RX)')
Invoke-Icacls @("$dataFolder\*", '/reset', '/T', '/C', '/Q')
Invoke-Icacls @($logs, '/grant', "${serviceAccount}:(OI)(CI)M", '*S-1-5-32-545:(OI)(CI)RX')

$isNewKey = -not $key
if ($isNewKey) {
    $key = New-ApiKey
}
Set-Setting $settings 'SalesOrderApi' 'Key' $key
if ($readsAs) {
    Set-Setting $settings 'Database' 'ReadOnlyUser' $readsAs
}
Write-Utf8 $settingsFile ($settings | ConvertTo-Json -Depth 10)
Write-Utf8 $servicePasswordFile (($passwordLines -join "`n") + "`n")

Write-Host 'Starting the Sales Order API...'
Restart-Service -Name $serviceName

# Asked as TinapayanBMS asks, with the key read where it is rather than printed, and only once the service's own process
# is the one on the port: another copy listening there could answer too. Only the status code is shown.
$answer = $null
$holder = $null
$servicePid = $null
for ($attempt = 0; $attempt -lt 20 -and $answer -ne 200; $attempt++) {
    Start-Sleep -Seconds 1
    $servicePid = (Get-CimInstance Win32_Service -Filter "Name = '$serviceName'").ProcessId
    $holder = Get-PortOwner $port
    if (-not $holder -or $holder -ne $servicePid) {
        continue
    }
    try {
        $answer = (Invoke-WebRequest "http://localhost:$port/api/v1/status" -Headers @{ 'X-Api-Key' = $key } -UseBasicParsing -TimeoutSec 5).StatusCode
    }
    catch {
        if ($_.Exception.Response) {
            $answer = [int]$_.Exception.Response.StatusCode
        }
    }
}

if ($answer -ne 200) {
    $why = if ($holder -and $holder -ne $servicePid) {
        "Another program has port ${port}: $((Get-Process -Id $holder -ErrorAction SilentlyContinue).Path) (process $holder). Stop it, such as a Sales Order API run from source (dotnet run), then run this again."
    }
    elseif ($answer) {
        "It answered $answer. Its log in $logs says why."
    }
    else {
        "It didn't answer on port $port. Its log in $logs, or Windows' Event Viewer, says why."
    }
    throw "The Sales Order API's service isn't working yet. $why The settings are written: run this again once it's put right."
}

Write-Host ''
Write-Host "The Sales Order API is running as a Windows service, reading the database as $signsInAs."
if (-not $readsAs) {
    Write-Warning 'It reads the database as the app''s own role, in read-only transactions. To make it a role that can only read, run New-DatabaseReader.ps1, then this again with -ReadOnlyUser tinapayansms_reader.'
}
Write-Host "In TinapayanBMS, on each PC that takes the orders, open Settings > Sales Order API and type the address http://$($env:COMPUTERNAME):$port and the key."
if ($isNewKey) {
    Write-Host 'The Sales Order API has a new key. Paste it under Key there:'
    Write-Host "  $key"
}
else {
    Write-Host 'The Sales Order API kept its key, so TinapayanBMS needs no change. To copy the key, in an administrator PowerShell:'
    Write-Host "  (Get-Content '$settingsFile' -Raw | ConvertFrom-Json).SalesOrderApi.Key | Set-Clipboard"
}
