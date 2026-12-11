; Inno Setup Script for ZainAlSham (Windows Desktop WPF Application)
; Place this file in the root folder of your original Windows ZainAlShamGym repository
; (next to ZainAlShamGym.sln), run `dotnet publish` into `publish_output`, then compile with ISCC.exe.

#define MyAppName "ZainAlSham"
#define MyAppVersion "1.1.0"
#define MyAppPublisher "ZainAlSham Gym"
#define MyAppExeName "ZainAlShamGym.exe"

[Setup]
AppId={{8F4E9C2A-3B7D-4E1A-9C5B-7D2A6E4F1B8C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Uncomment the line below when publishing for win-x64 (leave commented for win-x86):
; ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=installer_output
OutputBaseFilename=ZainAlSham_Setup
SetupIconFile=ZainAlShamGym\Resources\app.ico
UninstallDisplayIcon={app}\app.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Grant non-admin users modify/write access to the install folder so SQLite (.db / -wal / -shm)
; and local backups work without requiring "Run as Administrator".
Name: "{app}"; Permissions: users-modify

[Files]
; Bundle all self-contained .NET runtime DLLs, native SDK DLLs, and app files from publish_output
Source: "publish_output\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Include the application icon for Start Menu, Desktop, and Uninstall shortcuts
Source: "ZainAlShamGym\Resources\app.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\app.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
