<#
.SYNOPSIS
    Runs an app's window under dotnet watch, so a change to a screen shows in the open window within seconds, with no
    rebuild: hot reload, on a working copy of the app's dev database.

.DESCRIPTION
    Starts the app's Debug build (src\<App>.Maui) under dotnet watch with hot reload on. What it applies to the window
    as it runs:

    - a screen's markup and code (.razor, and C# method bodies in the screens, their states and the code under them),
      in a few seconds;
    - a stylesheet (wwwroot\*.css: app.css, the shared base.css), in well under a second, with no reload.

    A change hot reload can't apply (a new type, method or parameter, a changed constructor, the MAUI project's own
    startup) makes dotnet watch rebuild and start the window again (DOTNET_WATCH_RESTART_ON_RUDE_EDIT), which takes
    longer. Ctrl+R restarts it by hand; Ctrl+C stops it.

    It never works on the app's dev database itself: installing an app makes that read-only, as the one its data moves
    from (docs/adr/0004). The window runs on a working copy, <database>_watch, made from the dev database the first
    time (with its data, writable) and kept between runs, so what is saved there stays; -Fresh makes it again. Where
    there's no dev database, the copy starts empty, and the first user to open it makes its administrator. The business's
    database, tinapayan, is never touched.

    For TinapayanMMS, a client of MMS Server (its docs/adr/0002), it first builds and starts MMS Server's Debug build
    on that copy on port 5293, beside an installed MMS Server on 5292, which it leaves alone; the window is pointed at
    it (Server__Address) and trusts its certificate for this run (Server__Fingerprint). The server is stopped as the
    watch ends. A change to the server's own code needs the watch started again.

    The window's web view has its run skill's debugging port on (RMS 9222, BMS 9223, SMS 9224, MMS 9225), so the
    skill's driver (.claude\skills\run-tinapayan*\driver.ps1) can look at and drive the watched window.

    It refuses to start while any copy of the app is running, as every copy of one Windows user shares the view state
    and the log, and a running Debug build locks the files dotnet watch builds.

.PARAMETER App
    The app's folder: TinapayanRMS, TinapayanBMS, TinapayanSMS or TinapayanMMS. Each app's own scripts\Watch-App.ps1 is
    this one for that app.

.PARAMETER Fresh
    Make the working copy again from the dev database, throwing away what was saved in it.

.PARAMETER Port
    TinapayanMMS only: MMS Server's HTTPS port for the run. 5293, beside the installed MMS Server's 5292.

.EXAMPLE
    pwsh -ExecutionPolicy Bypass -File scripts/Watch-App.ps1 TinapayanMMS
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('TinapayanRMS', 'TinapayanBMS', 'TinapayanSMS', 'TinapayanMMS')]
    [string]$App,
    [switch]$Fresh,
    [ValidateRange(1024, 65535)]
    [int]$Port = 5293
)

$ErrorActionPreference = 'Stop'
$top = Split-Path -Parent $PSScriptRoot
$psql = 'C:\Program Files\PostgreSQL\19\bin\psql.exe'

# Spelled as the caller's terminal spells the repo's folder, drive letter's case and all, or the watcher's build would
# recompile every project, and the next build from the terminal would again (see Test-Changed.ps1).
$here = [Environment]::CurrentDirectory
$topAsCalled = if ($here.StartsWith($top, [StringComparison]::OrdinalIgnoreCase)) { $here.Substring(0, $top.Length) } else { $top }
$repo = Join-Path $topAsCalled $App

# Each app's role and dev database are named after it; the copy is the dev database's, _watch.
$role = $App.ToLowerInvariant()
$devDatabase = $role
$database = "${role}_watch"
$debuggingPort = @{ TinapayanRMS = 9222; TinapayanBMS = 9223; TinapayanSMS = 9224; TinapayanMMS = 9225 }[$App]
$maui = Join-Path $repo "src\$App.Maui\$App.Maui.csproj"

$running = @(Get-Process -Name "$App.Maui" -ErrorAction SilentlyContinue)
if ($running) {
    Write-Output "$App.Maui is running (process $($running[0].Id), $($running[0].Path)). Close it first, as every copy shares the view state and the log."
    exit 1
}
if (-not (Test-Path -LiteralPath $psql)) {
    Write-Output "$psql isn't there: the window needs the local PostgreSQL 19 server."
    exit 1
}

