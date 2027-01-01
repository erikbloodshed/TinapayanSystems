<#
.SYNOPSIS
Checks the app's window before an install, against MMS Server on a scratch database: the smoke run, the close question,
and both logs.

.DESCRIPTION
The window's checks no test makes (the suite never opens the app's window), run by hand before an install:

1. A scratch database, tinapayanmms_window, made afresh (never the dev database), and MMS Server started on it (the
   Debug build, as dotnet run --no-build runs it) on port 5293, which makes its tables as it starts.
2. The server seeded over its API, as the app would: the first administrator, a second user, units, a location, a
   supplier, an item, a purchase order saved with three lots come in on it (docs/adr/0045), and a draft wastage
   report, so each record screen has something to open.
3. The Debug app started on it (Server__Address, Server__Fingerprint), signed in as the administrator
   (TINAPAYANMMS_CHECK_USER), through the run-tinapayanmms driver, its window's web view driven without the mouse.
   With -Exe, that copy instead (a trial install, say) and the MMS Server beside it, as one of another version refuses
   it (docs/adr/0002). It starts at the sign-in panel, which has to ask for a user: the smoke run is left out then.
4. The driver's smoke run: every screen and Settings' tabs, then a record of each record screen; a step fails on the
   page's error bar, a screen's error panel, a red toast or a page error.
5. The close question: a new item named but not saved, then the title bar's Close, which has to ask about it and leave
   the window open; the question is answered No, and the window has to go.
6. The logs: an error or a fatal line the app's log or the server's output gained during the run fails; the app's
   warnings are listed.

Pass or fail is read from the page and the logs, never from shots. It runs beside an installed MMS Server, which holds
port 5292 and is never stopped, and stops only the server it started. It refuses to start while something answers on
its port, or while any copy of the app is running, as every copy of one Windows user shares the view state (the
certificates trusted among it) and the log. The scratch database is dropped at the end. Exits 1 when anything failed.

Needs Node.js (the driver installs playwright-core on first use), the local PostgreSQL 19 server with this user's
pgpass.conf for the tinapayanmms role, and a build of the solution (dotnet build TinapayanMMS.slnx).

.PARAMETER Exe
A copy of the app to check in place of the Debug build (TINAPAYANMMS_EXE), with the MMS Server that came with it: an
install's (its Server folder), or the one Build-Installer.ps1 published (artifacts\installer\app and service).

.PARAMETER KeepDatabase
Leave the scratch database there at the end, to look at.

.PARAMETER Port
The scratch server's HTTPS port: 5293, beside the installed MMS Server's 5292 (and setup's test copy's 5296).
#>
[CmdletBinding()]
param(
    [string]$Exe,
    [switch]$KeepDatabase,
    [ValidateRange(1024, 65535)]
    [int]$Port = 5293
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$driver = Join-Path $repo '.claude\skills\run-tinapayanmms\driver.ps1'
$psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'
$database = 'tinapayanmms_window'
$address = "https://localhost:$Port"
$base = "$address/api/v1"
$adminPassword = 'check-password-1'
$failures = [Collections.Generic.List[string]]::new()

# The copies this check starts and stops, known by their files: an installed MMS Server has the same process name, and
# is left alone.
$appExe = if ($Exe) { (Resolve-Path -LiteralPath $Exe).Path }
          else { Join-Path $repo 'src\TinapayanMMS.Maui\bin\Debug\net11.0-windows10.0.19041.0\win-x64\TinapayanMMS.Maui.exe' }
$serverExe = Join-Path $repo 'src\TinapayanMMS.Server\bin\Debug\net11.0\TinapayanMMS.Server.exe'
if ($Exe) {
    $folder = Split-Path -Parent $appExe
    $serverExe = (Join-Path $folder 'Server'), (Join-Path (Split-Path -Parent $folder) 'service') |
        ForEach-Object { Join-Path $_ 'TinapayanMMS.Server.exe' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $serverExe) {
        throw "There's no MMS Server beside $appExe, and one of another version refuses it (docs/adr/0002)."
    }
}

function Get-Copy([string]$Name, [string]$Path) {
    @(Get-Process -Name $Name -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Path })
}

function Test-Answering {
    $client = [Net.Sockets.TcpClient]::new()
    try { $client.ConnectAsync('localhost', $Port).Wait(1000) -and $client.Connected } catch { $false } finally { $client.Dispose() }
}

