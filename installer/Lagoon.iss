; Lagoon for Windows — installer (Inno Setup 6).
;
;   dotnet publish Lagoon.csproj -c Release -r win-x64 --self-contained true -o publish/Lagoon
;   iscc /DAppVer=3.0.0 installer\Lagoon.iss          -> dist\Lagoon-3.0.0-setup.exe
;
; Per-user install (no admin rights), Start-menu entry, optional desktop icon and autostart,
; a proper entry in Windows "Installed apps", and an uninstaller that also removes the Claude Code
; hooks and autostart, and offers to delete settings, notes and chat logins.

#ifndef AppVer
  #define AppVer "3.1.0"
#endif

[Setup]
AppId={{6D2A9B57-3C41-4E8E-9F0B-5A7C1E2D8B90}
AppName=Lagoon
AppVersion={#AppVer}
AppVerName=Lagoon {#AppVer}
AppPublisher=morstq
VersionInfoVersion={#AppVer}
DefaultDirName={localappdata}\Programs\Lagoon
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Lagoon-{#AppVer}-setup
SetupIconFile=..\Assets\icon.ico
UninstallDisplayIcon={app}\Lagoon.exe
UninstallDisplayName=Lagoon
WizardStyle=modern
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard-small.bmp
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no
ShowLanguageDialog=auto
LicenseFile=..\LICENSE

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[CustomMessages]
en.AutoStart=Start Lagoon with Windows
ru.AutoStart=Запускать Lagoon вместе с Windows
uk.AutoStart=Запускати Lagoon разом із Windows
es.AutoStart=Iniciar Lagoon con Windows
de.AutoStart=Lagoon mit Windows starten
pt.AutoStart=Iniciar o Lagoon com o Windows
en.DeleteData=Also delete your settings, notes and chat logins?
ru.DeleteData=Удалить также настройки, заметки и вход в чаты?
uk.DeleteData=Видалити також налаштування, нотатки та вхід у чати?
es.DeleteData=¿Eliminar también los ajustes, las notas y las sesiones de chat?
de.DeleteData=Auch Einstellungen, Notizen und Chat-Anmeldungen löschen?
pt.DeleteData=Excluir também configurações, notas e logins dos chats?
en.Extras=Extras:
ru.Extras=Дополнительно:
uk.Extras=Додатково:
es.Extras=Extras:
de.Extras=Extras:
pt.Extras=Extras:

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:Extras}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:Extras}"; Flags: unchecked

[Files]
Source: "..\publish\Lagoon\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Lagoon"; Filename: "{app}\Lagoon.exe"
Name: "{autodesktop}\Lagoon"; Filename: "{app}\Lagoon.exe"; Tasks: desktopicon

[Registry]
; same value the app's own "Start with Windows" switch uses, so both stay in sync
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Lagoon"; \
  ValueData: """{app}\Lagoon.exe"""; Tasks: autostart; Flags: uninsdeletevalue

[InstallDelete]
; shortcuts from before the rename, and the retired games app of 2.x
Type: files; Name: "{autoprograms}\Lagoon.lnk"
Type: files; Name: "{autoprograms}\Lagoon *.lnk"
Type: files; Name: "{app}\Lagoon????????.exe"
Type: files; Name: "{autodesktop}\Lagoon.lnk"

[Run]
Filename: "{app}\Lagoon.exe"; Description: "{cm:LaunchProgram,Lagoon}"; Flags: nowait postinstall skipifsilent
; auto-update (setup.exe /SILENT /RELAUNCH=1): start the new version straight away
Filename: "{app}\Lagoon.exe"; Flags: nowait; Check: ShouldRelaunch

[UninstallRun]
; the app removes its Claude Code hooks and autostart entry itself
Filename: "{app}\Lagoon.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "Cleanup"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
function ShouldRelaunch(): Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

{ Close a running island gently (it saves cookies and settings), then make sure it is gone. }
procedure CloseIsland();
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Lagoon.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1500);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Lagoon.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseIsland();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseIsland();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{userappdata}\Lagoon'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\Lagoon'), True, True, True);
    end;
end;
