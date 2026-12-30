FILIN Batch Export — Auto Install Fix

Заменить файлы из архива в корне GitHub-репозитория, сохраняя структуру каталогов.

Основной установщик Inno Setup:
- автоматически ищет Revit 2025 в стандартных каталогах;
- проверяет Autodesk registry branches в HKLM/HKCU и 32/64-bit views;
- читает Windows Uninstall entries и App Paths;
- если обнаружение не удалось, предлагает выбрать файл Revit.exe (не папку);
- выбирает .NET 8 для 2025.0–2025.4 и .NET 10 для 2025.5+;
- устанавливается в %APPDATA% и использует PrivilegesRequired=lowest;
- не требует административных прав и не пишет в HKLM/Program Files.

Для локальной сборки и установки также обновлены RevitDetection.ps1,
Build-All.ps1, Build-And-Install.ps1 и Install.ps1.

Файлы для замены:
RevitDetection.ps1
Install.ps1
Build-All.ps1
Build-And-Install.ps1
build-release.ps1
README_RU.md
installer/FILIN_BatchExport.iss
