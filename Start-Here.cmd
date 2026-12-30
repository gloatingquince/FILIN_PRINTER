@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-And-Install.ps1"
if errorlevel 1 (
  echo.
  echo Сборка или установка завершилась ошибкой. См. сообщение выше.
) else (
  echo.
  echo FILIN Batch Export установлен. Перезапустите Revit 2025.
)
pause
