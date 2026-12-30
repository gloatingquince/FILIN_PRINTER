# Shared Revit 2025 detection for local build/install scripts.
# Reads only registry/filesystem locations and writes only to the current user profile.

function ConvertTo-FilinRevitExePath {
    param([AllowNull()][string]$Candidate)

    if ([string]::IsNullOrWhiteSpace($Candidate)) { return $null }

    $value = [Environment]::ExpandEnvironmentVariables($Candidate.Trim())

    # ARP DisplayIcon is often stored as: "C:\...\Revit.exe",0
    if ($value -match '(?i)^\s*"?(.+?Revit\.exe)') {
        $value = $Matches[1].Trim().Trim('"')
    }
    else {
        $value = $value.Trim('"').Trim()
        if ([IO.Path]::GetFileName($value) -ine 'Revit.exe') {
            $value = Join-Path $value 'Revit.exe'
        }
    }

    try { return [IO.Path]::GetFullPath($value) }
    catch { return $value }
}

function Get-FilinRevitVersionInfo {
    param([Parameter(Mandatory)][string]$RevitExe)

    if (!(Test-Path -LiteralPath $RevitExe -PathType Leaf)) { return $null }

    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($RevitExe)
    $versionTexts = @($info.FileVersion, $info.ProductVersion) |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

    foreach ($versionText in $versionTexts) {
        if ($versionText -match '(?<!\d)25\.(\d+)') {
            $update = [int]$Matches[1]
            return [pscustomobject]@{
                RevitExe   = $RevitExe
                Version    = $versionText
                Update     = $update
                Framework  = if ($update -ge 5) { 'net10.0-windows' } else { 'net8.0-windows' }
            }
        }
    }

    return $null
}

function Find-FilinRevit2025 {
    [CmdletBinding()]
    param([string]$RevitExePath)

    $rawCandidates = [System.Collections.Generic.List[string]]::new()

    if (-not [string]::IsNullOrWhiteSpace($RevitExePath)) {
        $rawCandidates.Add($RevitExePath)
    }
    else {
        # Running Revit is the most reliable candidate when it is already open.
        Get-Process -Name Revit -ErrorAction SilentlyContinue | ForEach-Object {
            try {
                $path = $_.MainModule.FileName
                if ($path) { $rawCandidates.Add($path) }
            }
            catch { }
        }

        $programFiles = ${env:ProgramFiles}
        if ($programFiles) {
            $rawCandidates.Add((Join-Path $programFiles 'Autodesk\Revit 2025\Revit.exe'))
        }
        $programFilesX86 = ${env:ProgramFiles(x86)}
        if ($programFilesX86) {
            $rawCandidates.Add((Join-Path $programFilesX86 'Autodesk\Revit 2025\Revit.exe'))
        }
        $rawCandidates.Add('C:\Autodesk\Revit 2025\Revit.exe')

        # Autodesk product registry trees. Search only these small branches.
        $autodeskRoots = @(
            'HKLM:\SOFTWARE\Autodesk\Revit',
            'HKLM:\SOFTWARE\WOW6432Node\Autodesk\Revit',
            'HKCU:\SOFTWARE\Autodesk\Revit',
            'HKCU:\SOFTWARE\WOW6432Node\Autodesk\Revit'
        )

        foreach ($root in $autodeskRoots) {
            if (!(Test-Path -LiteralPath $root)) { continue }
            $keys = @()
            try { $keys += Get-Item -LiteralPath $root -ErrorAction Stop } catch { }
            try { $keys += Get-ChildItem -LiteralPath $root -Recurse -ErrorAction SilentlyContinue } catch { }

            foreach ($key in $keys) {
                try {
                    $entry = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction Stop
                    foreach ($property in $entry.PSObject.Properties) {
                        if ($property.Name -match '(?i)^(InstallLocation|InstallPath|InstallDir|InstallationLocation|RevitInstallPath|DisplayIcon|Path)$' -and
                            $property.Value -is [string]) {
                            $rawCandidates.Add([string]$property.Value)
                        }
                    }
                }
                catch { }
            }
        }

        # Windows uninstall entries catch customized Autodesk install folders.
        $uninstallRoots = @(
            'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
            'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
            'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
            'HKCU:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'
        )

        foreach ($root in $uninstallRoots) {
            if (!(Test-Path -LiteralPath $root)) { continue }
            foreach ($key in (Get-ChildItem -LiteralPath $root -ErrorAction SilentlyContinue)) {
                try {
                    $entry = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction Stop
                    if ($entry.DisplayName -match '(?i)revit' -and $entry.DisplayName -match '2025') {
                        foreach ($name in @('InstallLocation', 'InstallPath', 'InstallDir', 'DisplayIcon')) {
                            $property = $entry.PSObject.Properties[$name]
                            if ($property -and $property.Value -is [string]) {
                                $rawCandidates.Add([string]$property.Value)
                            }
                        }
                    }
                }
                catch { }
            }
        }

        # Windows App Paths, if Autodesk has registered it.
        $appPathKeys = @(
            'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Revit.exe',
            'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Revit.exe'
        )
        foreach ($key in $appPathKeys) {
            if (Test-Path -LiteralPath $key) {
                try {
                    $entry = Get-Item -LiteralPath $key
                    $rawCandidates.Add([string]$entry.GetValue(''))
                }
                catch { }
            }
        }
    }

    $detectedCandidates = foreach ($raw in $rawCandidates) {
        $exe = ConvertTo-FilinRevitExePath -Candidate $raw
        if ($exe) {
            $result = Get-FilinRevitVersionInfo -RevitExe $exe
            if ($result) { $result }
        }
    }

    return $detectedCandidates |
        Sort-Object -Property Update, Version -Descending |
        Select-Object -First 1
}

function Resolve-FilinRevit2025 {
    [CmdletBinding()]
    param([string]$RevitExePath)

    $result = Find-FilinRevit2025 -RevitExePath $RevitExePath
    if ($result) { return $result }

    if (-not [string]::IsNullOrWhiteSpace($RevitExePath)) {
        throw "Указанный файл не является Revit 2025 или не удалось прочитать его версию: $RevitExePath"
    }

    # Fallback only when Windows/Autodesk registration is missing or damaged.
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = [System.Windows.Forms.OpenFileDialog]::new()
    $dialog.Title = 'Выберите Revit.exe версии 2025'
    $dialog.Filter = 'Revit executable (Revit.exe)|Revit.exe'
    $dialog.FileName = 'Revit.exe'
    $dialog.CheckFileExists = $true
    $dialog.Multiselect = $false

    try {
        if ($dialog.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
            throw 'Установка отменена: Revit 2025 не найден автоматически и файл Revit.exe не выбран.'
        }

        $result = Find-FilinRevit2025 -RevitExePath $dialog.FileName
        if (-not $result) {
            throw 'Выбранный файл не является Revit 2025 либо не удалось прочитать его версию.'
        }

        return $result
    }
    finally {
        $dialog.Dispose()
    }
}
