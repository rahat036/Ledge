; Builds LedgeSetup.exe with Inno Setup 7:
;   dotnet publish src/Ledge -c Release --self-contained true -o publish
;   ISCC /DAppVersion=0.10.1 installer\Ledge.iss

#ifndef AppVersion
  #define AppVersion "0.10.1"
#endif
#ifndef Source
  #define Source "..\publish"
#endif

[Setup]
; Never change the id: Windows uses it to recognise an update.
AppId={{8C1E2B0D-5B7E-4C39-9F0A-6D2C7B41E5A3}
AppName=Ledge
AppVersion={#AppVersion}
AppPublisher=Rezwanur Rahman
AppCopyright=Copyright (c) 2026 Rezwanur Rahman
VersionInfoProductName=Ledge
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Ledge Setup
DefaultDirName={autopf}\Ledge
DefaultGroupName=Ledge
DisableProgramGroupPage=yes
DisableDirPage=no
LicenseFile=..\LICENSE
InfoBeforeFile=before.txt
WizardSmallImageFile=small.png
WizardSmallImageFileDynamicDark=small.png
WizardImageFile=side.png
WizardImageFileDynamicDark=side.png
SetupIconFile=..\src\Ledge\Assets\ledge.ico
UninstallDisplayIcon={app}\Ledge.exe
UninstallDisplayName=Ledge
; Into Program Files, which needs an administrator.
PrivilegesRequired=admin
; Settings and the start entry belong to the user who runs setup; both are handled below.
UsedUserAreasWarning=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
WizardStyle=modern dynamic
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
OutputDir=..\output
OutputBaseFilename=LedgeSetup
; For a signed release the workflow compiles twice. The first time stops with the uninstaller in this folder; the
; second time, when it has been signed, it goes into the setup.
#ifdef SignedUninstaller
SignedUninstaller=yes
SignedUninstallerDir=..\uninstaller
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.StartWithWindows=Start Ledge when I sign in
de.StartWithWindows=Ledge beim Anmelden starten
en.Startup=Startup:
de.Startup=Autostart:
en.DeleteData=Also delete your Ledge settings, to-dos and clipboard history?
de.DeleteData=Auch Ihre Ledge-Einstellungen, Aufgaben und den Zwischenablageverlauf löschen?

[Tasks]
Name: "startup"; Description: "{cm:StartWithWindows}"; GroupDescription: "{cm:Startup}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Files that an earlier version had and this one does not.
Type: files; Name: "{app}\*.dll"
Type: files; Name: "{app}\*.json"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"

[Icons]
Name: "{autoprograms}\Ledge"; Filename: "{app}\Ledge.exe"
Name: "{autodesktop}\Ledge"; Filename: "{app}\Ledge.exe"; Tasks: desktopicon

[Registry]
; Written by Ledge itself (see Run), removed here.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Ledge"; Flags: uninsdeletevalue

[Run]
; As the user who started setup, not as the administrator.
Filename: "{app}\Ledge.exe"; Parameters: "--autostart"; Tasks: startup; Flags: runasoriginaluser runhidden
Filename: "{app}\Ledge.exe"; Description: "{cm:LaunchProgram,Ledge}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
// Ledge ends itself and brings the Windows taskbar back. Its files are free a moment later.
procedure StopLedge(Exe: String);
var
  Code: Integer;
begin
  if FileExists(Exe) then
  begin
    Exec(Exe, '--restore', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1000);
  end;
end;

// Up to 0.9.2 Ledge was installed for one user, into AppData. That copy goes; its settings stay.
procedure RemoveOldCopy;
var
  Folder: String;
  Code, I: Integer;
begin
  Folder := ExpandConstant('{localappdata}\Programs\Ledge');
  if not FileExists(Folder + '\unins000.exe') then
    exit;
  StopLedge(Folder + '\Ledge.exe');
  Exec(Folder + '\unins000.exe', '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code);
  // It goes on in a copy of itself after it has returned.
  for I := 1 to 60 do
    if FileExists(Folder + '\unins000.exe') then
      Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopLedge(ExpandConstant('{app}\Ledge.exe'));
  RemoveOldCopy;
  Result := '';
end;

// A copy that was unpacked from a zip may still run from another folder. The new one can ask it to end.
procedure CurStepChanged(Step: TSetupStep);
begin
  if Step = ssPostInstall then
    StopLedge(ExpandConstant('{app}\Ledge.exe'));
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then
    StopLedge(ExpandConstant('{app}\Ledge.exe'));
  // The models are large and can be downloaded again, so they never stay behind.
  if Step = usPostUninstall then
    DelTree(ExpandConstant('{localappdata}\Ledge\ai'), True, True, True);
  if (Step = usPostUninstall) and DirExists(ExpandConstant('{localappdata}\Ledge')) then
    if SuppressibleMsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(ExpandConstant('{localappdata}\Ledge'), True, True, True);
end;
