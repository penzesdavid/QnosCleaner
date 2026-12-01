#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{B7F4E2D1-8A3C-4E91-9C2F-1A4D6E8B3F02}
AppName=QnosCleaner
AppVersion={#AppVersion}
AppPublisher=QnosCleaner
DefaultDirName={autopf}\QnosCleaner
DefaultGroupName=QnosCleaner
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
SetupIconFile=QnosCleaner\logo.ico
UninstallDisplayIcon={app}\QnosCleaner.exe
OutputDir=installer
OutputBaseFilename=QnosCleanerSetup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "hungarian"; MessagesFile: "compiler:Languages\Hungarian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "publish_build\QnosCleaner.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\QnosCleaner"; Filename: "{app}\QnosCleaner.exe"
Name: "{group}\{cm:UninstallProgram,QnosCleaner}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\QnosCleaner"; Filename: "{app}\QnosCleaner.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\QnosCleaner.exe"; Description: "{cm:LaunchProgram,QnosCleaner}"; Flags: nowait postinstall skipifsilent
