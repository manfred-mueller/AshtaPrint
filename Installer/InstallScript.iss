; Setup für AshtaPrint. Wird von publish-release.ps1 aufgerufen:
;   iscc /DMyAppVersion=0.5.0 [/DSignieren] Installer\InstallScript.iss

#define MyAppName "AshtaPrint"
#define MyAppExeName MyAppName + ".exe"
#define MyAppPublisher "Manfred Mueller"
#define MyAppURL "https://github.com/manfred-mueller/AshtaPrint"
#define MyAppProgId MyAppName + ".gcode"
#define MyAppExeSource "..\ausgabe\publish\" + MyAppExeName

; --- Schutz gegen veraltete oder fehlende Ausgaben ---------------------------
#ifndef MyAppVersion
  #error MyAppVersion fehlt. Bitte publish-release.ps1 benutzen.
#endif
#if !FileExists(AddBackslash(SourcePath) + MyAppExeSource)
  #error Das gebaute Programm fehlt. Bitte publish-release.ps1 benutzen.
#endif
#if !FileExists(AddBackslash(SourcePath) + "..\ausgabe\publish\go2rtc\go2rtc.exe")
  #error go2rtc.exe fehlt, ohne sie geht das Livebild nicht.
#endif
; Die vierte Stelle ist die Buildnummer, sie steht nur in den Dateiversionen.
#define MyAppFileVersion GetVersionNumbersString(AddBackslash(SourcePath) + MyAppExeSource)
#if Pos(MyAppVersion + ".", MyAppFileVersion) != 1
  #error Version der Exe passt nicht zu MyAppVersion.
#endif

#ifdef Signieren
  #define Signatur " signonce"
#else
  #define Signatur ""
#endif

