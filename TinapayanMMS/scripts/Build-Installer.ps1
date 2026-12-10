<#
.SYNOPSIS
    Builds TinapayanMMS's setup, TinapayanMMS-Setup-<version>.exe (or, with -Offline, -Offline.exe), and the MSI
    inside it.

.DESCRIPTION
    Publishes the app (src\TinapayanMMS.Maui, Release: framework-dependent ReadyToRun, unpackaged, with the Windows App
    SDK in its folder, as Install-TinapayanMMS.ps1 does) to artifacts\installer\app, and MMS Server (src\
    TinapayanMMS.Server, Release, its version the setup's) to artifacts\installer\server, then builds
    installer\TinapayanMMS.Installer.wixproj over them (WiX 5) into artifacts\installer\TinapayanMMS-<version>-x64.msi.

    Then the setup (docs/adr/0029): the prerequisites installer\Bundle\prerequisites.json names, downloaded once into
    artifacts\installer\prerequisites and each checked (its SHA-512 or SHA-256 there; Microsoft's signature for WebView2's,
    whose addresses serve the latest), setup's window (installer\TinapayanMMS.Setup, Release), and the bundle
    (installer\Bundle): TinapayanMMS-Setup-<version>.exe, which downloads the prerequisites a PC lacks, or with -Offline
    TinapayanMMS-Setup-<version>-Offline.exe, which carries them all. Either is unsigned, so Windows' SmartScreen warns
    before the first run on a PC (More info, then Run anyway).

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
    The MSI's and the setup's version, three numbers. Defaults to the app's ApplicationDisplayVersion (1.0) and the commit
    count, so each commit's setup replaces the last one's. An MSI replaces an installed copy only when its version is the
    same or higher.

.PARAMETER Offline
    Builds the offline setup, TinapayanMMS-Setup-<version>-Offline.exe, in place of the usual one: every prerequisite
    inside, for a PC with no internet (about 510 MB, and a 280 MB download the first time, WebView2's full installer).
    Run the script once without it and once with it for both.

.PARAMETER UpdatePrerequisites
    Rewrites installer\Bundle\prerequisites.json with .NET 11's latest runtimes (from Microsoft's release notes) and the
    PostgreSQL build -PostgresVersion names (its SHA-256 from EDB), then stops: review the change, commit it, and build.

.PARAMETER PostgresVersion
    With -UpdatePrerequisites: EDB's build of PostgreSQL 19, such as 19.1-1. Defaults to the one in prerequisites.json.
#>
[CmdletBinding()]
param(
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')]
    [string]$Version,
    [switch]$Offline,
    [switch]$UpdatePrerequisites,
    [ValidatePattern('^19\.\d+-\d+$')]
    [string]$PostgresVersion
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'src\TinapayanMMS.Maui\TinapayanMMS.Maui.csproj'
$installerProject = Join-Path $repo 'installer\TinapayanMMS.Installer.wixproj'
$artifacts = Join-Path $repo 'artifacts\installer'
$published = Join-Path $artifacts 'app'
$serverProject = Join-Path $repo 'src\TinapayanMMS.Server\TinapayanMMS.Server.csproj'
$serverPublished = Join-Path $artifacts 'server'
$prerequisitesFile = Join-Path $repo 'installer\Bundle\prerequisites.json'
$prerequisitesDir = Join-Path $artifacts 'prerequisites'
$setupProject = Join-Path $repo 'installer\TinapayanMMS.Setup\TinapayanMMS.Setup.csproj'
$bundleProject = Join-Path $repo 'installer\Bundle\TinapayanMMS.Bundle.wixproj'
$ProgressPreference = 'SilentlyContinue'

if ($UpdatePrerequisites) {
    $list = Get-Content -LiteralPath $prerequisitesFile -Raw | ConvertFrom-Json
    $releases = Invoke-RestMethod 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json'
    $latest = $releases.releases | Where-Object { $_.'release-version' -eq $releases.'latest-release' } | Select-Object -First 1
    foreach ($runtime in @(@{ Id = 'DotNetRuntime'; Key = 'runtime' }, @{ Id = 'AspNetCoreRuntime'; Key = 'aspnetcore-runtime' })) {
        $file = $latest.($runtime.Key).files | Where-Object { $_.rid -eq 'win-x64' -and $_.name -like '*.exe' } | Select-Object -First 1
        $item = $list.prerequisites | Where-Object { $_.id -eq $runtime.Id }
        $item.version = $latest.($runtime.Key).version
        $item.url = $file.url
        $item.file = Split-Path -Leaf ([Uri]$file.url).AbsolutePath
        $item.sha512 = $file.hash
    }
    $postgres = $list.prerequisites | Where-Object { $_.id -eq 'PostgreSql' }
    if ($PostgresVersion) {
        $postgres.version = $PostgresVersion
        $postgres.file = "postgresql-$PostgresVersion-windows-x64.exe"
        $postgres.url = "https://get.enterprisedb.com/postgresql/$($postgres.file)"
    }
    $postgres.sha256 = ((Invoke-RestMethod "$($postgres.url).sha256") -split '\s+')[0].ToLowerInvariant()
    [IO.File]::WriteAllText($prerequisitesFile, ($list | ConvertTo-Json -Depth 5) + "`n")
    Write-Host "Rewrote $prerequisitesFile`: .NET $($latest.runtime.version), PostgreSQL $($postgres.version). Review it (git diff), commit it, then build."
    return
}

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
dotnet publish $serverProject --configuration Release --output $serverPublished --nologo "-p:Version=$Version"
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

# The prerequisites, each downloaded once and checked before it's used: a file that fails its check is downloaded again,
# and one that fails again stops the build.
function Test-Prerequisite($Item, [string]$File) {
    if (-not (Test-Path -LiteralPath $File)) { return $false }
    if ($Item.sha512) { return (Get-FileHash -LiteralPath $File -Algorithm SHA512).Hash -eq $Item.sha512.ToUpperInvariant() }
    if ($Item.sha256) { return (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -eq $Item.sha256.ToUpperInvariant() }
    $signature = Get-AuthenticodeSignature -LiteralPath $File
    $signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject -match "(^|, )O=$([regex]::Escape($Item.signer))(,|$)"
}
New-Item -ItemType Directory -Force -Path $prerequisitesDir | Out-Null
$prerequisites = @{}
foreach ($item in (Get-Content -LiteralPath $prerequisitesFile -Raw | ConvertFrom-Json).prerequisites) {
    $prerequisites[$item.id] = $item
    # WebView2's bootstrapper goes in the usual setup, its full installer in the offline one.
    if ($item.id -eq $(if ($Offline) { 'WebView2' } else { 'WebView2Offline' })) { continue }
    $file = Join-Path $prerequisitesDir $item.file
    if (-not (Test-Prerequisite $item $file)) {
        Write-Host "Downloading $($item.name) $($item.version)..."
        Invoke-WebRequest -Uri $item.url -OutFile $file -UseBasicParsing
        if (-not (Test-Prerequisite $item $file)) {
            Remove-Item -LiteralPath $file -Force
            throw "$($item.file), from $($item.url), isn't the file prerequisites.json names (its hash or signature). Nothing was built from it."
        }
    }
}

# Their names and addresses, for the bundle's preprocessor.
$bundleWork = Join-Path $artifacts 'bundle'
New-Item -ItemType Directory -Force -Path $bundleWork | Out-Null
$include = Join-Path $bundleWork 'prerequisites.wxi'
$defines = [ordered]@{
    WebView2BootstrapperFile = $prerequisites.WebView2.file
    WebView2OfflineFile = $prerequisites.WebView2Offline.file
    DotNetRuntimeFile = $prerequisites.DotNetRuntime.file
    DotNetRuntimeUrl = $prerequisites.DotNetRuntime.url
    AspNetCoreRuntimeFile = $prerequisites.AspNetCoreRuntime.file
    AspNetCoreRuntimeUrl = $prerequisites.AspNetCoreRuntime.url
    PostgreSqlFile = $prerequisites.PostgreSql.file
    PostgreSqlUrl = $prerequisites.PostgreSql.url
}
$lines = @('<?xml version="1.0" encoding="utf-8"?>', '<!-- Written by scripts\Build-Installer.ps1 from installer\Bundle\prerequisites.json. -->', '<Include>')
$lines += $defines.GetEnumerator() | ForEach-Object { "  <?define $($_.Key) = `"$($_.Value)`" ?>" }
$lines += '</Include>'
[IO.File]::WriteAllLines($include, [string[]]$lines)

Write-Host "Building setup's window..."
dotnet build $setupProject --configuration Release --nologo "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "Building setup's window failed with exit code $LASTEXITCODE."
}
$setupDir = Join-Path $repo 'installer\TinapayanMMS.Setup\bin\Release\net472'

$name = "TinapayanMMS-Setup-$Version$(if ($Offline) { '-Offline' })"
Write-Host "Building $name.exe..."
dotnet build $bundleProject --configuration Release --nologo --no-incremental "-p:OutputName=$name" `
    "-p:Offline=$("$([bool]$Offline)".ToLowerInvariant())" "-p:ProductVersion=$Version" "-p:SetupDir=$setupDir\" "-p:MsiFile=$built" `
    "-p:PrerequisitesDir=$prerequisitesDir\" "-p:PrerequisitesInclude=$include"
if ($LASTEXITCODE -ne 0) {
    throw "Building $name.exe failed with exit code $LASTEXITCODE."
}
$setup = Join-Path $artifacts "$name.exe"
Copy-Item -LiteralPath (Join-Path $repo "installer\Bundle\bin\Release\$name.exe") -Destination $setup -Force
Write-Host "Built $setup ($([Math]::Round((Get-Item -LiteralPath $setup).Length / 1MB)) MB)."
