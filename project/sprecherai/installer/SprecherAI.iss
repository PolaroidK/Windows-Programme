#ifndef AppVersion
  #error AppVersion fehlt. Das Build-Skript muss es aus Directory.Build.props übergeben.
#endif
#ifndef AssemblyVersion
  #error AssemblyVersion fehlt. Das Build-Skript muss es aus Directory.Build.props übergeben.
#endif
#ifndef ProjectRoot
  #error ProjectRoot fehlt.
#endif
#ifndef AppSource
  #error AppSource fehlt.
#endif
#ifndef BuildOutputDir
  #error BuildOutputDir fehlt.
#endif

#define ProductName "SprecherAI"
#define Publisher "BerlinAlexK93"

[Setup]
AppId={{D72BC85D-8440-43B2-985A-642CC1A12B8C}
AppName={#ProductName}
AppVersion={#AppVersion}
AppVerName={#ProductName} {#AppVersion}
AppPublisher={#Publisher}
DefaultDirName={autopf}\SprecherAI
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
Uninstallable=yes
UninstallDisplayName={#ProductName}
UninstallDisplayIcon={app}\SprecherAI.ico
SetupIconFile="{#ProjectRoot}\assets\branding\SprecherAI.ico"
LicenseFile="{#ProjectRoot}\docs\INSTALL-LICENSE.txt"
OutputDir={#BuildOutputDir}
OutputBaseFilename=SprecherAI-{#AppVersion}-Setup
VersionInfoVersion={#AssemblyVersion}
VersionInfoProductName={#ProductName}
VersionInfoProductVersion={#AppVersion}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern dark
WizardBackColor=#17171D
WizardBackColorDynamicDark=#25232D
WizardImageBackColor=#17171D
WizardSmallImageBackColor=#17171D
WizardSmallImageFile="{#ProjectRoot}\assets\branding\SprecherAI.png"
SetupLogging=yes

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "Desktopverknüpfung erstellen"; GroupDescription: "Zusätzliche Verknüpfungen:"; Flags: unchecked

[Dirs]
Name: "{commonappdata}\SprecherAI"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\SprecherAI\projects"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\SprecherAI\logs"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\SprecherAI\output"; Permissions: users-modify; Flags: uninsneveruninstall

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#ProjectRoot}\assets\branding\SprecherAI.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ProjectRoot}\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; DestName: "THIRD-PARTY-NOTICES.md"; Flags: ignoreversion

Source: "{#ProjectRoot}\docs\ANLEITUNG.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#ProjectRoot}\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{commonprograms}\SprecherAI"; Filename: "{app}\SprecherAI.App.exe"; WorkingDir: "{app}"; IconFilename: "{app}\SprecherAI.ico"
Name: "{commondesktop}\SprecherAI"; Filename: "{app}\SprecherAI.App.exe"; WorkingDir: "{app}"; IconFilename: "{app}\SprecherAI.ico"; Tasks: desktopicon

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  LegacyModelsPath: string;
begin
  if CurStep = ssInstall then
  begin
    { Dieser Produktwechsel entfernt ausschließlich die alten lokalen Sprachmodelle und Engines. }
    LegacyModelsPath := ExpandConstant('{commonappdata}\SprecherAI\models');
    if DirExists(LegacyModelsPath) then DelTree(LegacyModelsPath, True, True, True);
    DelTree(ExpandConstant('{app}\piper'), True, True, True);
    DelTree(ExpandConstant('{app}\worker'), True, True, True);
    DeleteFile(ExpandConstant('{app}\SprecherAI.Engine.Piper.dll'));
    DeleteFile(ExpandConstant('{app}\SprecherAI.Engine.Parler.dll'));
    DeleteFile(ExpandConstant('{app}\SprecherAI.Engine.Qwen3Tts.dll'));
    DeleteFile(ExpandConstant('{app}\SprecherAI.Engine.Abstractions.dll'));
    DeleteFile(ExpandConstant('{app}\licenses\ONNXRuntime-LICENSE.txt'));
    DeleteFile(ExpandConstant('{app}\licenses\Parler-TTS-LICENSE-Apache-2.0.txt'));
    DeleteFile(ExpandConstant('{app}\licenses\Piper-LICENSE-MIT.txt'));
    DeleteFile(ExpandConstant('{app}\licenses\piper-phonemize-LICENSE.txt'));
    DeleteFile(ExpandConstant('{app}\licenses\Thorsten-Piper-Emotional-MODEL-CARD.txt'));
    DeleteFile(ExpandConstant('{app}\licenses\Thorsten-Piper-MODEL-CARD.txt'));
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataPath: string;
begin
  if CurUninstallStep = usUninstall then
  begin
    UserDataPath := ExpandConstant('{commonappdata}\SprecherAI');
    if DirExists(UserDataPath) and not UninstallSilent and
       (MsgBox('Sollen die erzeugten Dateien und Einstellungen unter C:\ProgramData\SprecherAI ebenfalls gelöscht werden?' + #13#10 + #13#10 + 'Bei „Nein“ bleiben diese Daten erhalten.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(UserDataPath, True, True, True);
  end;
end;
