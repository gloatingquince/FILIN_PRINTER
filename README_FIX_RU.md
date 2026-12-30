FILIN Batch Export — Inno Setup HKEY type fix

Причина ошибки:
Inno Setup 6.7.1 Pascal Script в этой среде не распознаёт тип HKEY в объявлениях параметров процедур.

Исправление:
В installer/FILIN_BatchExport.iss во всех четырёх объявлениях процедур
const RootKey: HKEY
заменено на
const RootKey: Integer

Вызовы с HKEY_LOCAL_MACHINE_64, HKEY_LOCAL_MACHINE_32,
HKEY_CURRENT_USER_64 и HKEY_CURRENT_USER_32 оставлены без изменений.

Как применить:
Распаковать содержимое архива в корень репозитория FILIN_PRINTER с заменой файла:
installer/FILIN_BatchExport.iss
Затем commit/push и повторно запустить GitHub Actions.

Примечание: Inno Setup Compiler не запускался в среде подготовки; исправление подтверждено статической проверкой исходника.