foreach ($copy in @(Get-Process -Name 'TinapayanMMS.Maui' -ErrorAction SilentlyContinue)) {
    throw "TinapayanMMS.Maui is running (process $($copy.Id), $($copy.Path)). Close it first, as every copy shares the view state and the log."
}
# An installed one that runs as the business's service is left alone, whichever copy is checked.
if (-not $Exe -and (Get-Copy 'TinapayanMMS.Server' $serverExe)) {
    throw "The Debug MMS Server is running. Stop it first: this check starts its own, on port $Port."
}
if (Test-Answering) {
    throw "Something answers on port $Port already. Stop it, or pass another -Port."
}
if (-not (Test-Path -LiteralPath $psql)) {
    throw "$psql isn't there: the check needs the local PostgreSQL 19 server."
}

function Invoke-Sql([string]$Sql) {
    & $psql -h localhost -U tinapayanmms -d postgres -w -At -v ON_ERROR_STOP=1 -c $Sql | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "psql failed on: $Sql" }
}

function Invoke-Driver([string[]]$Arguments) {
    $output = & pwsh -NoProfile -ExecutionPolicy Bypass -File $driver @Arguments 2>&1 | ForEach-Object { "$_" }
    [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
}

# The fingerprint of the certificate the scratch server answers with, as the app's FingerprintRules.Of makes it.
function Get-ServerFingerprint {
    $tcp = [Net.Sockets.TcpClient]::new('localhost', $Port)
    try {
        $tls = [Net.Security.SslStream]::new($tcp.GetStream(), $false, { $true })
        $tls.AuthenticateAsClient('localhost')
        $hash = [Security.Cryptography.SHA256]::HashData($tls.RemoteCertificate.GetRawCertData())
        ($hash | ForEach-Object { $_.ToString('X2') }) -join ':'
    }
    finally { $tcp.Dispose() }
}

# As the app asks: each request says its version, which has to be the server's (docs/adr/0002).
function Get-Headers([string]$Token) {
    $headers = @{ 'X-App-Version' = $script:version }
    if ($Token) { $headers.Authorization = "Bearer $Token" }
    $headers
}

function Get-Api([string]$Path, [string]$Token) {
    Invoke-RestMethod -Method Get -Uri "$base/$Path" -SkipCertificateCheck -Headers (Get-Headers $Token)
}

function Invoke-Api([string]$Path, [object]$Body, [string]$Token) {
    $headers = Get-Headers $Token
    Invoke-RestMethod -Method Post -Uri "$base/$Path" -SkipCertificateCheck -ContentType 'application/json' -Headers $headers -Body ($Body | ConvertTo-Json -Depth 8)
}

$appLog = Join-Path $env:LOCALAPPDATA 'TinapayanMMS\Maui\logs'
$started = Get-Date
$serverFolder = Join-Path ([IO.Path]::GetTempPath()) "tinapayanmms-window-server-$([Guid]::NewGuid().ToString('N'))"
$serverLog = "$serverFolder.log"
$server = $null
$version = $null

try {
    # 1. The scratch database and MMS Server on it.
    Write-Host "Making the scratch database $database..."
    Invoke-Sql "DROP DATABASE IF EXISTS $database WITH (FORCE)"
    Invoke-Sql "CREATE DATABASE $database"
    Write-Host "Starting MMS Server on it, on port $Port..."
    $env:ConnectionStrings__Default = "Host=localhost;Database=$database;Username=tinapayanmms"
    $env:Kestrel__Endpoints__Https__Url = $address
    # A copy's own server is given a data folder of this check's, so it reads none of the business's settings.
    $file, $arguments = if ($Exe) { $serverExe, "--Server:DataFolder=`"$(Join-Path $serverFolder 'Server')`"" }
                        else { 'dotnet', @('run', '--project', (Join-Path $repo 'src\TinapayanMMS.Server'), '--no-build') }
    $server = Start-Process $file -ArgumentList $arguments `
        -RedirectStandardOutput $serverLog -RedirectStandardError "$serverLog.err" -PassThru -WindowStyle Hidden
    Remove-Item Env:\ConnectionStrings__Default, Env:\Kestrel__Endpoints__Https__Url
    $giveUpAt = (Get-Date).AddMinutes(2)
    while (-not (Select-String -LiteralPath $serverLog -Pattern 'Application started' -Quiet -ErrorAction SilentlyContinue)) {
        if ($server.HasExited -or (Get-Date) -gt $giveUpAt) {
            throw "MMS Server didn't start. Its output is in $serverLog."
        }
        Start-Sleep -Seconds 1
    }
    $version = (Invoke-RestMethod "$address/status" -SkipCertificateCheck).version

    # 2. Something on every record screen.
    Write-Host 'Seeding it...'
    $today = Get-Date -Format 'yyyy-MM-dd'
    $later = { param($days) (Get-Date).AddDays($days).ToString('yyyy-MM-dd') }
    Invoke-Api 'accounts/first-administrator' @{ userName = 'checkadmin'; fullName = 'Check Admin'; password = $adminPassword; pcName = 'CHECK' } | Out-Null
    $admin = (Invoke-Api 'accounts/sign-in' @{ userName = 'checkadmin'; password = $adminPassword; pcName = 'CHECK' }).token
    Invoke-Api 'users' @{
        id = 0; userName = 'keeper'; fullName = 'Kim Keeper'; isAdministrator = $false; isActive = $true; newPassword = 'check-password-2'; openedSavedAt = $null
        rights = @(@{ area = 'Items'; canView = $true; canEdit = $false }, @{ area = 'StockControl'; canView = $true; canEdit = $true },
                   @{ area = 'PurchaseOrders'; canView = $true; canEdit = $false })
    } $admin | Out-Null
    Invoke-Api 'settings/units' @{ added = @(@{ id = 0; name = 'kilogram'; abbreviation = 'kg' }, @{ id = 0; name = 'bag'; abbreviation = 'bag' }); updated = @(); deleted = @() } $admin | Out-Null
    Invoke-Api 'settings/locations' @{ added = @(@{ id = 0; name = 'Chiller'; isActive = $true; sublocations = @('C1') }); updated = @(); deleted = @() } $admin | Out-Null
    Invoke-Api 'suppliers' @{ supplier = @{ id = 0; name = 'Mills Co'; isActive = $true }; openedSavedAt = $null } $admin | Out-Null
    Invoke-Api 'items' @{
        item = @{ id = 0; name = 'Bread Flour'; standardUnitId = 1; issuingUnitId = 2; issuingFactor = 25; defaultLocationId = 1; defaultSublocation = 'A1'
                  tracksExpiry = $true; shelfLifeDays = 90; isActive = $true; suppliers = @() }
        openedSavedAt = $null
    } $admin | Out-Null
    # Goods come in only on an order (docs/adr/0027), open as it's saved (docs/adr/0041).
    $keeper = (Invoke-Api 'accounts/sign-in' @{ userName = 'keeper'; password = 'check-password-2'; pcName = 'CHECK' }).token
    $orderId = (Invoke-Api 'purchase-orders' @{
        order = @{ id = 0; status = 'Placed'; orderedOn = $today; supplierId = 1; createdByUserId = 0; lines = @(@{ id = 0; itemId = 1; unitId = 1; quantity = 190; unitPrice = 50 }) }
        openedSavedAt = $null
    } $admin).id
    $orderLine = (Get-Api "purchase-orders/$orderId" $admin).lines[0].id
    $line = { param($lot, $kilos, $days, $location, $shelf) @{ id = 0; purchaseOrderLineId = $orderLine; itemId = 1; unitId = 1; quantity = $kilos; lotNumber = $lot
                                                                expiryDate = (& $later $days); locationId = $location; sublocation = $shelf; receivedOn = $today; reference = 'DR-1' } }
    Invoke-Api 'purchase-orders/stock' @{
        orderId = $orderId
        received = @((& $line 'LATE' 60 90 1 'A1'), (& $line 'SOON' 80 30 1 'B2'), (& $line 'COLD' 50 60 2 'C1'))
        openedSavedAt = (Get-Api "purchase-orders/$orderId" $admin).updatedAt
    } $admin | Out-Null
    Invoke-Api 'stock-adjustments' @{
        adjustment = @{ id = 0; kind = 'Wastage'; status = 'Draft'; adjustedOn = $today; remarks = 'Torn sack'; createdByUserId = 0
                        lines = @(@{ itemId = 1; lotId = 2; lotNumber = ''; locationId = 1; sublocation = 'B2'; before = 0; change = -3; wastageReason = 'Damaged' }) }
        openedSavedAt = $null
    } $keeper | Out-Null

    # 3. The app, signed in.
    Write-Host 'Starting the app...'
    # The scratch server's address over what the copy was built with or installed with (installation.ini).
    $env:Server__Address = $address
    # The scratch server's certificate, pinned for this run only, over installation.ini's (an installed MMS Server's):
    # what the app remembers trusting is left as it is.
    $env:Server__Fingerprint = Get-ServerFingerprint
    if ($Exe) {
        $env:TINAPAYANMMS_EXE = $appExe
    }
    else {
        $env:TINAPAYANMMS_CHECK_USER = 'checkadmin'
        $env:TINAPAYANMMS_CHECK_PASSWORD = $adminPassword
    }
    $launch = Invoke-Driver @('launch')
    if ($launch.ExitCode -ne 0) {
        $failures.Add("The app didn't start: $($launch.Output -join ' ')")
        throw 'The app did not start.'
    }

    # 4. Every screen.
    if ($Exe) {
        Write-Host 'A copy of its own starts at the sign-in panel: the smoke run is left out.'
        # Let in, the panel asks for a user name; refused, as another version than the server's, it says why instead.
        $panel = Invoke-Driver @('eval', "new Promise(says => { const look = () => { const why = document.querySelector('.sign-in-error'); document.querySelector('#sign-in-user-name') ? says('It asks for a user.') : why ? says(why.innerText) : setTimeout(look, 200); }; look(); })")
        Write-Host "  The panel: $($panel.Output -join ' ')"
        if (($panel.Output -join ' ') -notmatch 'It asks for a user') {
            $failures.Add("The sign-in panel doesn't ask for a user: $($panel.Output -join ' ')")
        }
    }
    else {
        Write-Host 'The smoke run...'
        $smoke = Invoke-Driver @('smoke')
        $smoke.Output | ForEach-Object { Write-Host "  $_" }
        if ($smoke.ExitCode -ne 0) {
            $failures.Add('The smoke run failed (above).')
        }

        # 5. The close question, with the new item Items opens on named but not saved.
        Write-Host 'The close question...'
        Invoke-Driver @('go', 'items') | Out-Null
        Start-Sleep -Seconds 2
        Invoke-Driver @('click', '#item-name') | Out-Null
        Invoke-Driver @('type', 'Unsaved Sugar') | Out-Null
        Invoke-Driver @('press', 'Tab') | Out-Null
        $close = Invoke-Driver @('close')
        if (($close.Output -join ' ') -notmatch 'Still open') {
            $failures.Add("Close didn't ask about the unsaved item: $($close.Output -join ' ')")
        }
        else {
            Invoke-Driver @('click', ".e-dialog button:has-text('No')") | Out-Null
            Start-Sleep -Seconds 3
            if (Get-Copy 'TinapayanMMS.Maui' $appExe) {
                $failures.Add('The window stayed open after No.')
            }
        }
    }
}
catch {
    $failures.Add("The check stopped: $($_.Exception.Message)")
}
finally {
    if (Get-Copy 'TinapayanMMS.Maui' $appExe) {
        Invoke-Driver @('close') | Out-Null
        Start-Sleep -Seconds 2
        Get-Copy 'TinapayanMMS.Maui' $appExe | Stop-Process -Force
    }
    foreach ($name in 'TINAPAYANMMS_EXE', 'TINAPAYANMMS_CHECK_USER', 'TINAPAYANMMS_CHECK_PASSWORD', 'Server__Address', 'Server__Fingerprint') {
        Remove-Item "Env:\$name" -ErrorAction SilentlyContinue
    }
    if ($server) {
        # dotnet run's server is a process of its own; a copy's is the one started, and no other running from its folder is touched.
        if (-not $Exe) { Get-Copy 'TinapayanMMS.Server' $serverExe | Stop-Process -Force }
        if (-not $server.HasExited) { $server | Stop-Process -Force -ErrorAction SilentlyContinue }
    }
}

# 6. The logs.
$serverErrors = @(Get-Content -LiteralPath $serverLog, "$serverLog.err" -ErrorAction SilentlyContinue | Where-Object { $_ -match '^\s*(fail|crit):|\[(ERR|FTL)\]' })
if ($serverErrors) {
    $failures.Add("The server logged errors:`n  $($serverErrors -join "`n  ")")
}
$appLines = @(Get-ChildItem -LiteralPath $appLog -Filter '*.log' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $started } |
    ForEach-Object { Get-Content -LiteralPath $_.FullName } |
    Where-Object { $_ -match '^(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})' -and [datetime]$Matches[1] -ge $started.AddSeconds(-1) })
$appErrors = @($appLines | Where-Object { $_ -match '\[(ERR|FTL)\]' })
if ($appErrors) {
    $failures.Add("The app logged errors:`n  $($appErrors -join "`n  ")")
}
$appWarnings = @($appLines | Where-Object { $_ -match '\[WRN\]' })
if ($appWarnings) {
    Write-Host "The app's warnings:"
    $appWarnings | ForEach-Object { Write-Host "  $_" }
}

if (-not $KeepDatabase) {
    Invoke-Sql "DROP DATABASE IF EXISTS $database WITH (FORCE)"
}
Remove-Item -LiteralPath $serverLog, "$serverLog.err" -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $serverFolder -Recurse -Force -ErrorAction SilentlyContinue

if ($failures.Count -gt 0) {
    Write-Host ''
    Write-Host 'FAILED:' -ForegroundColor Red
    $failures | ForEach-Object { Write-Host "- $_" -ForegroundColor Red }
    exit 1
}
Write-Host "Passed: $(if ($Exe) { 'the sign-in panel' } else { 'the smoke run, the close question' }) and the logs." -ForegroundColor Green
