; Instalator MrPrompt Deck (Inno Setup 6). Budowany skryptem build-installer.ps1, który podaje /DAppVersion=<wersja z csproj>.
; ZASADA: instalator wolno nadpisywać tylko pliki programu w {app}. Ustawienia (%APPDATA%\MrPromptDeck)
; i foldery pulpitów użytkownika NIE należą do instalatora i nigdy nie są przez niego tworzone, zmieniane ani usuwane.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#define AppName "MrPrompt Deck"
#define AppExe "MrPromptDeck.exe"

[Setup]
; stały identyfikator: dzięki niemu nowy instalator AKTUALIZUJE istniejącą instalację, zamiast dodawać drugą
AppId={{6F1D2B8E-3C47-4A59-9E0B-7D5A1C84F2E3}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=MrPrompt
AppPublisherURL=https://github.com/MrPrompt24
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} - Centrum Otwartych Innowacji
DefaultDirName={localappdata}\Programs\MrPromptDeck
UsePreviousAppDir=yes
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
SetupIconFile=..\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\dist
OutputBaseFilename=MrPromptDeck-Setup-{#AppVersion}
WizardStyle=modern
WizardImageFile=art\side-164.bmp,art\side-246.bmp,art\side-328.bmp
WizardSmallImageFile=art\small-55.bmp,art\small-110.bmp
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto

[Languages]
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
polish.TaskAutostart=Uruchamiaj {#AppName} razem z Windows
polish.TaskDesktop=Utwórz skrót na pulpicie Windows
polish.RunApp=Uruchom {#AppName}
polish.CloseFirst=Program {#AppName} jest uruchomiony. Zamknij go (ikona w zasobniku systemowym, potem Zamknij) i kliknij Dalej, aby kontynuować.
polish.DataKept=Program został odinstalowany.%n%nTwoje ustawienia, lista pulpitów i wszystkie pliki z pulpitów zostały ZACHOWANE (folder %APPDATA%\MrPromptDeck oraz foldery pulpitów). Po ponownej instalacji wszystko będzie na swoim miejscu.
english.TaskAutostart=Start {#AppName} with Windows
english.TaskDesktop=Create a shortcut on the Windows desktop
english.RunApp=Launch {#AppName}
english.CloseFirst={#AppName} is running. Close it (tray icon, then Exit) and click Next to continue.
english.DataKept=The program has been uninstalled.%n%nYour settings, desk list and all files on your desks were KEPT (the %APPDATA%\MrPromptDeck folder and your desk folders). After reinstalling, everything will be where you left it.

[Tasks]
Name: "autostart"; Description: "{cm:TaskAutostart}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:TaskDesktop}"; Flags: unchecked

[Files]
Source: "..\dist\payload\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; autostart tylko, gdy użytkownik zaznaczy; przy aktualizacji istniejący wpis (także zaznaczony wcześniej w programie) zostaje
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MrPromptDeck"; ValueData: """{app}\{#AppExe}"""; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:RunApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--quit"; Flags: waituntilterminated skipifdoesntexist runhidden; RunOnceId: "QuitDeck"
Filename: "{app}\{#AppExe}"; Parameters: "--cleanup"; Flags: waituntilterminated skipifdoesntexist runhidden; RunOnceId: "CleanupDeck"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  I: Integer;
begin
  Result := '';
  // poprzednia wersja uruchomiona? prosimy ją grzecznie o zamknięcie (zapisuje swoje ustawienia)
  if FileExists(ExpandConstant('{app}\{#AppExe}')) then
    Exec(ExpandConstant('{app}\{#AppExe}'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 20 do
  begin
    if not CheckForMutexes('MrPromptDeck.Single') then Exit;
    Sleep(250);
  end;
  if CheckForMutexes('MrPromptDeck.Single') then
    Result := CustomMessage('CloseFirst');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usDone) and (not UninstallSilent) then
    MsgBox(CustomMessage('DataKept'), mbInformation, MB_OK);
end;
