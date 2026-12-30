[CmdletBinding()]
param(
    [string]$TargetFramework = '',
    [string]$RevitExePath = '',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '.NET SDK не найден. Установите .NET 8 SDK или .NET 10 SDK.'
}

if (-not [string]::IsNullOrWhiteSpace($TargetFramework) -and
    $TargetFramework -notin @('net8.0-windows', 'net10.0-windows')) {
    throw "Неподдерживаемый TargetFramework: $TargetFramework"
}

$project = Join-Path $PSScriptRoot 'FILIN.BatchExport.csproj'
if (!(Test-Path -LiteralPath $project)) {
    throw "Не найден проект: $project"
}

if ([string]::IsNullOrWhiteSpace($TargetFramework)) {
    . (Join-Path $PSScriptRoot 'RevitDetection.ps1')
    $revit = Resolve-FilinRevit2025 -RevitExePath $RevitExePath
    $TargetFramework = $revit.Framework
    Write-Host "Найден Revit 2025: $($revit.RevitExe) ($($revit.Version))" -ForegroundColor Cyan
}

$sdkLines = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0) { throw 'Не удалось получить список .NET SDK.' }
$requiredMajor = if ($TargetFramework -eq 'net10.0-windows') { 10 } else { 8 }
$hasSdk = $false
foreach ($line in $sdkLines) {
    if ($line -match '^\s*(\d+)\.\d+\.\d+' -and [int]$Matches[1] -ge $requiredMajor) {
        $hasSdk = $true
        break
    }
}
if (-not $hasSdk) {
    throw "Для $TargetFramework требуется .NET SDK $requiredMajor или новее. Установленные SDK: $($sdkLines -join '; ')"
}

Write-Host "Сборка FILIN Batch Export: $TargetFramework" -ForegroundColor Cyan
& dotnet build $project --configuration $Configuration --framework $TargetFramework
if ($LASTEXITCODE -ne 0) {
    throw "Сборка завершилась ошибкой для $TargetFramework."
}

Write-Host "Сборка завершена: bin\$Configuration\$TargetFramework" -ForegroundColor Green
