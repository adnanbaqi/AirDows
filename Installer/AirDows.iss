; SPDX-License-Identifier: GPL-2.0-only
; Modified by the AirDows project on 2026-12-25 for the Windows release.
[Setup]
AppId={{3944DA8B-80C8-49E2-9ECC-F3FA82FFEC31}
AppName=AirDows
AppVersion=1.2.0
AppPublisher=AirDows
DefaultDirName={autopf}\AirDows
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
WizardStyle=modern
SetupIconFile=..\.work\AirDows.ico
UninstallDisplayIcon={app}\AirDows.exe
OutputDir=..\.work
OutputBaseFilename=AirDows-Setup-x64
Compression=lzma2/normal
SolidCompression=yes
RestartApplications=no
InfoBeforeFile=Setup.txt
SetupMutex=AirDowsSetup
AppMutex=Local\AirDows.Running
[Files]
Source: "..\.work\AirDows\AirDows.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\.work\AirDows\README.md"; DestDir: "{app}"
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"
Source: "..\.work\ReleaseStage\tools\driver\*"; DestDir: "{tmp}\components\driver"; Flags: deleteafterinstall
Source: "..\.work\ReleaseStage\runtime\*"; DestDir: "{app}\runtime"; Excludes: "network.ps1"; Flags: recursesubdirs ignoreversion
Source: "..\.work\ReleaseStage\runtime\network.ps1"; DestDir: "{app}\runtime"; Flags: ignoreversion; AfterInstall: ConfigureNetwork

[Icons]
Name: "{autoprograms}\AirDows\AirDows"; Filename: "{app}\AirDows.exe"
Name: "{autoprograms}\AirDows\Restore Windows Wi-Fi"; Filename: "{app}\runtime\restore.cmd"; IconFilename: "{sys}\netshell.dll"; Check: HasNativeRadio
[Run]
Filename: "{app}\AirDows.exe"; Description: "Open AirDows"; Flags: postinstall nowait skipifsilent runasoriginaluser
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "AirDows"; Flags: dontcreatekey uninsdeletevalue; ValueType: none
[UninstallDelete]
Type: files; Name: "{app}\runtime\network.log"
Type: files; Name: "{app}\runtime\network-error.txt"
Type: files; Name: "{app}\runtime\driver\airdows-signing.cer"
Type: files; Name: "{app}\runtime\tap.created"
Type: files; Name: "{app}\runtime\radio\firmware\*.bin"
Type: files; Name: "{app}\runtime\radio\firmware\*.ucode"
Type: files; Name: "{app}\runtime\radio\firmware\*.pnvm"

[Code]
const
  UninstallKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{3944DA8B-80C8-49E2-9ECC-F3FA82FFEC31}_is1';

function HasNativeRadio(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\runtime\network.owner'));
end;

function InitializeSetup(): Boolean;
begin
  { Check the product ID as well as the service. Previous builds used a different
    service name, and installations for browser sharing have no service. }
  Result := not (RegKeyExists(HKLM64, UninstallKey) or RegKeyExists(HKLM32, UninstallKey) or
    RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\AirDowsService') or
    FileExists(ExpandConstant('{autopf}\AirDows\AirDows.exe')));
  if not Result then
    MsgBox('This version requires a fresh install. Quit AirDows from the tray and uninstall the existing version in Windows Settings, then run Setup again.', mbError, MB_OK);
end;

function Network(Action: String): Boolean;
var
  Code: Integer;
  Args, ErrorText: String;
  ErrorData: TArrayOfString;
begin
  Args := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' +
    ExpandConstant('{app}\runtime\network.ps1') + '" -Action ' + Action;
  if Action = 'Install' then Args := Args + ' -Tools "' + ExpandConstant('{tmp}\components') + '"';
  Result := Exec(ExpandConstant('{sysnative}\WindowsPowerShell\v1.0\powershell.exe'),
    Args, ExpandConstant('{app}\runtime'), SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
  if not Result then begin
    ErrorText := 'Windows could not complete AirDows network setup.';
    if LoadStringsFromFile(ExpandConstant('{app}\runtime\network-error.txt'), ErrorData) then
      if GetArrayLength(ErrorData) > 0 then ErrorText := ErrorData[0];
    MsgBox(ErrorText + #13#10 + 'If Wi-Fi is unavailable, run Restore Windows Wi-Fi from Start.', mbError, MB_OK);
  end;
end;

procedure ConfigureNetwork;
begin
  WizardForm.StatusLabel.Caption := 'Checking your Wi-Fi adapter and configuring the AirDows service...';
  if not Network('Install') then RaiseException('AirDows setup could not finish.');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then begin
    if not Network('Remove') then
      RaiseException('Unable to remove the network components. Run Restore Windows Wi-Fi and retry.');
  end;
end;
