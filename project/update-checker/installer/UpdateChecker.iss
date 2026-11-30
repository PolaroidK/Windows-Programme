#define AppVersion "1.0"
#ifndef PublishDir
 #define PublishDir "..\..\build\installer-input"
#endif
[Setup]
AppId={code:GetAppId}
AppName=UpdateChecker
AppVersion={#AppVersion}
AppPublisher=BerlinAlexK93
AppPublisherURL=https://github.com/PolaroidK
AppSupportURL=https://github.com/PolaroidK/Windows-UpdateChecker/issues
DefaultDirName={localappdata}\Programs\UpdateChecker
DefaultGroupName=UpdateChecker
UsePreviousLanguage=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
WizardStyle=modern dark polar includetitlebar
SetupIconFile=..\UpdateChecker\Assets\updatechecker-mark.ico
UninstallDisplayIcon={app}\UpdateChecker.exe
UninstallDisplayName=UpdateChecker
OutputBaseFilename=UpdateChecker-Setup-{#AppVersion}
OutputDir=..\..\build\installer-output
VersionInfoVersion=1.0.0.0
VersionInfoProductName=UpdateChecker
VersionInfoDescription=UpdateChecker Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=UpdateChecker.exe
RestartApplications=no
[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
[LangOptions]
DialogFontName=Bahnschrift
DialogFontSize=10
WelcomeFontName=Bahnschrift
[Files]
Source: "{#PublishDir}\UpdateChecker.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\licenses\dotnet-LICENSE.txt"; DestDir: "{app}\Lizenzen"; Flags: ignoreversion
Source: "..\licenses\dotnet-ThirdPartyNotices.txt"; DestDir: "{app}\Lizenzen"; Flags: ignoreversion
Source: "..\licenses\windowsdesktop-LICENSE.txt"; DestDir: "{app}\Lizenzen"; Flags: ignoreversion
[Icons]
Name: "{autoprograms}\UpdateChecker"; Filename: "{app}\UpdateChecker.exe"; Check: NotTest
[Run]
Filename: "{app}\UpdateChecker.exe"; Description: "UpdateChecker starten"; Flags: nowait postinstall skipifsilent
[Code]
function GetAppId(Param: String): String;
var
  Id: String;
  I: Integer;
begin
  Result := '{BD84E0AC-1BBC-4DCF-A110-E3C7EC0C95CE}';
  if ExpandConstant('{param:UCTEST|0}') = '1' then
  begin
    Id := ExpandConstant('{param:UCTESTID|}');
    if Length(Id) <> 32 then
      RaiseException('Testinstallation benötigt eine eindeutige Testkennung.');
    for I := 1 to Length(Id) do
      if Pos(Id[I], '0123456789abcdef') = 0 then
        RaiseException('Ungültige Testkennung.');
    Result := 'UpdateChecker-Test-' + Id;
  end;
end;

function NotTest: Boolean;
begin
  Result := ExpandConstant('{param:UCTEST|0}') <> '1';
end;
