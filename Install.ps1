param(
    [string]$RevitInstallDir = "$env:ProgramFiles\Autodesk\Revit 2025"
)

$ErrorActionPreference = "Stop"

$revitExe = Join-Path $RevitInstallDir "Revit.exe"
$revitApi = Join-Path $RevitInstallDir "RevitAPI.dll"
if (!(Test-Path $revitExe) -or !(Test-Path $revitApi)) {
    throw "Не найден Revit 2025. Укажите корректную папку через -RevitInstallDir."
}

$versionInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($revitExe)
$versionText = $versionInfo.ProductVersion
if ([string]::IsNullOrWhiteSpace($versionText)) { $versionText = $versionInfo.FileVersion }
if ($versionText -notmatch '25\.(\d+)') {
    throw "Не удалось определить обновление Revit 2025 из версии: $versionText"
}

# Revit 2025.0-2025.4: .NET 8. Revit 2025.5+: .NET 10.
$updateNumber = [int]$Matches[1]
$tfm = if ($updateNumber -ge 5) { "net10.0-windows" } else { "net8.0-windows" }
$buildDir = Join-Path $PSScriptRoot "bin\Release\$tfm"
$dll = Join-Path $buildDir "FILIN.BatchExport.dll"

if (!(Test-Path $dll)) {
    throw "Не найдена сборка $tfm. Сначала выполните Build-All.ps1. Ожидается: $dll"
}

$addinRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\2025"
$installDir = Join-Path $addinRoot "FILIN.BatchExport"
if (Test-Path $installDir) {
    Remove-Item -LiteralPath $installDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $installDir | Out-Null

# Preserve relative paths and copy all managed/native NuGet runtime dependencies,
# including the .deps.json file used by AssemblyDependencyResolver.
Get-ChildItem -Path $buildDir -File -Recurse | ForEach-Object {
    $relative = $_.FullName.Substring($buildDir.Length).TrimStart([char[]]'\/')
    $destination = Join-Path $installDir $relative
    $destinationDir = Split-Path -Parent $destination
    New-Item -ItemType Directory -Force -Path $destinationDir | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $destination -Force
}

$assemblyPath = [Security.SecurityElement]::Escape((Join-Path $installDir "FILIN.BatchExport.dll"))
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

New-Item -ItemType Directory -Force -Path $addinRoot | Out-Null
Set-Content -Path (Join-Path $addinRoot "FILIN.BatchExport.addin") -Value $manifest -Encoding UTF8

Write-Host "FILIN Batch Export установлен для Revit $versionText ($tfm)." -ForegroundColor Green
Write-Host "Папка установки: $installDir"
Write-Host "Профили PDF: $env:APPDATA\FILIN\BatchExport\profiles.json"
Write-Host "Перезапустите Revit."
