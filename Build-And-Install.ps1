[CmdletBinding()]
param(
    [string]$RevitExePath = ''
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'RevitDetection.ps1')

# Detect once so both build and install use exactly the same Revit runtime.
$revit = Resolve-FilinRevit2025 -RevitExePath $RevitExePath
Write-Host "Обнаружен Revit 2025: $($revit.RevitExe)" -ForegroundColor Cyan
Write-Host "Версия: $($revit.Version); runtime: $($revit.Framework)"

$buildScript = Join-Path $PSScriptRoot 'Build-All.ps1'
$installScript = Join-Path $PSScriptRoot 'Install.ps1'

& $buildScript -RevitExePath $revit.RevitExe
if ($LASTEXITCODE -ne 0) { throw 'Сборка не завершена.' }

& $installScript -RevitExePath $revit.RevitExe
if ($LASTEXITCODE -ne 0) { throw 'Установка не завершена.' }

Write-Host "`nГотово. Перезапустите Revit 2025 и откройте вкладку FILIN." -ForegroundColor Green
