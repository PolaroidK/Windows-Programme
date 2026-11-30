#define AppName "MD ReadEdit"
#ifndef AppVersion
  #error AppVersion muss durch project/md-readedit/tools/build.py übergeben werden
#endif
#define AppExeName "MDReadEdit.exe"

[Setup]
AppId={{92336C9A-E40E-4E81-AB47-5A20AA845EB8}
AppName={#AppName}
AppVersion={#AppVersion}
DefaultDirName=C:\Program Files\MD ReadEdit
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\..\..\build\md-readedit\installer
OutputBaseFilename=MDReadEdit-{#AppVersion}-Setup
SetupIconFile=..\MDReadEdit\Assets\md-readedit.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "Desktop-Verknüpfung erstellen"; GroupDescription: "Zusätzliche Symbole:"; Flags: unchecked

[Files]
Source: "..\..\..\build\md-readedit\publish\*"; DestDir: "{app}"; Excludes: "*.WebView2\*"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "prerequisites\MicrosoftEdgeWebView2Setup.exe"; Flags: dontcopy

[Icons]
Name: "{autoprograms}\MD ReadEdit"; Filename: "{app}\{#AppExeName}"; IconFilename: "{app}\{#AppExeName}"
Name: "{autodesktop}\MD ReadEdit"; Filename: "{app}\{#AppExeName}"; IconFilename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKLM; Subkey: "Software\Classes\MDReadEdit.Markdown"; ValueType: string; ValueName: ""; ValueData: "Markdown-Datei"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\MDReadEdit.Markdown\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExeName},0"
Root: HKLM; Subkey: "Software\Classes\MDReadEdit.Markdown\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKLM; Subkey: "Software\Classes\MDReadEdit.Json"; ValueType: string; ValueName: ""; ValueData: "JSON-Datei"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\MDReadEdit.Json\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExeName},0"
Root: HKLM; Subkey: "Software\Classes\MDReadEdit.Json\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""
Root: HKLM; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".md"; ValueData: ""; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".markdown"; ValueData: ""
Root: HKLM; Subkey: "Software\Classes\Applications\{#AppExeName}\SupportedTypes"; ValueType: string; ValueName: ".json"; ValueData: ""
Root: HKLM; Subkey: "Software\Classes\.md\OpenWithProgids"; ValueType: string; ValueName: "MDReadEdit.Markdown"; ValueData: ""; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Classes\.markdown\OpenWithProgids"; ValueType: string; ValueName: "MDReadEdit.Markdown"; ValueData: ""; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Classes\.json\OpenWithProgids"; ValueType: string; ValueName: "MDReadEdit.Json"; ValueData: ""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExeName}"; Description: "MD ReadEdit starten"; Flags: postinstall nowait skipifsilent

[Code]
function HasRuntimeVersion(const Version: string): Boolean;
begin
  Result := (Version <> '') and (Version <> '0.0.0.0');
end;

function IsWebView2RuntimeInstalled: Boolean;
var
  Version: string;
begin
  Result := False;

  if RegQueryStringValue(HKLM64,
    'SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'pv', Version) and HasRuntimeVersion(Version) then
  begin
    Result := True;
    Exit;
  end;

  if RegQueryStringValue(HKCU,
    'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}',
    'pv', Version) and HasRuntimeVersion(Version) then
    Result := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  if IsWebView2RuntimeInstalled then Exit;
  ExtractTemporaryFile('MicrosoftEdgeWebView2Setup.exe');
  if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebView2Setup.exe'), '/silent /install', '', SW_HIDE,
    ewWaitUntilTerminated, ExitCode) then
    Result := 'Die WebView2 Runtime konnte nicht eingerichtet werden. Bitte Internetverbindung und Administratorrechte prüfen.'
  else if not IsWebView2RuntimeInstalled then
    Result := 'WebView2 ist nach der Installation nicht verfügbar (Code ' + IntToStr(ExitCode) + '). Bitte die Runtime installieren und das Setup wiederholen.';
end;
