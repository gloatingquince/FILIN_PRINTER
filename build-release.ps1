[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

if ($Version -notmatch '^v?\d+\.\d+\.\d+([+-][0-9A-Za-z.-]+)?$') {
    throw "Некорректный тег '$Version'. Используйте формат v1.2.3 или 1.2.3."
}

$projectRoot = $PSScriptRoot
$project = Join-Path $projectRoot "FILIN.BatchExport.csproj"
$installerScript = Join-Path $projectRoot "installer\FILIN_BatchExport.iss"
if (!(Test-Path -LiteralPath $project)) { throw "Не найден проект: $project" }
if (!(Test-Path -LiteralPath $installerScript)) { throw "Не найден Inno Setup script: $installerScript" }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET SDK не найден. Установите .NET 8 SDK и .NET 10 SDK."
}

$sdkLines = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0) { throw "Не удалось получить список .NET SDK." }
$sdkMajors = @()
foreach ($line in $sdkLines) {
    if ($line -match '^\s*(\d+)\.\d+\.\d+') { $sdkMajors += [int]$Matches[1] }
}
foreach ($required in @(8, 10)) {
    if (-not ($sdkMajors | Where-Object { $_ -ge $required })) {
        throw "Для релиза нужны .NET SDK 8 и 10. Установленные SDK: $($sdkLines -join '; ')"
    }
}

$isccCandidates = @(
    (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
    (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
$iscc = $isccCandidates | Select-Object -First 1
if (-not $iscc) {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { $iscc = $command.Source }
}
if (-not $iscc) {
    throw "Не найден Inno Setup 6 compiler (ISCC.exe). Установите Inno Setup 6."
}

# IMPORTANT: keep the staging paths fixed. The .iss file uses paths relative
# to installer\FILIN_BatchExport.iss; putting a tag (especially one beginning
# with 'v') into those paths caused ISPP to resolve the payload incorrectly.
$stagingName = "_FILIN_BatchExport_Staging"
$stagingDir = Join-Path $projectRoot "dist\$stagingName"
$payloadDir = Join-Path $stagingDir "payload"

$releaseName = "FILIN_BatchExport-$Version"
$releaseDir = Join-Path $projectRoot "dist\$releaseName"

if (Test-Path -LiteralPath $stagingDir) {
    Remove-Item -LiteralPath $stagingDir -Recurse -Force
}
if (Test-Path -LiteralPath $releaseDir) {
    Remove-Item -LiteralPath $releaseDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null

$targets = @("net8.0-windows", "net10.0-windows")
foreach ($tfm in $targets) {
    $targetOutput = Join-Path $payloadDir $tfm
    New-Item -ItemType Directory -Force -Path $targetOutput | Out-Null

    Write-Host "Публикация $tfm..." -ForegroundColor Cyan
    & dotnet publish $project `
        --configuration $Configuration `
        --framework $tfm `
        --output $targetOutput `
        -p:UseAppHost=false `
        -p:SelfContained=false

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish завершился ошибкой для $tfm."
    }

    $mainDll = Join-Path $targetOutput "FILIN.BatchExport.dll"
    $depsFile = Join-Path $targetOutput "FILIN.BatchExport.deps.json"
    if (!(Test-Path -LiteralPath $mainDll)) { throw "Не создана основная DLL: $mainDll" }
    if (!(Test-Path -LiteralPath $depsFile)) { throw "Не создан файл зависимостей: $depsFile" }

    # RevitAPI assemblies are host-provided and must not be redistributed.
    foreach ($apiName in @("RevitAPI.dll", "RevitAPIUI.dll")) {
        if (Test-Path -LiteralPath (Join-Path $targetOutput $apiName)) {
            throw "$apiName оказался в папке публикации. API-сборки Revit нельзя включать в установщик."
        }
    }
}

$noticesSource = Join-Path $projectRoot "THIRD-PARTY-NOTICES.txt"
if (Test-Path -LiteralPath $noticesSource) {
    Copy-Item -LiteralPath $noticesSource -Destination (Join-Path $releaseDir "THIRD-PARTY-NOTICES.txt") -Force
}

$releaseReadme = Join-Path $releaseDir "README_RU.txt"
@"
FILIN Batch Export $Version

Установщик: FILIN_BatchExport-Setup-$Version.exe
Поддержка:
- Revit 2025.0–2025.4 (.NET 8)
- Revit 2025.5+ (.NET 10)

Установка выполняется автоматически в профиль текущего пользователя и не требует прав администратора.
Установщик ищет Revit 2025 в реестре Autodesk/Windows и стандартных каталогах, затем выбирает совместимый runtime.
Если система не содержит корректной записи об установке, предлагается выбрать сам файл Revit.exe.

Сборки RevitAPI.dll и RevitAPIUI.dll не распространяются. Они предоставляются установленным Revit.
"@ | Set-Content -LiteralPath $releaseReadme -Encoding UTF8

Write-Host "Компиляция Inno Setup installer..." -ForegroundColor Cyan
$numericVersion = $Version -replace '^v', ''
$versionDefine = '/DMyAppVersion="' + $numericVersion + '"'
& $iscc $versionDefine $installerScript
if ($LASTEXITCODE -ne 0) {
    throw "ISCC завершился ошибкой при сборке установщика."
}

# The .iss writes to the fixed staging directory. Only after a successful
# compile is the versioned setup moved to the final release folder.
$compiledSetupPath = Join-Path $stagingDir "FILIN_BatchExport-Setup.exe"
$setupPath = Join-Path $releaseDir "FILIN_BatchExport-Setup-$Version.exe"

if (!(Test-Path -LiteralPath $compiledSetupPath)) {
    throw "Inno Setup завершился без ожидаемого файла: $compiledSetupPath"
}

Move-Item -LiteralPath $compiledSetupPath -Destination $setupPath -Force

if (!(Test-Path -LiteralPath $setupPath)) {
    throw "Не удалось переместить установщик: $setupPath"
}

# Staging contains only temporary payload and the unversioned installer.
Remove-Item -LiteralPath $stagingDir -Recurse -Force

Write-Host "`nРелизная сборка готова:" -ForegroundColor Green
Write-Host $setupPath
