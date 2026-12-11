<#
.SYNOPSIS
    Removes the Sales Order API from this PC: the MSI's Sales Order API feature (its service and firewall rule) and its
    data folder, with its key. Run it in an administrator PowerShell.

.DESCRIPTION
    Takes the Sales Order API feature out of the installed TinapayanSMS, found by the MSI's upgrade code, leaving the app
    as it is, then deletes %ProgramData%\TinapayanSMS\SalesOrderApi, with the key, the role's password and the logs, so a
    later setup makes a new key. The database is left as it is: the API only ever read it. As TinapayanRMS's
    Uninstall-RecipeApi.ps1.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$serviceName = 'TinapayanSMSSalesOrderApi'
$dataFolder = Join-Path $env:ProgramData 'TinapayanSMS\SalesOrderApi'

# The MSI's upgrade code (installer\Package.wxs): the app's for good, whatever its version.
$upgradeCode = '{F00AE85E-8060-4834-A07F-23268D9E17E4}'

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    throw 'Removing the Sales Order API needs an administrator: open PowerShell as an administrator and run this again.'
}

if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    foreach ($product in @($installer.RelatedProducts($upgradeCode))) {
        Write-Host "Removing the Sales Order API from TinapayanSMS ($product)..."
        $remove = Start-Process msiexec.exe -ArgumentList '/i', $product, 'REMOVE=SalesOrderApi', '/passive', '/norestart' -Wait -PassThru
        if ($remove.ExitCode -notin 0, 3010) {
            throw "Removing the Sales Order API failed (msiexec exit code $($remove.ExitCode))."
        }
    }
    if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
        throw "The $serviceName service is still there, though no TinapayanSMS installed by the MSI has it."
    }
    Write-Host 'Removed the Sales Order API service and its firewall rule.'
}
else {
    Write-Host 'The Sales Order API service isn''t installed.'
}

if (Test-Path -LiteralPath $dataFolder) {
    Remove-Item -LiteralPath $dataFolder -Recurse -Force
    Write-Host "Removed $dataFolder, with the key."
}
