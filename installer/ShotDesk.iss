; Inno Setup-Skript für den ShotDesk-Installer.
; Build: ISCC.exe installer\ShotDesk.iss /DAppVersion=0.4.0
; Der Quellordner (artifacts\publish\win-x64) wird von build.ps1 erzeugt und enthält
; die selbstständige Single-File-Anwendung (keine .NET-Installation erforderlich).

#ifndef AppVersion
  #define AppVersion "0.4.0"
#endif

#define AppName "ShotDesk"
#define AppExeName "ShotDesk.exe"
#define AppPublisher "ShotDesk"

[Setup]
AppId={{CCF55400-009D-4C7E-86C9-885DC5F6A107}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription={#AppName} – Screenshot-Editor für Windows
VersionInfoCompany={#AppPublisher}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
OutputDir=..\artifacts\installer
OutputBaseFilename=ShotDesk-Setup-{#AppVersion}
SetupIconFile=..\src\ShotDesk.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName} {#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
LicenseFile=..\LICENSE

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Der gesamte Publish-Ordner wird installiert. Aktuell enthält er nur ShotDesk.exe;
; weitere Dateien (z. B. Drittanbieterhinweise) würden automatisch mit aufgenommen.
Source: "..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
