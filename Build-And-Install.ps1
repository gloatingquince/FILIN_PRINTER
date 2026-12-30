param(
    [string]$RevitInstallDir = "$env:ProgramFiles\Autodesk\Revit 2025"
)

$ErrorActionPreference = "Stop"
$buildScript = Join-Path $PSScriptRoot "Build-All.ps1"
$installScript = Join-Path $PSScriptRoot "Install.ps1"

& $buildScript -RevitInstallDir $RevitInstallDir
if ($LASTEXITCODE -ne 0) { throw "Сборка не завершена." }

& $installScript -RevitInstallDir $RevitInstallDir
if ($LASTEXITCODE -ne 0) { throw "Установка не завершена." }

Write-Host "`nГотово. Перезапустите Revit 2025 и откройте вкладку FILIN." -ForegroundColor Green
