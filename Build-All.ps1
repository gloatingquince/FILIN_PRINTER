param(
    [string]$TargetFramework = "",
    [string]$RevitInstallDir = "$env:ProgramFiles\Autodesk\Revit 2025",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET SDK не найден. Установите .NET 8 SDK или .NET 10 SDK. Для Revit 2025.5+ нужен .NET 10 SDK."
}

if (-not [string]::IsNullOrWhiteSpace($TargetFramework) -and
    $TargetFramework -notin @("net8.0-windows", "net10.0-windows")) {
    throw "Неподдерживаемый TargetFramework: $TargetFramework"
}

$project = Join-Path $PSScriptRoot "FILIN.BatchExport.csproj"
if (-not (Test-Path -LiteralPath $project)) {
    throw "Не найден проект: $project"
}

if ([string]::IsNullOrWhiteSpace($TargetFramework)) {
    $revitExe = Join-Path $RevitInstallDir "Revit.exe"
    if (!(Test-Path -LiteralPath $revitExe)) {
        throw "Не найден Revit.exe: $revitExe. Укажите -RevitInstallDir или -TargetFramework."
    }

    $versionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($revitExe)
    $versionText = $versionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($versionText)) { $versionText = $versionInfo.FileVersion }
    if ($versionText -notmatch '25\.(\d+)') {
        throw "Не удалось определить обновление Revit 2025: $versionText"
    }

    $update = [int]$Matches[1]
    $TargetFramework = if ($update -ge 5) { "net10.0-windows" } else { "net8.0-windows" }
}

$sdkLines = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0) { throw "Не удалось получить список .NET SDK." }
$requiredMajor = if ($TargetFramework -eq "net10.0-windows") { 10 } else { 8 }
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
