$ErrorActionPreference = "Stop"
$addinRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\2025"
$manifest = Join-Path $addinRoot "FILIN.BatchExport.addin"
$installDir = Join-Path $addinRoot "FILIN.BatchExport"
if (Test-Path $manifest) { Remove-Item $manifest -Force }
if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
Write-Host "FILIN Batch Export удалён. JSON-профили в AppData\FILIN сохранены."
