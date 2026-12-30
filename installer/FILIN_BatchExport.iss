#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif

#define MyAppName "FILIN Batch Export"
#define PayloadRoot "..\dist\_FILIN_BatchExport_Staging\payload"

[Setup]
AppId={{9A7F2B51-8D30-4D0A-AF11-25B5F1000001}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=FILIN
DefaultDirName={userappdata}\Autodesk\Revit\Addins\2025\FILIN.BatchExport
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyMemo=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
UninstallDisplayName={#MyAppName}
OutputDir=..\dist\_FILIN_BatchExport_Staging
OutputBaseFilename=FILIN_BatchExport-Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=no
RestartApplications=no

[InstallDelete]
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.json"
Type: files; Name: "{app}\*.pdb"
Type: filesandordirs; Name: "{app}\net8.0-windows"
Type: filesandordirs; Name: "{app}\net10.0-windows"

[Files]
Source: "{#PayloadRoot}\net8.0-windows\*"; DestDir: "{app}\net8.0-windows"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: UseNet8
Source: "{#PayloadRoot}\net10.0-windows\*"; DestDir: "{app}\net10.0-windows"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: UseNet10
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
Type: files; Name: "{userappdata}\Autodesk\Revit\Addins\2025\FILIN.BatchExport.addin"

[Code]
var
  SelectedTargetFramework: String;
  DetectedRevitExe: String;
  DetectedRevitVersion: String;
  DetectedRevitMinor: Integer;
  RevitExePage: TInputFileWizardPage;

function CandidateToRevitExe(const Candidate: String): String;
var
  Value: String;
  P: Integer;
begin
  Value := Trim(Candidate);
  if Value = '' then
  begin
    Result := '';
    Exit;
  end;

  { DisplayIcon values can look like: "C:\\...\\Revit.exe",0 }
  P := Pos('.EXE', UpperCase(Value));
  if P > 0 then
    Value := Copy(Value, 1, P + 3);

  StringChangeEx(Value, '"', '', True);
  Value := Trim(Value);

  if CompareText(ExtractFileName(Value), 'Revit.exe') = 0 then
    Result := Value
  else
    Result := AddBackslash(Value) + 'Revit.exe';
end;

procedure ConsiderRevitCandidate(const Candidate: String);
var
  ExePath: String;
  Major, Minor, Revision, Build: Word;
  VersionText: String;
begin
  ExePath := CandidateToRevitExe(Candidate);
  if (ExePath = '') or (not FileExists(ExePath)) then
    Exit;

  if not GetVersionComponents(ExePath, Major, Minor, Revision, Build) then
    Exit;

  if Major <> 25 then
    Exit;

  VersionText := IntToStr(Major) + '.' + IntToStr(Minor) + '.' +
    IntToStr(Revision) + '.' + IntToStr(Build);

  { If several 2025 installations are registered, use the newest update. }
  if (DetectedRevitExe = '') or
     (Minor > DetectedRevitMinor) then
  begin
    DetectedRevitExe := ExePath;
    DetectedRevitVersion := VersionText;
    DetectedRevitMinor := Minor;

    if Minor >= 5 then
      SelectedTargetFramework := 'net10.0-windows'
    else
      SelectedTargetFramework := 'net8.0-windows';
  end;
end;

procedure SearchRegistryInstallKey(const RootKey: Integer; const KeyName: String);
var
  Value: String;
begin
  if RegQueryStringValue(RootKey, KeyName, 'InstallLocation', Value) then
    ConsiderRevitCandidate(Value);
  if RegQueryStringValue(RootKey, KeyName, 'InstallPath', Value) then
    ConsiderRevitCandidate(Value);
  if RegQueryStringValue(RootKey, KeyName, 'InstallDir', Value) then
    ConsiderRevitCandidate(Value);
  if RegQueryStringValue(RootKey, KeyName, 'InstallationLocation', Value) then
    ConsiderRevitCandidate(Value);
  if RegQueryStringValue(RootKey, KeyName, 'RevitInstallPath', Value) then
    ConsiderRevitCandidate(Value);
  if RegQueryStringValue(RootKey, KeyName, 'DisplayIcon', Value) then
    ConsiderRevitCandidate(Value);
  if RegQueryStringValue(RootKey, KeyName, '', Value) then
    ConsiderRevitCandidate(Value);
end;

procedure SearchAutodeskRegistry(const RootKey: Integer);
var
  Names, ChildNames: TArrayOfString;
  BaseKey, KeyName: String;
  I, J: Integer;
begin
  BaseKey := 'SOFTWARE\Autodesk\Revit';
  SearchRegistryInstallKey(RootKey, BaseKey + '\2025');
  SearchRegistryInstallKey(RootKey, BaseKey + '\Autodesk Revit 2025');
  SearchRegistryInstallKey(RootKey, BaseKey);

  if RegGetSubkeyNames(RootKey, BaseKey, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('2025', UpperCase(Names[I])) > 0 then
      begin
        KeyName := BaseKey + '\' + Names[I];
        SearchRegistryInstallKey(RootKey, KeyName);

        { Some Autodesk builds keep the install values one level deeper. }
        if RegGetSubkeyNames(RootKey, KeyName, ChildNames) then
          for J := 0 to GetArrayLength(ChildNames) - 1 do
            SearchRegistryInstallKey(RootKey, KeyName + '\' + ChildNames[J]);
      end;
    end;
  end;
end;

procedure SearchUninstallRegistry(const RootKey: Integer);
var
  Names: TArrayOfString;
  KeyName, DisplayName, Value: String;
  I: Integer;
begin
  if not RegGetSubkeyNames(RootKey,
    'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', Names) then
    Exit;

  for I := 0 to GetArrayLength(Names) - 1 do
  begin
    KeyName := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + Names[I];
    DisplayName := '';
    if RegQueryStringValue(RootKey, KeyName, 'DisplayName', DisplayName) then
    begin
      if (Pos('REVIT', UpperCase(DisplayName)) > 0) and
         (Pos('2025', UpperCase(DisplayName)) > 0) then
      begin
        if RegQueryStringValue(RootKey, KeyName, 'InstallLocation', Value) then
          ConsiderRevitCandidate(Value);
        if RegQueryStringValue(RootKey, KeyName, 'InstallPath', Value) then
          ConsiderRevitCandidate(Value);
        if RegQueryStringValue(RootKey, KeyName, 'DisplayIcon', Value) then
          ConsiderRevitCandidate(Value);
      end;
    end;
  end;
end;

procedure SearchAppPaths(const RootKey: Integer);
var
  Value: String;
  KeyName: String;
begin
  KeyName := 'SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Revit.exe';
  if RegQueryStringValue(RootKey, KeyName, '', Value) then
    ConsiderRevitCandidate(Value);
end;

procedure AutoDetectRevit2025;
begin
  DetectedRevitExe := '';
  DetectedRevitVersion := '';
  DetectedRevitMinor := -1;
  SelectedTargetFramework := '';

  { Normal Autodesk installation folders first. }
  ConsiderRevitCandidate(ExpandConstant('{autopf}\Autodesk\Revit 2025'));
  ConsiderRevitCandidate(ExpandConstant('{autopf32}\Autodesk\Revit 2025'));
  ConsiderRevitCandidate('C:\Autodesk\Revit 2025');

  { Autodesk product registration, both registry views and current user. }
  SearchAutodeskRegistry(HKEY_LOCAL_MACHINE_64);
  SearchAutodeskRegistry(HKEY_LOCAL_MACHINE_32);
  SearchAutodeskRegistry(HKEY_CURRENT_USER_64);
  SearchAutodeskRegistry(HKEY_CURRENT_USER_32);

  { Windows uninstall records are the most common source of custom paths. }
  SearchUninstallRegistry(HKEY_LOCAL_MACHINE_64);
  SearchUninstallRegistry(HKEY_LOCAL_MACHINE_32);
  SearchUninstallRegistry(HKEY_CURRENT_USER_64);
  SearchUninstallRegistry(HKEY_CURRENT_USER_32);

  { Optional App Paths registration. }
  SearchAppPaths(HKEY_LOCAL_MACHINE_64);
  SearchAppPaths(HKEY_CURRENT_USER_64);
end;

function ValidateSelectedRevitExe(const Candidate: String): Boolean;
var
  ExePath: String;
  Major, Minor, Revision, Build: Word;
begin
  Result := False;
  ExePath := CandidateToRevitExe(Candidate);

  if (ExePath = '') or (not FileExists(ExePath)) then
  begin
    MsgBox('Не удалось найти Revit.exe. Укажите именно файл Revit.exe.',
      mbError, MB_OK);
    Exit;
  end;

  if not GetVersionComponents(ExePath, Major, Minor, Revision, Build) then
  begin
    MsgBox('Не удалось прочитать версию файла Revit.exe.', mbError, MB_OK);
    Exit;
  end;

  if Major <> 25 then
  begin
    MsgBox('Нужен Revit 2025. Выбран файл версии ' +
      IntToStr(Major) + '.' + IntToStr(Minor) + '.', mbError, MB_OK);
    Exit;
  end;

  DetectedRevitExe := ExePath;
  DetectedRevitVersion := IntToStr(Major) + '.' + IntToStr(Minor) + '.' +
    IntToStr(Revision) + '.' + IntToStr(Build);
  DetectedRevitMinor := Minor;

  if Minor >= 5 then
    SelectedTargetFramework := 'net10.0-windows'
  else
    SelectedTargetFramework := 'net8.0-windows';

  Result := True;
end;

procedure InitializeWizard;
begin
  AutoDetectRevit2025;

  { Normally this page is never shown. It is only a fallback for installations
    that have no usable Autodesk/Windows registry entry. The user selects the
    executable itself, not a guessed installation folder. }
  if DetectedRevitExe = '' then
  begin
    RevitExePage := CreateInputFilePage(
      wpWelcome,
      'Автоматическое обнаружение Revit 2025',
      'Не удалось автоматически определить расположение Revit 2025.',
      'Укажите файл Revit.exe. Это требуется только для нестандартной установки.'
    );
    RevitExePage.Add('Файл Revit.exe:', 'Revit executable (Revit.exe)|Revit.exe|Executable files (*.exe)|*.exe', 'exe');
    RevitExePage.Values[0] := ExpandConstant('{autopf}\Autodesk\Revit 2025\Revit.exe');
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if (RevitExePage <> nil) and (CurPageID = RevitExePage.ID) then
    Result := ValidateSelectedRevitExe(RevitExePage.Values[0]);
end;

function UseNet8: Boolean;
begin
  Result := SelectedTargetFramework = 'net8.0-windows';
end;

function UseNet10: Boolean;
begin
  Result := SelectedTargetFramework = 'net10.0-windows';
end;

function XmlEscape(const Value: String): String;
begin
  Result := Value;
  StringChangeEx(Result, '&', '&amp;', True);
  StringChangeEx(Result, '<', '&lt;', True);
  StringChangeEx(Result, '>', '&gt;', True);
  StringChangeEx(Result, '"', '&quot;', True);
  StringChangeEx(Result, '''', '&apos;', True);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  AddinRoot, ManifestPath, AssemblyPath, Manifest: String;
begin
  if CurStep = ssPostInstall then
  begin
    if SelectedTargetFramework = '' then
      RaiseException('Не определена совместимая сборка для Revit 2025.');

    AddinRoot := ExpandConstant('{userappdata}\Autodesk\Revit\Addins\2025');
    if not ForceDirectories(AddinRoot) then
      RaiseException('Не удалось создать пользовательскую папку надстроек Revit: ' + AddinRoot);

    if SelectedTargetFramework = 'net10.0-windows' then
      AssemblyPath := ExpandConstant('{app}\net10.0-windows\FILIN.BatchExport.dll')
    else
      AssemblyPath := ExpandConstant('{app}\net8.0-windows\FILIN.BatchExport.dll');

    if not FileExists(AssemblyPath) then
      RaiseException('Не найдена DLL выбранной сборки: ' + AssemblyPath);

    ManifestPath := AddinRoot + '\FILIN.BatchExport.addin';
    Manifest :=
      '<?xml version="1.0" encoding="utf-8"?>' + #13#10 +
      '<RevitAddIns>' + #13#10 +
      '  <AddIn Type="Application">' + #13#10 +
      '    <Name>FILIN Batch Export</Name>' + #13#10 +
      '    <Assembly>' + XmlEscape(AssemblyPath) + '</Assembly>' + #13#10 +
      '    <AddInId>9A7F2B51-8D30-4D0A-AF11-25B5F1000001</AddInId>' + #13#10 +
      '    <FullClassName>FILIN.BatchExport.App</FullClassName>' + #13#10 +
      '    <VendorId>FILN</VendorId>' + #13#10 +
      '    <VendorDescription>FILIN</VendorDescription>' + #13#10 +
      '  </AddIn>' + #13#10 +
      '</RevitAddIns>' + #13#10;

    if not SaveStringToFile(ManifestPath, Manifest, False) then
      RaiseException('Не удалось создать манифест Revit: ' + ManifestPath);

    Log('FILIN Batch Export installed for ' + DetectedRevitVersion +
      ' using ' + SelectedTargetFramework + '.');
  end;
end;
