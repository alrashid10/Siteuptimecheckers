#define MyAppName "SiteUpTimeChecker"
#define MyAppVersion "1.0.0"
#define MyAppExeName "SiteUpTimeChecker.exe"

[Setup]
AppId={{5372545A-60F0-4C7C-93FD-F8C99FE3D302}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Gulf State Software
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=Output
OutputBaseFilename=SiteUpTimeChecker-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest

[Tasks]
Name: "autostart"; Description: "Start SiteUpTimeChecker automatically when I sign in to Windows"; GroupDescription: "Startup options:"; Flags: unchecked

[Files]
Source: "..\SiteUpTimeChecker\bin\Release\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SiteUpTimeChecker"; ValueData: """{app}\{#MyAppExeName}"""; Tasks: autostart; Flags: uninsdeletevalue
