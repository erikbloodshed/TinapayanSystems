<#
.SYNOPSIS
    Builds an app's setup, <App>-Setup-<version>.exe (or, with -Offline, -Offline.exe): one file that installs the app,
    what it runs as a Windows service and whatever a PC lacks, in a terminal, and puts everything back if anything fails
    (docs/adr/0003). Each app's own scripts\Build-Installer.ps1 calls it for that app,
    saying what it runs as a service and which scripts it carries. Run by itself, this one hands over to that.

.DESCRIPTION
    Publishes the app (src\<App>.Maui, Release: framework-dependent ReadyToRun, unpackaged, with the Windows App SDK in
    its folder) to the app's artifacts\installer\app, its service if it has one (-Service, Release, its version the
    setup's, which it answers with) to artifacts\installer\service, and setup itself (installer\<App>.Setup, NativeAOT)
    to artifacts\installer\setup; gathers the administrator's scripts and the prerequisites' list
    (Shared\installer\prerequisites.json); then has setup append them all to itself (its pack command, run as the
    invoker), into artifacts\installer\<App>-Setup-<version>.exe. With -Offline, the prerequisites are downloaded once
    into artifacts\installer\prerequisites, each checked (its SHA-512 or SHA-256 in the list; Microsoft's signature for
    WebView2's, whose addresses serve the latest), and carried too.

    Building needs what building from source does: the .NET SDK in global.json, the maui-windows workload, and the
    SYNCFUSION_LICENSE_KEY user environment variable, which the build compiles into the app, so the setup carries the
    key: keep it within the business. NativeAOT also needs Visual Studio's C++ tools (its linker).

    The setup is unsigned, so Windows' SmartScreen may warn before its first run on a PC (More info, then Run anyway).

.PARAMETER App
    The app: its folder at the repository's top, TinapayanRMS.

.PARAMETER Service
    The project in the app's src that its setup runs as a Windows service, TinapayanRMS.RecipeApi; none for an app with none.

.PARAMETER Scripts
    Scripts of the app's own that its manuals name, carried so a PC with only the setup has them. An app with an
    installer\app.psd1 has the ones the business's apps share (Shared\installer\scripts) carried too, with that file.

.PARAMETER Version
    The setup's version, three numbers. Defaults to the app's ApplicationDisplayVersion (1.0) and the commit count, so
    each commit's setup is newer than the last one's.

.PARAMETER Offline
    Builds the offline setup, <App>-Setup-<version>-Offline.exe, in place of the usual one: every prerequisite
    inside, for a PC with no internet (several hundred MB, and a 280 MB download the first time, WebView2's full installer).
    Run the script once without it and once with it for both.

.PARAMETER UpdatePrerequisites
    Rewrites Shared\installer\prerequisites.json, the prerequisites every app's setup installs where a PC lacks them, with .NET 11's latest
    runtimes (from Microsoft's release notes) and the PostgreSQL build -PostgresVersion names (its SHA-256 from EDB),
    then stops: review the change, commit it, and build.

.PARAMETER PostgresVersion
    With -UpdatePrerequisites: EDB's build of PostgreSQL 19, such as 19.1-1. Defaults to the one in prerequisites.json.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [string]$App,
    [string]$Service,
    [string[]]$Scripts = @(),
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')]
    [string]$Version,
    [switch]$Offline,
    [switch]$UpdatePrerequisites,
    [ValidatePattern('^19\.\d+-\d+$')]
    [string]$PostgresVersion
)

$ErrorActionPreference = 'Stop'
$top = Split-Path -Parent $PSScriptRoot
$repo = Join-Path $top $App

# Run by itself, it doesn't know the app's service, and a setup without one fails at its install: the app's own script does.
if (-not $UpdatePrerequisites -and $MyInvocation.ScriptName -notlike '*\Build-Installer.ps1') {
    $own = Join-Path $repo 'scripts\Build-Installer.ps1'
    if (-not (Test-Path -LiteralPath $own)) { throw "$App isn't one of the apps: there's no $own." }
    $given = @{}
    if ($Version) { $given['Version'] = $Version }
    # Splatted, a switch doesn't come through the app's script as one.
    if ($Offline) { & $own @given -Offline } else { & $own @given }
    exit $LASTEXITCODE
}

. (Join-Path $PSScriptRoot 'AppCommits.ps1')
$project = Join-Path $repo "src\$App.Maui\$App.Maui.csproj"
$setupProject = Join-Path $repo "installer\$App.Setup\$App.Setup.csproj"
$artifacts = Join-Path $repo 'artifacts\installer'
$published = Join-Path $artifacts 'app'
$servicePublished = Join-Path $artifacts 'service'
$prerequisitesFile = Join-Path $top 'Shared\installer\prerequisites.json'
$setupPublished = Join-Path $artifacts 'setup'
$carriedScripts = Join-Path $artifacts 'scripts'
$packed = Join-Path $artifacts 'packed-prerequisites'
$prerequisitesDir = Join-Path $artifacts 'prerequisites'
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
    $Version = Get-AppVersion $repo
    if (-not $Version) {
        throw 'Could not work out the version: pass -Version.'
    }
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

if (Test-Uncommitted $repo) {
    Write-Warning 'The working tree has changes not committed: the setup carries them, under the last commit''s version.'
}

# Fresh folders, so the setup carries what these publishes made and nothing an earlier one left.
foreach ($folder in $published, $servicePublished, $setupPublished, $carriedScripts, $packed) {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
}
Write-Host "Publishing $App $Version (a few minutes)..."
# The setup's version, which the app then shows in its Settings' About and writes in its log.
dotnet publish $project --configuration Release --output $published --nologo "-p:ApplicationDisplayVersion=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}
if ($Service) {
    Write-Host "Publishing $Service..."
    dotnet publish (Join-Path $repo "src\$Service\$Service.csproj") --configuration Release --output $servicePublished --nologo "-p:Version=$Version"
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish of $Service failed with exit code $LASTEXITCODE."
    }
}

# Each program has to say the setup's version: MMS Server refuses an app of another than its own (TinapayanMMS's
# docs/adr/0002), so a build that lost it would install an app that can't be signed in to.
$programs = @(Join-Path $published "$App.Maui.exe")
if ($Service) { $programs += Join-Path $servicePublished "$Service.exe" }
foreach ($program in $programs) {
    $says = (Get-Item -LiteralPath $program).VersionInfo.ProductVersion
    if (($says -split '\+')[0] -ne $Version) {
        throw "$program says it's version $says, not $Version."
    }
}

Write-Host 'Publishing setup (NativeAOT)...'
dotnet publish $setupProject --configuration Release --output $setupPublished --nologo "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish of setup failed with exit code $LASTEXITCODE."
}

