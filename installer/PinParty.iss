; Built by scripts/build.ps1. Installs for the current user only, with no administrator rights.
#ifndef Version
  #error Pass /DVersion=x.y.z
#endif
#ifndef Stage
  #define Stage "..\out\app"
#endif
#ifndef Output
  #define Output "..\out\release"
#endif

[Setup]
AppId={{6F0B8B1C-6B0E-4C55-9C57-2E3B7B0B7A51}
AppName=PinParty
AppVersion={#Version}
AppPublisher=PinParty
AppPublisherURL=https://github.com/Jugaddict/PinParty-Launcher
AppSupportURL=https://github.com/Jugaddict/PinParty-Launcher#troubleshooting
DefaultDirName={autopf}\PinParty
PrivilegesRequired=lowest
MinVersion=10.0.18362
DisableProgramGroupPage=yes
DisableDirPage=yes
WizardStyle=modern
SetupIconFile=..\src\PinParty\PinParty.ico
UninstallDisplayIcon={app}\PinParty.exe
UninstallDisplayName=PinParty
OutputDir={#Output}
OutputBaseFilename=PinPartySetup-{#Version}
; PinParty.exe holds this mutex while open. The uninstaller asks the player to close it.
; Setup waits for it in PrepareToInstall, because an update starts while PinParty is closing.
SetupMutex=PinPartySetup
CloseApplications=no

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"

[InstallDelete]
Type: filesandordirs; Name: "{app}\content"

[Files]
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
; A copy of this installer, so "Previous version" works without a download after the next update.
Source: "{srcexe}"; DestDir: "{localappdata}\PinParty\installers"; DestName: "PinPartySetup-{#Version}.exe"; Flags: external ignoreversion; Check: NotRunningFromCache

[Icons]
Name: "{autoprograms}\PinParty"; Filename: "{app}\PinParty.exe"
Name: "{autodesktop}\PinParty"; Filename: "{app}\PinParty.exe"; Tasks: desktopicon

[Registry]
; pinparty: links from the lobby page open the companion.
Root: HKCU; Subkey: "Software\Classes\pinparty"; ValueType: string; ValueData: "URL:PinParty lobby link"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\pinparty"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\pinparty\shell\open\command"; ValueType: string; ValueData: """{app}\PinParty.exe"" ""%1"""

[Run]
Filename: "{app}\PinParty.exe"; Description: "Open PinParty and check my games"; Flags: nowait postinstall skipifsilent
Filename: "{app}\PinParty.exe"; Flags: nowait; Check: Relaunching

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\PinParty\installers"
Type: files; Name: "{localappdata}\PinParty\update.json"
Type: dirifempty; Name: "{localappdata}\PinParty\backups\nights"
Type: dirifempty; Name: "{localappdata}\PinParty\backups\deluxe"
Type: dirifempty; Name: "{localappdata}\PinParty\backups"
Type: dirifempty; Name: "{localappdata}\PinParty"

[Code]
const CompanionMutex = 'PinPartyCompanion';

function NotRunningFromCache: Boolean;
begin
  Result := CompareText(ExpandConstant('{srcexe}'), ExpandConstant('{localappdata}\PinParty\installers\PinPartySetup-{#Version}.exe')) <> 0;
end;

function Relaunching: Boolean;
var I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/RELAUNCH') = 0 then Result := True;
end;

// The game keeps the bridge file open while it runs, so it cannot be replaced then.
function BridgeInUse: Boolean;
var Name: String; Stream: TFileStream;
begin
  Result := False;
  Name := ExpandConstant('{app}\PinPartyBridge.dll');
  if not FileExists(Name) then Exit;
  try
    Stream := TFileStream.Create(Name, fmOpenReadWrite);
    Stream.Free;
  except
    Result := True;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Waited: Integer;
begin
  Result := '';
  Waited := 0;
  while CheckForMutexes(CompanionMutex) and (Waited < 15000) do
  begin
    Sleep(250);
    Waited := Waited + 250;
  end;
  if CheckForMutexes(CompanionMutex) then
    Result := 'Close PinParty, then run this installer again.'
  else if BridgeInUse then
    Result := 'Close Peggle, then run this installer again.';
end;

function InitializeUninstall: Boolean;
begin
  Result := not CheckForMutexes(CompanionMutex);
  if not Result then
    SuppressibleMsgBox('Close PinParty, then uninstall it again.', mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Code: Integer;
begin
  // Take our maps out of the game folders first, while the program that knows about them still exists.
  if CurUninstallStep = usUninstall then
    if not Exec(ExpandConstant('{app}\PinParty.exe'), '--remove-content', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    begin
      SuppressibleMsgBox('PinParty could not remove its maps. Close Peggle, then uninstall PinParty again.', mbError, MB_OK, IDOK);
      Abort;
    end;
end;
