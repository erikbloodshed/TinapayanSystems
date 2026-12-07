<#
.SYNOPSIS
    Launches and drives the TinapayanSMS window (the .NET MAUI Blazor Hybrid app) for a check, without the mouse.

.DESCRIPTION
    The app is started with WebView2's remote debugging on (port 9224, so a check of TinapayanRMS on 9222 and TinapayanBMS on 9223 can run beside
    it), moved to the secondary monitor, and its page is driven through it by driver.js (playwright-core, installed on
    first use into %LOCALAPPDATA%\TinapayanSMS\dev\playwright): clicks, keys and screenshots go to the page, never to
    the mouse or the screen, so nothing the user has open is touched. The window itself (its frame, its title bar's
    caption) is captured with PrintWindow and asked with WM_NCHITTEST, which read this window only. Shots go to
    %TEMP%\tinapayansms-shots\<name>.png. As TinapayanRMS's driver, from which it was copied (2026-11-28).

    The user's view-state.json (%LOCALAPPDATA%\TinapayanSMS\Maui) is kept aside as a check starts its copy, and put back
    once that copy has closed: what the check picked, opened or ticked isn't left in the user's view.

    launch                  start the built app (unless it's running), move it to the secondary monitor, wait for its
                            first screen, shot "launch"
    shot <name>             the page
    window <name>           the whole window, frame included (PrintWindow)
    go <address> [name]     open an address: prepare, plan, packs, mixes, groups, settings/recipe-api
    click <selector> [name] click what a Playwright selector finds: "text=Packs", "button[aria-label='Sync']"
    type <text> [name]      type into what has the cursor
    press <key> [name]      press a key: Enter, Escape, Control+k
    eval <javascript>       run it in the page and print what it returns
    hit <x> <y> [<x> <y>…]  what Windows' hit test says at points of the window (2 caption, 1 client, 12 top edge)
    smoke                   every screen and Settings page: fails on the error bar, a screen's error panel, a red toast
                            or a page error
    close                   the title bar's Close, which asks about unsaved changes; says so if the window stays, and
                            puts the user's view state back once it's gone
    restore                 puts the user's view state back, for a window closed some other way

    TINAPAYANSMS_EXE, when set, is the copy to drive (a trial install, say) in place of the Debug build.

    A check starts signed in, with no auto-lock (TINAPAYANSMS_SIGNED_IN, which only a Debug build honours): it can't know
    the user's password. TINAPAYANSMS_SIGN_IN=1 starts it at the sign-in panel instead, to check that; a Release copy
    (TINAPAYANSMS_EXE) always starts there.
#>
param(
    [Parameter(Mandatory, Position = 0)][string]$Command,
    [Parameter(Position = 1, ValueFromRemainingArguments)][string[]]$Arguments
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
# TINAPAYANSMS_EXE drives another copy: one the install script put in a trial folder, say, as the shop will run it.
$exe = if ($env:TINAPAYANSMS_EXE) { (Resolve-Path -LiteralPath $env:TINAPAYANSMS_EXE).Path }
       else { Join-Path $repo "src\TinapayanSMS.Maui\bin\Debug\net11.0-windows10.0.19041.0\win-x64\TinapayanSMS.Maui.exe" }
$port = 9224
$shots = Join-Path $env:TEMP 'tinapayansms-shots'
$tools = Join-Path $env:LOCALAPPDATA 'TinapayanSMS\dev\playwright'
$viewState = Join-Path $env:LOCALAPPDATA 'TinapayanSMS\Maui\view-state.json'
$keptViewState = Join-Path $env:LOCALAPPDATA 'TinapayanSMS\dev\view-state.before-check.json'
# Kept in place of the file when the user had none, so putting it back takes the check's away.
$noViewState = "$keptViewState.none"
New-Item -ItemType Directory -Force $shots | Out-Null

Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class TinapayanWindow {
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr v);
  public struct RECT { public int L, T, R, B; } public struct POINT { public int X, Y; }
}
"@
# Per-monitor aware, so a window's pixels and the monitors' are the screen's (the development PC is at 125%).
[TinapayanWindow]::SetThreadDpiAwarenessContext([IntPtr](-4)) | Out-Null

function Get-App {
    Get-Process TinapayanSMS.Maui -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Select-Object -First 1
}

# A TCP connect, not an HTTP request: Windows PowerShell's web requests look for a proxy first, which can take longer
# than the wait itself.
function Test-Debugging {
    $client = New-Object Net.Sockets.TcpClient
    try { $client.ConnectAsync('127.0.0.1', $port).Wait(1000) -and $client.Connected } catch { $false } finally { $client.Dispose() }
}

function Invoke-Page {
    if (-not (Test-Path (Join-Path $tools 'node_modules\playwright-core'))) {
        New-Item -ItemType Directory -Force $tools | Out-Null
        npm install --prefix $tools playwright-core@1.48.2 --no-audit --no-fund --silent | Out-Null
    }
    $env:NODE_PATH = Join-Path $tools 'node_modules'
    $env:SHOTS = $shots
    node (Join-Path $PSScriptRoot 'driver.js') $port @args
    if ($LASTEXITCODE -ne 0) { throw "driver.js $($args[0]) failed" }
}

function Get-WindowHandle {
    $app = Get-App
    if (-not $app -or $app.MainWindowHandle -eq 0) { throw 'The app is not running: launch it first.' }
    $app.MainWindowHandle
}

# The window opens where the mouse is; a check's goes to the middle of the secondary monitor, at the size it opened
# with, so the user's work on the main one is left alone. Twice: a monitor of another scale resizes the window as it
# arrives (WM_DPICHANGED), and the second move centres it at its new size.
function Move-ToSecondaryMonitor {
    $h = Get-WindowHandle
    $target = [Windows.Forms.Screen]::AllScreens | Where-Object { -not $_.Primary } | Select-Object -First 1
    if (-not $target) { Write-Output 'One monitor: the window stays where it opened.'; return }
    $work = $target.WorkingArea
    for ($i = 0; $i -lt 2; $i++) {
        $r = New-Object TinapayanWindow+RECT
        [TinapayanWindow]::GetWindowRect($h, [ref]$r) | Out-Null
        $width = [Math]::Min($r.R - $r.L, $work.Width)
        $height = [Math]::Min($r.B - $r.T, $work.Height)
        $x = $work.X + [int](($work.Width - $width) / 2)
        $y = $work.Y + [int](($work.Height - $height) / 2)
        # 0x0014: SWP_NOZORDER | SWP_NOACTIVATE.
        [TinapayanWindow]::SetWindowPos($h, [IntPtr]::Zero, $x, $y, $width, $height, 0x0014) | Out-Null
        Start-Sleep -Milliseconds 500
    }
}

# Kept once: a check started again before the last one put the file back keeps the user's, not that check's.
function Save-ViewState {
    if ((Test-Path $keptViewState) -or (Test-Path $noViewState)) { return }
    New-Item -ItemType Directory -Force (Split-Path $keptViewState) | Out-Null
    if (Test-Path $viewState) { Copy-Item $viewState $keptViewState } else { New-Item -ItemType File $noViewState | Out-Null }
}

function Restore-ViewState {
    if (Get-App) { Write-Output 'Still open: the view state goes back once the window has closed.'; return }
    if (Test-Path $keptViewState) {
        Copy-Item $keptViewState $viewState -Force
        Remove-Item $keptViewState
        Write-Output 'The view state is back as it was.'
    }
    elseif (Test-Path $noViewState) {
        if (Test-Path $viewState) { Remove-Item $viewState }
        Remove-Item $noViewState
        Write-Output 'The view state is back as it was (none).'
    }
}

switch ($Command) {
    'launch' {
        if (Get-App) {
            if (-not (Test-Debugging)) { throw 'This build is running without its debugging port: close it, then launch again.' }
            Write-Output 'Already running.'
        }
        else {
            if (-not (Test-Path $exe)) { throw "Not built: dotnet build src/TinapayanSMS.Maui ($exe)" }
            if (Test-Debugging) { throw "Port $port is taken by another web view: close it first." }
            Save-ViewState
            $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = "--remote-debugging-port=$port"
            # Signed in, with no auto-lock, unless the check is of the sign-in panel itself (a Debug build only honours it).
            $env:TINAPAYANSMS_SIGNED_IN = if ($env:TINAPAYANSMS_SIGN_IN -eq '1') { '' } else { '1' }
            Start-Process -FilePath $exe | Out-Null
            $deadline = (Get-Date).AddSeconds(60)
            while (-not (Test-Debugging)) {
                if ((Get-Date) -gt $deadline) { throw 'The window did not open its debugging port within 60 seconds.' }
                Start-Sleep -Milliseconds 500
            }
        }
        Invoke-Page ready
        Move-ToSecondaryMonitor
        Invoke-Page shot launch
    }
    'window' {
        $h = Get-WindowHandle
        $r = New-Object TinapayanWindow+RECT
        [TinapayanWindow]::GetWindowRect($h, [ref]$r) | Out-Null
        Add-Type -AssemblyName System.Drawing
        $bitmap = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $dc = $graphics.GetHdc()
        # 2: PW_RENDERFULLCONTENT, without which WebView2's content draws black.
        [TinapayanWindow]::PrintWindow($h, $dc, 2) | Out-Null
        $graphics.ReleaseHdc($dc); $graphics.Dispose()
        $file = Join-Path $shots "$(if ($Arguments) { $Arguments[0] } else { 'window' }).png"
        $bitmap.Save($file); $bitmap.Dispose()
        Write-Output $file
    }
    'hit' {
        $h = Get-WindowHandle
        for ($i = 0; $i + 1 -lt $Arguments.Count; $i += 2) {
            $point = New-Object TinapayanWindow+POINT
            $point.X = [int]$Arguments[$i]; $point.Y = [int]$Arguments[$i + 1]
            [TinapayanWindow]::ClientToScreen($h, [ref]$point) | Out-Null
            $lParam = [IntPtr](($point.Y -shl 16) -bor ($point.X -band 0xFFFF))
            Write-Output ("({0},{1}) -> {2}" -f $Arguments[$i], $Arguments[$i + 1], [TinapayanWindow]::SendMessage($h, 0x84, [IntPtr]::Zero, $lParam))
        }
    }
    'close' {
        if (-not (Get-App)) { Write-Output 'Not running.'; Restore-ViewState; break }
        # The page can go as the click lands, which is the window closing, not a failure.
        try { Invoke-Page click "button[aria-label='Close']" } catch { }
        $deadline = (Get-Date).AddSeconds(15)
        while ((Get-App) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
        if (Get-App) { Write-Output 'Still open: it is asking about unsaved changes (shot to see it), or still closing.' }
        else { Write-Output 'Closed.'; Restore-ViewState }
    }
    'restore' { Restore-ViewState }
    default { Invoke-Page $Command @Arguments }
}
