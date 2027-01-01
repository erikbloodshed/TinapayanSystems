<#
.SYNOPSIS
    Builds the setup of all the business's apps, TinapayanSystems-Setup-<version>.exe: one file that carries each app's own
    setup and runs them one after another, asking once which to install and where the business's data is (docs/adr/0012).

.DESCRIPTION
    Builds each app's setup first, as its own scripts\Build-Installer.ps1 does, so each is in its artifacts\installer too,
    to install alone. Then publishes the program that carries them (Shared\src\Tinapayan.Shared.Setup.All, NativeAOT) and
    has it append them to itself, with the list of them (installer\apps.json), into
    artifacts\installer\TinapayanSystems-Setup-<version>.exe, at the repository's top.

    Its version is 1.0 and the count of all the repository's commits. It takes what Build-Setup.ps1 takes: the .NET SDK,
    the maui-windows workload, SYNCFUSION_LICENSE_KEY and Visual Studio's C++ tools. It carries the license key, as the
    apps' setups do: keep it within the business.

    For a PC with no internet, build each app's own with -Offline: this one's apps fetch what the PC lacks.

.EXAMPLE
    pwsh -ExecutionPolicy Bypass -File scripts/Build-AllSetup.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$top = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'AppCommits.ps1')
$artifacts = Join-Path $top 'artifacts\installer'
$published = Join-Path $artifacts 'setup'
$carried = Join-Path $artifacts 'setups'
$list = Join-Path $top 'installer\apps.json'

foreach ($folder in $published, $carried) {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
    New-Item -ItemType Directory -Path $folder | Out-Null
}

# Each app's own setup, at this commit's version. Copied as a hard link: they're over 100 MB each.
foreach ($app in (Get-Content -LiteralPath $list -Raw | ConvertFrom-Json).apps.name) {
    $folder = Join-Path $top $app
    $setup = Join-Path $folder "artifacts\installer\$app-Setup-$(Get-AppVersion $folder).exe"
    & (Join-Path $folder 'scripts\Build-Installer.ps1')
    if ($LASTEXITCODE -ne 0) {
        throw "Building $app's setup failed."
    }
    New-Item -ItemType HardLink -Path (Join-Path $carried (Split-Path -Leaf $setup)) -Target $setup | Out-Null
}
Copy-Item -LiteralPath $list -Destination $carried

$version = "1.0.$(git -C $top rev-list --count --full-history HEAD)"
Write-Host "Publishing the setup of them all $version (NativeAOT)..."
dotnet publish (Join-Path $top 'Shared\src\Tinapayan.Shared.Setup.All\Tinapayan.Shared.Setup.All.csproj') --configuration Release --output $published --nologo "-p:Version=$version"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE."
}

# It asks for an administrator to run; packing needs none, so it's run as the invoker, for this command alone.
$out = Join-Path $artifacts "TinapayanSystems-Setup-$version.exe"
Write-Host "Packing $(Split-Path -Leaf $out)..."
$previous = $env:__COMPAT_LAYER
$env:__COMPAT_LAYER = 'RunAsInvoker'
try {
    & (Join-Path $published 'Tinapayan-Setup.exe') --version $version --setups $carried --out $out
    if ($LASTEXITCODE -ne 0) {
        throw "Packing failed with exit code $LASTEXITCODE."
    }
}
finally {
    $env:__COMPAT_LAYER = $previous
}
Remove-Item -LiteralPath $carried -Recurse -Force
Write-Host "Built $out ($([Math]::Round((Get-Item -LiteralPath $out).Length / 1MB)) MB)."
