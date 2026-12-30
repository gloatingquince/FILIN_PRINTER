[CmdletBinding()]
param(
    [string]$RevitExePath = ""
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'RevitDetection.ps1')

$revit = Resolve-FilinRevit2025 -RevitExePath $RevitExePath
$tfm = $revit.Framework
$buildDir = Join-Path $PSScriptRoot "bin\Release\$tfm"
$dll = Join-Path $buildDir 'FILIN.BatchExport.dll'

if (!(Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw "Не найдена сборка $tfm. Сначала выполните Build-All.ps1. Ожидается: $dll"
}

# Per-user Revit add-in locations; no HKLM, Program Files or elevation is used.
$addinRoot = Join-Path $env:APPDATA 'Autodesk\Revit\Addins\2025'
$installDir = Join-Path $addinRoot 'FILIN.BatchExport'
New-Item -ItemType Directory -Force -Path $addinRoot | Out-Null

if (Test-Path -LiteralPath $installDir) {
    Remove-Item -LiteralPath $installDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# Copy the complete publish output, including managed/native NuGet dependencies.
Get-ChildItem -LiteralPath $buildDir -File -Recurse | ForEach-Object {
    $relative = $_.FullName.Substring($buildDir.Length).TrimStart([char[]]'\/')
    $destination = Join-Path $installDir $relative
    $destinationDir = Split-Path -Parent $destination
    New-Item -ItemType Directory -Force -Path $destinationDir | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
}

$assemblyPath = [Security.SecurityElement]::Escape(
    (Join-Path $installDir 'FILIN.BatchExport.dll')
)
$manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>FILIN Batch Export</Name>
    <Assembly>$assemblyPath</Assembly>
    <AddInId>9A7F2B51-8D30-4D0A-AF11-25B5F1000001</AddInId>
    <FullClassName>FILIN.BatchExport.App</FullClassName>
    <VendorId>FILN</VendorId>
    <VendorDescription>FILIN</VendorDescription>
  </AddIn>
</RevitAddIns>
"@

$manifestPath = Join-Path $addinRoot 'FILIN.BatchExport.addin'
Set-Content -LiteralPath $manifestPath -Value $manifest -Encoding UTF8

Write-Host "FILIN Batch Export установлен для Revit 2025 ($($revit.Version), $tfm)." -ForegroundColor Green
Write-Host "Обнаружен Revit.exe: $($revit.RevitExe)"
Write-Host "Папка установки: $installDir"
Write-Host "Профили PDF сохраняются отдельно: $env:APPDATA\FILIN\BatchExport"
Write-Host 'Установка выполнена для текущего пользователя, права администратора не требуются.' -ForegroundColor Green
Write-Host 'Перезапустите Revit 2025.'