# The administrator's scripts the manuals name, so a PC with only the setup has them, in Program Files\<App>\Scripts.
# The shared ones go by the app's names for them, with what they ask of the app beside them.
New-Item -ItemType Directory -Force -Path $carriedScripts, $packed | Out-Null
foreach ($script in $Scripts) {
    Copy-Item -LiteralPath (Join-Path $repo "scripts\$script") -Destination $carriedScripts
}
$appFile = Join-Path $repo 'installer\app.psd1'
if (Test-Path -LiteralPath $appFile) {
    $api = (Import-PowerShellDataFile -LiteralPath $appFile).Api
    Copy-Item -LiteralPath $appFile -Destination $carriedScripts
    foreach ($script in Get-ChildItem -LiteralPath (Join-Path $top 'Shared\installer\scripts') -Filter '*.ps1') {
        $isForApi = $script.BaseName -in 'New-DatabaseReader', 'Setup-Api', 'Uninstall-Api'
        # Trying setup is for where it's built.
        if ($script.BaseName -ne 'Test-Setup' -and ($api -or -not $isForApi)) {
            $carriedAs = $script.BaseName -replace '-App$', "-$App" -replace '-Api$', "-$($api.Folder)"
            Copy-Item -LiteralPath $script.FullName -Destination (Join-Path $carriedScripts "$carriedAs.ps1")
        }
    }
}
Copy-Item -LiteralPath $prerequisitesFile -Destination $packed

if ($Offline) {
    # The prerequisites, each downloaded once and checked before it's carried: a file that fails its check is downloaded
    # again, and one that fails again stops the build.
    function Test-Prerequisite($Item, [string]$File) {
        if (-not (Test-Path -LiteralPath $File)) { return $false }
        if ($Item.sha512) { return (Get-FileHash -LiteralPath $File -Algorithm SHA512).Hash -eq $Item.sha512.ToUpperInvariant() }
        if ($Item.sha256) { return (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -eq $Item.sha256.ToUpperInvariant() }
        $signature = Get-AuthenticodeSignature -LiteralPath $File
        $signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject -match "(^|, )O=$([regex]::Escape($Item.signer))(,|$)"
    }
    New-Item -ItemType Directory -Force -Path $prerequisitesDir | Out-Null
    foreach ($item in (Get-Content -LiteralPath $prerequisitesFile -Raw | ConvertFrom-Json).prerequisites | Where-Object { $_.id -ne 'WebView2' }) {
        $file = Join-Path $prerequisitesDir $item.file
        if (-not (Test-Prerequisite $item $file)) {
            Write-Host "Downloading $($item.name) $($item.version)..."
            Invoke-WebRequest -Uri $item.url -OutFile $file -UseBasicParsing
            if (-not (Test-Prerequisite $item $file)) {
                Remove-Item -LiteralPath $file -Force
                throw "$($item.file), from $($item.url), isn't the file prerequisites.json names (its hash or signature). Nothing was built from it."
            }
        }
        Copy-Item -LiteralPath $file -Destination $packed
    }
}

# Setup appends what it installs to a copy of itself. It asks for an administrator to run; packing needs none, so it's
# run as the invoker (Windows' RunAsInvoker), for this command alone.
$name = "$App-Setup-$Version$(if ($Offline) { '-Offline' })"
$setup = Join-Path $artifacts "$name.exe"
Write-Host "Packing $name.exe..."
$previous = $env:__COMPAT_LAYER
$env:__COMPAT_LAYER = 'RunAsInvoker'
try {
    $serviceFiles = if ($Service) { '--service-files', $servicePublished } else { @() }
    & (Join-Path $setupPublished "$App-Setup.exe") --pack --version $Version --app $published @serviceFiles --scripts $carriedScripts --prerequisites $packed --out $setup
    if ($LASTEXITCODE -ne 0) {
        throw "Packing the setup failed with exit code $LASTEXITCODE."
    }
}
finally {
    $env:__COMPAT_LAYER = $previous
}
Write-Host "Built $setup ($([Math]::Round((Get-Item -LiteralPath $setup).Length / 1MB)) MB)."
