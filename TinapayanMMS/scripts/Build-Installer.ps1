<#
.SYNOPSIS
    Builds TinapayanMMS's MSI: the app (Client) and MMS Server (Server), per machine into Program Files.

.DESCRIPTION
    Publishes the app (src\TinapayanMMS.Maui, Release: framework-dependent ReadyToRun, unpackaged, with the Windows App
    SDK in its folder, as Install-TinapayanMMS.ps1 does) to artifacts\installer\app, and MMS Server (src\
    TinapayanMMS.Server, Release) to artifacts\installer\server, then builds installer\TinapayanMMS.Installer.wixproj
    over them (WiX 5) into artifacts\installer\TinapayanMMS-<version>-x64.msi.

    Its Server page asks for MMS Server's address (and, optionally, its certificate's fingerprint), which go into the
    installation.ini beside the app. MMS Server is a feature of its own, installed only when ticked on the features page
    (or msiexec /i <msi> ADDLOCAL=ALL), on the PC that holds the database, as a Windows service; Setup-Server.ps1 then
    gives it its database role, settings and certificate.

    Building needs what building from source does: the .NET SDK in global.json, the maui-windows workload, and the
    SYNCFUSION_LICENSE_KEY user environment variable, which the build compiles into the app, so the MSI carries the key:
    keep it within the shop.

    The PC it's installed on needs the .NET 11 Runtime (x64), which the MSI checks for, and WebView2, which Windows 10 and
    11 have; with MMS Server, the ASP.NET Core Runtime 11 (x64) and PostgreSQL 19 too, which it also checks for.

    Install it by opening it (Welcome, Server, the features, Install; it asks for an administrator), or `msiexec /i <msi>`;
    change its features or remove it from Settings > Apps.

.PARAMETER Version
    The MSI's version, three numbers. Defaults to the app's ApplicationDisplayVersion (1.0) and the commit count, so each
    commit's MSI replaces the last one's. An MSI replaces an installed copy only when its version is the same or higher.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src\TinapayanMMS.Maui\TinapayanMMS.Maui.csproj'
$installerProject = Join-Path $repo 'installer\TinapayanMMS.Installer.wixproj'
$artifacts = Join-Path $repo 'artifacts\installer'
$published = Join-Path $artifacts 'app'
$serverProject = Join-Path $repo 'src\TinapayanMMS.Server\TinapayanMMS.Server.csproj'
$serverPublished = Join-Path $artifacts 'server'

if (-not $Version) {
    $displayVersion = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.ApplicationDisplayVersion |
        Where-Object { $_ } | Select-Object -First 1
    $commits = (git -C $repo rev-list --count HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $displayVersion) {
        throw 'Could not work out the version: pass -Version.'
    }
    $Version = "$displayVersion.$commits"
}

# The license key is compiled into the app, and the build fails without it. A shell opened before the variable was
# set doesn't have it, so it's read from the user's environment too. Never printed.
if (-not $env:SYNCFUSION_LICENSE_KEY) {
    $env:SYNCFUSION_LICENSE_KEY = [Environment]::GetEnvironmentVariable('SYNCFUSION_LICENSE_KEY', 'User')
}
if (-not $env:SYNCFUSION_LICENSE_KEY) {
    throw 'The SYNCFUSION_LICENSE_KEY user environment variable is not set, and the build compiles it into the app. Set it, open a new PowerShell, and run this again.'
}

if (-not ((dotnet workload list 2>$null) -match '^\s*maui-windows\b')) {
    throw 'The maui-windows workload is not installed. In an administrator terminal: dotnet workload install maui-windows --skip-manifest-update'
}

if (git -C $repo status --porcelain) {
    Write-Warning 'The working tree has changes not committed: the MSI carries them, under the last commit''s version.'
}

# Fresh folders, so the MSI holds what these publishes made and nothing an earlier one left.
foreach ($folder in $published, $serverPublished) {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
}
Write-Host "Publishing TinapayanMMS $Version (a few minutes)..."
dotnet publish $project --configuration Release --output $published --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}
Write-Host 'Publishing MMS Server...'
dotnet publish $serverProject --configuration Release --output $serverPublished --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish of MMS Server failed with exit code $LASTEXITCODE."
}

Write-Host 'Building the MSI...'
dotnet build $installerProject --configuration Release --nologo `
    "-p:AppPublishDir=$published\" "-p:ServerPublishDir=$serverPublished\" "-p:ProductVersion=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "Building the MSI failed with exit code $LASTEXITCODE."
}

$built = Join-Path $repo 'installer\bin\Release\TinapayanMMS.msi'
$msi = Join-Path $artifacts "TinapayanMMS-$Version-x64.msi"
Copy-Item -LiteralPath $built -Destination $msi -Force
Write-Host "Built $msi ($([Math]::Round((Get-Item -LiteralPath $msi).Length / 1MB)) MB)."
