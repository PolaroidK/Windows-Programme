#define AppVersion "1.1"
#ifndef AppIdentifier
  #define AppIdentifier "AblageLotse.F5215B9F-D5DD-4B16-9238-070ADDC3AB95"
#endif
#ifndef OutputFolder
  #define OutputFolder "..\..\..\build\ablage-lotse\setup"
#endif
#ifndef InstallPrivilege
  #define InstallPrivilege "admin"
#endif
[Setup]
AppId={#AppIdentifier}
AppName=AblageLotse
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
VersionInfoProductVersion={#AppVersion}
VersionInfoTextVersion={#AppVersion}
VersionInfoProductTextVersion={#AppVersion}
AppPublisher=Alex
DefaultDirName={autopf}\AblageLotse
DisableDirPage=no
DefaultGroupName=AblageLotse
PrivilegesRequired={#InstallPrivilege}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutputFolder}
OutputBaseFilename=AblageLotse-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\AblageLotse.App\Assets\app.ico
DisableProgramGroupPage=yes
CloseApplications=yes
UninstallDisplayIcon={app}\AblageLotse.App.exe
[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
[Tasks]
Name: "desktopicon"; Description: "Desktop-Verknüpfung erstellen"; Flags: unchecked
[Files]
Source: "..\..\..\build\ablage-lotse\installer-payload\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\AblageLotse"; Filename: "{app}\AblageLotse.App.exe"
Name: "{autodesktop}\AblageLotse"; Filename: "{app}\AblageLotse.App.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\AblageLotse.App.exe"; Description: "AblageLotse starten"; Flags: nowait postinstall skipifsilent
; Archivdateien und Benutzerprofile sind bewusst kein Bestandteil der Deinstallation.