# What the statement returns, its rows alone: psql's messages (a NOTICE, a warning as it connects) go only into the
# error it throws when the statement fails.
function Invoke-Sql([string]$Sql) {
    $all = & $psql -h localhost -U $role -d postgres -w -At -v ON_ERROR_STOP=1 -c $Sql 2>&1
    if ($LASTEXITCODE -ne 0) { throw "psql failed on: $Sql`n$($all -join "`n")" }
    @($all | Where-Object { $_ -isnot [Management.Automation.ErrorRecord] })
}

function Test-Database([string]$Name) {
    (Invoke-Sql "SELECT 1 FROM pg_database WHERE datname = '$Name'") -contains '1'
}

function Test-Answering([int]$Number) {
    $client = [Net.Sockets.TcpClient]::new()
    try { $client.ConnectAsync('localhost', $Number).Wait(1000) -and $client.Connected } catch { $false } finally { $client.Dispose() }
}

# The working copy: made from the dev database (a read-only one too: the setting isn't copied), or empty without one.
if ($Fresh) {
    Write-Output "Throwing away the working copy $database..."
    Invoke-Sql "DROP DATABASE IF EXISTS $database WITH (FORCE)" | Out-Null
}
if (-not (Test-Database $database)) {
    if (Test-Database $devDatabase) {
        Write-Output "Making the working copy $database from $devDatabase..."
        try { Invoke-Sql "CREATE DATABASE $database TEMPLATE $devDatabase" | Out-Null }
        catch { throw "$devDatabase couldn't be copied: it can't be while anything is connected to it (a copy of the app on it, pgAdmin). $($_.Exception.Message)" }
    }
    else {
        Write-Output "There's no ${devDatabase}: the working copy $database starts empty, and the first user to open it makes its administrator."
        Invoke-Sql "CREATE DATABASE $database" | Out-Null
    }
}
$connection = "Host=localhost;Database=$database;Username=$role"

$variables = 'ConnectionStrings__Default', 'Server__Address', 'Server__Fingerprint', 'WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS', 'DOTNET_WATCH_RESTART_ON_RUDE_EDIT'
$server = $null
$serverExe = $null
try {
    if ($App -eq 'TinapayanMMS') {
        $serverProject = Join-Path $repo 'src\TinapayanMMS.Server'
        $serverExe = Join-Path $top 'TinapayanMMS\src\TinapayanMMS.Server\bin\Debug\net11.0\TinapayanMMS.Server.exe'
        if (Get-Process -Name 'TinapayanMMS.Server' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $serverExe }) {
            throw 'The Debug MMS Server is running already. Stop it first: this starts its own.'
        }
        if (Test-Answering $Port) {
            throw "Something answers on port $Port already. Stop it, or pass another -Port."
        }

        Write-Output 'Building MMS Server...'
        & dotnet build $serverProject -v q -nologo
        if ($LASTEXITCODE -ne 0) { throw 'MMS Server did not build.' }

        Write-Output "Starting MMS Server on $database, on port $Port..."
        $serverLog = Join-Path ([IO.Path]::GetTempPath()) "tinapayanmms-watch-server.log"
        $env:ConnectionStrings__Default = $connection
        $env:Kestrel__Endpoints__Https__Url = "https://localhost:$Port"
        $server = Start-Process dotnet -ArgumentList 'run', '--project', $serverProject, '--no-build' `
            -RedirectStandardOutput $serverLog -RedirectStandardError "$serverLog.err" -PassThru -WindowStyle Hidden
        Remove-Item Env:\ConnectionStrings__Default, Env:\Kestrel__Endpoints__Https__Url
        $giveUpAt = (Get-Date).AddMinutes(2)
        while (-not (Select-String -LiteralPath $serverLog -Pattern 'Application started' -Quiet -ErrorAction SilentlyContinue)) {
            if ($server.HasExited -or (Get-Date) -gt $giveUpAt) {
                throw "MMS Server didn't start. Its output is in $serverLog and $serverLog.err."
            }
            Start-Sleep -Seconds 1
        }
        Write-Output "MMS Server is up; its output goes to $serverLog."

        # The certificate it answers with, as the app's FingerprintRules.Of makes it, trusted for this run only: what the
        # app remembers trusting is left as it is.
        $tcp = [Net.Sockets.TcpClient]::new('localhost', $Port)
        try {
            $tls = [Net.Security.SslStream]::new($tcp.GetStream(), $false, { $true })
            $tls.AuthenticateAsClient('localhost')
            $hash = [Security.Cryptography.SHA256]::HashData($tls.RemoteCertificate.GetRawCertData())
            $env:Server__Fingerprint = ($hash | ForEach-Object { $_.ToString('X2') }) -join ':'
        }
        finally { $tcp.Dispose() }
        $env:Server__Address = "https://localhost:$Port"
    }
    else {
        $env:ConnectionStrings__Default = $connection
    }

    $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=$debuggingPort"
    $env:DOTNET_WATCH_RESTART_ON_RUDE_EDIT = '1'
    Write-Output "Watching $App on ${database}: save a screen and it shows in the window. Ctrl+R restarts it, Ctrl+C stops."
    # Without a console to read keys from (run by a tool, its input redirected), dotnet watch takes none.
    $watchArguments = @('watch', '--project', $maui) + @(if ([Console]::IsInputRedirected) { '--non-interactive' })
    & dotnet @watchArguments
    $code = $LASTEXITCODE
}
finally {
    foreach ($name in $variables) { Remove-Item "Env:\$name" -ErrorAction SilentlyContinue }
    if ($server) {
        # dotnet run's child is the server itself: stopped by its file, so an installed MMS Server is left alone.
        Get-Process -Name 'TinapayanMMS.Server' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $serverExe } | Stop-Process -Force
        if (-not $server.HasExited) { $server | Stop-Process -Force -ErrorAction SilentlyContinue }
        Write-Output 'MMS Server stopped.'
    }
}
exit $code
