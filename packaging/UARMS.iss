#ifndef AppVersion
  #define AppVersion "0.3.0"
#endif
#ifndef PublishDir
  #error PublishDir is required
#endif

[Setup]
AppId={{A5EBC4A0-40F2-4D39-BBCE-E3BADD225FB3}
AppName=University Academic Records (UARMS)
AppVersion={#AppVersion}
AppPublisher=University Academic Records
DefaultDirName={localappdata}\Programs\UARMS
DefaultGroupName=UARMS
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\UARMS.Desktop.exe
OutputBaseFilename=UARMS-Desktop-Setup-{#AppVersion}-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\University Academic Records"; Filename: "{app}\UARMS.Desktop.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\University Academic Records"; Filename: "{app}\UARMS.Desktop.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\UARMS.Desktop.exe"; Description: "Launch UARMS"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent
