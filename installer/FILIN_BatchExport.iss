#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif

#define MyAppName "FILIN Batch Export"
#define PayloadRoot "..\dist\FILIN_BatchExport-" + MyAppVersion + "\payload"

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
OutputDir=..\dist\FILIN_BatchExport-{#MyAppVersion}
OutputBaseFilename=FILIN_BatchExport-Setup-{#MyAppVersion}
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
  RevitDirPage: TInputDirWizardPage;
  SelectedTargetFramework: String;

procedure InitializeWizard;
begin
  RevitDirPage := CreateInputDirPage(
    wpWelcome,
    'Папка Revit 2025',
    'Укажите расположение Autodesk Revit 2025',
    'Установщик определит версию Revit и выберет совместимую сборку .NET 8 или .NET 10.',
    False,
    ''
  );
  RevitDirPage.Add('Папка, в которой находится Revit.exe:');
  RevitDirPage.Values[0] := ExpandConstant('{autopf}\Autodesk\Revit 2025');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  RevitExe: String;
  Major, Minor, Revision, Build: Word;
begin
  Result := True;

  if CurPageID = RevitDirPage.ID then
  begin
    RevitExe := AddBackslash(Trim(RevitDirPage.Values[0])) + 'Revit.exe';

    if not FileExists(RevitExe) then
    begin
      MsgBox('В выбранной папке не найден Revit.exe.' + #13#10 + RevitExe,
        mbError, MB_OK);
      Result := False;
      exit;
    end;

    if not GetVersionComponents(RevitExe, Major, Minor, Revision, Build) then
    begin
      MsgBox('Не удалось определить версию Revit.exe.', mbError, MB_OK);
      Result := False;
      exit;
    end;

    if Major <> 25 then
    begin
      MsgBox('Этот установщик предназначен для Revit 2025. Обнаружена версия ' +
        IntToStr(Major) + '.' + IntToStr(Minor) + '.', mbError, MB_OK);
      Result := False;
      exit;
    end;

    if Minor >= 5 then
      SelectedTargetFramework := 'net10.0-windows'
    else
      SelectedTargetFramework := 'net8.0-windows';
  end;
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
    AddinRoot := ExpandConstant('{userappdata}\Autodesk\Revit\Addins\2025');
    ForceDirectories(AddinRoot);

    if SelectedTargetFramework = 'net10.0-windows' then
      AssemblyPath := ExpandConstant('{app}\net10.0-windows\FILIN.BatchExport.dll')
    else
      AssemblyPath := ExpandConstant('{app}\net8.0-windows\FILIN.BatchExport.dll');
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
  end;
end;
