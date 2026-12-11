<#
.SYNOPSIS
    Removes the Recipe API from this PC: its service and firewall rule, and its data folder, with its key. Run it in an
    administrator PowerShell.

.DESCRIPTION
    Takes the Recipe API out of the installed TinapayanRMS, leaving the app as it is: by setup's own copy
    (--no-recipe-api, as its Remove the Recipe API does), or for an install from before setup, the MSI's Recipe API
    feature, found by its upgrade code (docs/adr/0023). Then it deletes %ProgramData%\TinapayanRMS\RecipeApi, with the
    key, the role's password and the logs, which setup's removal keeps, so a later setup makes a new key. It also takes away a per-user copy an earlier Install-RecipeApi.ps1 put in this Windows user's
    profile. The database is left as it is: the API only ever read it.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$serviceName = 'TinapayanRMSRecipeApi'
$dataFolder = Join-Path $env:ProgramData 'TinapayanRMS\RecipeApi'

# The upgrade code of TinapayanRMS's MSI, which installed the versions before setup (docs/adr/0023).
$upgradeCode = '{4E4A8926-1F88-40FF-A780-B8EC774B5CE3}'
$setupEntryKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TinapayanRMS'

$legacyFolder = Join-Path $env:LOCALAPPDATA 'Programs\TinapayanRMS.RecipeApi'
$legacyExe = Join-Path $legacyFolder 'TinapayanRMS.RecipeApi.exe'
$legacyStartup = Join-Path ([Environment]::GetFolderPath('Startup')) 'TinapayanRMS Recipe API.lnk'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw 'Removing the Recipe API needs an administrator: open PowerShell as an administrator and run this again.'
}

$setupEntry = Get-ItemProperty -LiteralPath $setupEntryKey -ErrorAction SilentlyContinue
if ((Get-Service -Name $serviceName -ErrorAction SilentlyContinue) -and $setupEntry -and $setupEntry.PSObject.Properties['TinapayanRMSSetup']) {
    Write-Host "Removing the Recipe API from TinapayanRMS $($setupEntry.DisplayVersion)..."
    $cached = ($setupEntry.QuietUninstallString -split '"')[1]
    $remove = Start-Process -FilePath $cached -ArgumentList '--no-recipe-api', '--yes' -Wait -PassThru
    if ($remove.ExitCode -ne 0) {
        throw "Removing the Recipe API failed (setup's exit code $($remove.ExitCode)). What it did is in %ProgramData%\TinapayanRMS\Setup\Logs."
    }
    Write-Host 'Removed the Recipe API service and its firewall rule.'
}
elseif (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    foreach ($product in @($installer.RelatedProducts($upgradeCode))) {
        Write-Host "Removing the Recipe API from TinapayanRMS ($product)..."
        $remove = Start-Process msiexec.exe -ArgumentList '/i', $product, 'REMOVE=RecipeApi', '/passive', '/norestart' -Wait -PassThru
        if ($remove.ExitCode -notin 0, 3010) {
            throw "Removing the Recipe API failed (msiexec exit code $($remove.ExitCode))."
        }
    }
    if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
        throw "The $serviceName service is still there, though neither setup nor the MSI installed TinapayanRMS with it."
    }
    Write-Host 'Removed the Recipe API service and its firewall rule.'
}
else {
    Write-Host 'The Recipe API service isn''t installed.'
}

if (Test-Path -LiteralPath $dataFolder) {
    Remove-Item -LiteralPath $dataFolder -Recurse -Force
    Write-Host "Removed $dataFolder, with the key."
}

# A per-user copy from before the API came with the MSI.
$running = Get-Process -Name 'TinapayanRMS.RecipeApi' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $legacyExe }
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
}
if (Test-Path -LiteralPath $legacyStartup) {
    Remove-Item -LiteralPath $legacyStartup -Force
    Write-Host "Removed $legacyStartup"
}
Get-NetFirewallRule -DisplayName 'TinapayanRMS Recipe API' -ErrorAction SilentlyContinue |
    Where-Object { ($_ | Get-NetFirewallApplicationFilter).Program -eq $legacyExe } |
    Remove-NetFirewallRule
if (Test-Path -LiteralPath $legacyFolder) {
    Remove-Item -LiteralPath $legacyFolder -Recurse -Force
    Write-Host "Removed $legacyFolder"
}
