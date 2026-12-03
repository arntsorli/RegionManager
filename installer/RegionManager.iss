#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

[Setup]
AppId={{A80F3F68-D27E-4B9C-BE48-BD1DF28E052B}
AppName=RegionManager
AppVersion={#MyAppVersion}
AppPublisher=RegionManager
DefaultDirName={localappdata}\Programs\RegionManager
DefaultGroupName=RegionManager
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\RegionManager.Instance
OutputDir=..\artifacts
OutputBaseFilename=RegionManager-Setup-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "autostart"; Description: "Start RegionManager automatically when I sign in"; Flags: checkedonce

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\RegionManager"; Filename: "{app}\RegionManager.App.exe"; WorkingDir: "{app}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RegionManager"; ValueData: """{app}\RegionManager.App.exe"" --background"; Flags: uninsdeletevalue; Tasks: autostart
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "RegionManager"; Flags: deletevalue; Tasks: not autostart

[Run]
Filename: "{app}\RegionManager.App.exe"; Description: "Launch RegionManager"; Flags: nowait postinstall skipifsilent