[Setup]
; Diese Kennung nie ändern, daran erkennt Windows die installierte Fassung.
AppId={{7E0C1B52-6B0E-4C0B-9A53-2D8F4A61C8A8}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyAppFileVersion}
DefaultDirName={autopf}\{#MyAppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
; Für alle Benutzer nach Program Files, passt zu "Scope: machine" bei WinGet.
PrivilegesRequired=admin
; Ein laufendes AshtaPrint wird vor dem Ersetzen beendet.
CloseApplications=force
RestartApplications=no
; Der Explorer soll neue Zuordnungen sofort zeigen.
ChangesAssociations=yes
LicenseFile=..\LICENSE
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\ausgabe
OutputBaseFilename={#MyAppName}-Setup-{#MyAppVersion}
SetupIconFile=..\App\AshtaPrint.ico
UninstallDisplayIcon={app}\{#MyAppExeName},0
WizardImageFile=wizard_large.bmp
WizardSmallImageFile=wizard_small.bmp
WizardStyle=modern
Compression=lzma
SolidCompression=yes
#ifdef Signieren
; Der Befehl dazu kommt von publish-release.ps1.
SignTool=AshtaPrint
#endif

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
de.GcodeGruppe=G-Code-Dateien:
en.GcodeGruppe=G-code files:
de.GcodeOeffnen=.gcode und .gco per Doppelklick mit {#MyAppName} öffnen
en.GcodeOeffnen=Open .gcode and .gco with {#MyAppName} on double-click
de.GcodeStatt=.gcode und .gco per Doppelklick mit {#MyAppName} öffnen (bisher ein anderes Programm)
en.GcodeStatt=Open .gcode and .gco with {#MyAppName} on double-click (currently another program)
de.GcodeTyp=G-Code-Datei
en.GcodeTyp=G-code file
de.Beschreibung=Prüft G-Code vor dem Druck und arbeitet mit OctoPrint zusammen.
en.Beschreibung=Checks G-code before printing and works with OctoPrint.

[Files]
Source: "{#MyAppExeSource}"; DestDir: "{app}"; Flags: ignoreversion{#Signatur}
; Livebild: fremdes Programm (MIT-Lizenz, Text liegt bei), deshalb unverändert und ohne eigene Signatur.
Source: "..\ausgabe\publish\go2rtc\*"; DestDir: "{app}\go2rtc"; Flags: ignoreversion recursesubdirs

; Erweiterung für Cura, zum Hineinziehen in das Cura-Fenster.
Source: "..\ausgabe\publish\Cura\*"; DestDir: "{app}\Cura"; Flags: ignoreversion

[Registry]
; Damit findet die Cura-Erweiterung das Programm.
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\{#MyAppExeName}"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName}"; Flags: uninsdeletekey
; AshtaPrint steht damit unter „Öffnen mit“ und in den Standard-Apps von Windows. An bestehenden Zuordnungen ändert das nichts,
; die setzt nur [Code], wenn der Haken dafür gesetzt ist.
Root: HKLM; Subkey: "Software\Classes\{#MyAppProgId}"; ValueType: string; ValueName: ""; ValueData: "{cm:GcodeTyp}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\{#MyAppProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKLM; Subkey: "Software\Classes\{#MyAppProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKLM; Subkey: "Software\Classes\.gcode\OpenWithProgids"; ValueType: string; ValueName: "{#MyAppProgId}"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKLM; Subkey: "Software\Classes\.gco\OpenWithProgids"; ValueType: string; ValueName: "{#MyAppProgId}"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKLM; Subkey: "Software\{#MyAppName}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppName}"
Root: HKLM; Subkey: "Software\{#MyAppName}\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "{cm:Beschreibung}"
Root: HKLM; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gcode"; ValueData: "{#MyAppProgId}"
Root: HKLM; Subkey: "Software\{#MyAppName}\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gco"; ValueData: "{#MyAppProgId}"
Root: HKLM; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: "Software\{#MyAppName}\Capabilities"; Flags: uninsdeletevalue

[Tasks]
; Öffnet schon ein anderes Programm diese Dateien, ist der Haken nicht gesetzt.
Name: "gcode"; Description: "{cm:GcodeOeffnen}"; GroupDescription: "{cm:GcodeGruppe}"; Check: not GcodeBelegt
Name: "gcodestatt"; Description: "{cm:GcodeStatt}"; GroupDescription: "{cm:GcodeGruppe}"; Flags: unchecked; Check: GcodeBelegt
; Ohne "Flags: unchecked", sonst fehlt das Symbol bei stiller Installation.
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; \
    Flags: nowait postinstall skipifsilent

; Einstellungen und Schlüssel unter %LOCALAPPDATA%\AshtaPrint bleiben beim
; Deinstallieren bewusst erhalten.

[Code]
const
  Klassen = 'Software\Classes\';
  Merker = 'Software\{#MyAppName}\VorherigeZuordnung';

{ Gehört die Endung einem anderen Programm, das es noch gibt? Reste deinstallierter Programme zählen nicht. }
function Belegt(Endung: String): Boolean;
var
  Kennung, Wahl: String;
begin
  Wahl := 'Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\' + Endung;
  if not RegQueryStringValue(HKCU, Wahl + '\UserChoice', 'ProgId', Kennung) then
    if not RegQueryStringValue(HKCR, Endung, '', Kennung) then
      Kennung := '';
  Result := (Kennung <> '') and (CompareText(Kennung, '{#MyAppProgId}') <> 0) and
    (RegKeyExists(HKCR, Kennung + '\shell\open\command') or RegKeyExists(HKCR, Kennung + '\Application'));
end;

function GcodeBelegt: Boolean;
begin
  Result := Belegt('.gcode') or Belegt('.gco');
end;

procedure Zuordnen(Endung: String);
var
  Alt: String;
begin
  if not RegQueryStringValue(HKLM, Klassen + Endung, '', Alt) then Alt := '';
  if CompareText(Alt, '{#MyAppProgId}') = 0 then exit;
  RegWriteStringValue(HKLM, Merker, Endung, Alt);
  RegWriteStringValue(HKLM, Klassen + Endung, '', '{#MyAppProgId}');
end;

{ Stellt die Zuordnung von vorher wieder her, aber nur, wenn die Endung noch bei AshtaPrint liegt. }
procedure Zuruecknehmen(Endung: String);
var
  Jetzt, Alt: String;
begin
  if RegQueryStringValue(HKLM, Klassen + Endung, '', Jetzt) and (CompareText(Jetzt, '{#MyAppProgId}') = 0) then
  begin
    if RegQueryStringValue(HKLM, Merker, Endung, Alt) and (Alt <> '') and RegKeyExists(HKLM, Klassen + Alt) then
      RegWriteStringValue(HKLM, Klassen + Endung, '', Alt)
    else
      RegDeleteValue(HKLM, Klassen + Endung, '');
  end;
  RegDeleteValue(HKLM, Merker, Endung);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then exit;
  if WizardIsTaskSelected('gcode') or WizardIsTaskSelected('gcodestatt') then
  begin
    Zuordnen('.gcode');
    Zuordnen('.gco');
  end
  else begin
    Zuruecknehmen('.gcode');
    Zuruecknehmen('.gco');
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usUninstall then exit;
  Zuruecknehmen('.gcode');
  Zuruecknehmen('.gco');
  RegDeleteKeyIfEmpty(HKLM, Merker);
end;
