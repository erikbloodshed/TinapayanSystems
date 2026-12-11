<#
.SYNOPSIS
    Builds TinapayanRMS's setup, TinapayanRMS-Setup-<version>.exe (or, with -Offline, -Offline.exe): one file that installs
    the app, the Recipe API and whatever a PC lacks, in a terminal, and puts everything back if anything fails
    (docs/adr/0023).

.DESCRIPTION
    Publishes the app (src\TinapayanRMS.Maui, Release: framework-dependent ReadyToRun, unpackaged, with the Windows App
    SDK in its folder, as Install-TinapayanRMS.ps1 does) to artifacts\installer\app, the Recipe API
    (src\TinapayanRMS.RecipeApi, Release, its version the setup's, which its /status answers with) to
    artifacts\installer\recipeapi, and setup itself (installer\TinapayanRMS.Setup, NativeAOT) to
    artifacts\installer\setup; gathers the administrator's scripts (Setup-Database, New-DatabaseReader, Setup-RecipeApi,
    Reset-Password, Undo-Update, Uninstall-RecipeApi, Remove-TinapayanRMS) and installer\prerequisites.json; then has
    setup append them all to itself (its pack
    command, run as the invoker), into artifacts\installer\TinapayanRMS-Setup-<version>.exe. With -Offline, the
    prerequisites are downloaded once into artifacts\installer\prerequisites, each checked (its SHA-512 or SHA-256 in
    prerequisites.json; Microsoft's signature for WebView2's, whose addresses serve the latest), and carried too.

    Building needs what building from source does: the .NET SDK in global.json, the maui-windows workload, and the
    SYNCFUSION_LICENSE_KEY user environment variable, which the build compiles into the app, so the setup carries the
    key: keep it within the shop. NativeAOT also needs Visual Studio's C++ tools (its linker).

    The setup is unsigned, so Windows' SmartScreen may warn before its first run on a PC (More info, then Run anyway).

.PARAMETER Version
    The setup's version, three numbers. Defaults to the app's ApplicationDisplayVersion (1.0) and the commit count, so
    each commit's setup is newer than the last one's.

.PARAMETER Offline
    Builds the offline setup, TinapayanRMS-Setup-<version>-Offline.exe, in place of the usual one: every prerequisite
    inside, for a PC with no internet (several hundred MB, and a 280 MB download the first time, WebView2's full installer).
    Run the script once without it and once with it for both.

.PARAMETER UpdatePrerequisites
    Rewrites installer\prerequisites.json, the prerequisites setup installs where a PC lacks them, with .NET 11's latest
    runtimes (from Microsoft's release notes) and the PostgreSQL build -PostgresVersion names (its SHA-256 from EDB),
    then stops: review the change, commit it, and build.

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
$project = Join-Path $repo 'src\TinapayanRMS.Maui\TinapayanRMS.Maui.csproj'
$setupProject = Join-Path $repo 'installer\TinapayanRMS.Setup\TinapayanRMS.Setup.csproj'
$artifacts = Join-Path $repo 'artifacts\installer'
$published = Join-Path $artifacts 'app'
$apiProject = Join-Path $repo 'src\TinapayanRMS.RecipeApi\TinapayanRMS.RecipeApi.csproj'
$apiPublished = Join-Path $artifacts 'recipeapi'
$prerequisitesFile = Join-Path $repo 'installer\prerequisites.json'
$setupPublished = Join-Path $artifacts 'setup'
$scripts = Join-Path $artifacts 'scripts'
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
    $displayVersion = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.ApplicationDisplayVersion |
        Where-Object { $_ } | Select-Object -First 1
    # This app's commits only: the repository holds the shop's other systems too. --full-history counts merges as the
    # count did before they were brought together, so a version never drops below one already installed.
    $commits = (git -C $repo rev-list --count --full-history HEAD -- .).Trim()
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

if (git -C $repo status --porcelain -- .) {
    Write-Warning 'The working tree has changes not committed: the setup carries them, under the last commit''s version.'
}

# Fresh folders, so the setup carries what these publishes made and nothing an earlier one left.
foreach ($folder in $published, $apiPublished, $setupPublished, $scripts, $packed) {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
}
Write-Host "Publishing TinapayanRMS $Version (a few minutes)..."
dotnet publish $project --configuration Release --output $published --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}
Write-Host 'Publishing the Recipe API...'
dotnet publish $apiProject --configuration Release --output $apiPublished --nologo "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish of the Recipe API failed with exit code $LASTEXITCODE."
}

Write-Host 'Publishing setup (NativeAOT)...'
dotnet publish $setupProject --configuration Release --output $setupPublished --nologo "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish of setup failed with exit code $LASTEXITCODE."
}

# The administrator's scripts the manuals name, so a PC with only the setup has them, in Program Files\TinapayanRMS\Scripts.
New-Item -ItemType Directory -Force -Path $scripts, $packed | Out-Null
foreach ($script in 'Setup-Database.ps1', 'New-DatabaseReader.ps1', 'Setup-RecipeApi.ps1', 'Reset-Password.ps1', 'Undo-Update.ps1',
    'Uninstall-RecipeApi.ps1', 'Remove-TinapayanRMS.ps1') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $script) -Destination $scripts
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
$name = "TinapayanRMS-Setup-$Version$(if ($Offline) { '-Offline' })"
$setup = Join-Path $artifacts "$name.exe"
Write-Host "Packing $name.exe..."
$previous = $env:__COMPAT_LAYER
$env:__COMPAT_LAYER = 'RunAsInvoker'
try {
    & (Join-Path $setupPublished 'TinapayanRMS-Setup.exe') --pack --version $Version --app $published --recipe-api-files $apiPublished `
        --scripts $scripts --prerequisites $packed --out $setup
    if ($LASTEXITCODE -ne 0) {
        throw "Packing the setup failed with exit code $LASTEXITCODE."
    }
}
finally {
    $env:__COMPAT_LAYER = $previous
}
Write-Host "Built $setup ($([Math]::Round((Get-Item -LiteralPath $setup).Length / 1MB)) MB)."
