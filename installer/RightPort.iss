; RightPort Windows x64 Installer Script (Inno Setup 6)
; Build with: ISCC.exe /DMyAppVersion=1.0.0 installer\RightPort.iss

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

[Setup]
AppId={{8E9B3F4C-7A1E-4D25-9B61-2C4A8F1D9E77}
AppName=RightPort
AppVersion={#MyAppVersion}
AppPublisher=bynishanth
AppPublisherURL=https://github.com/bynishanth/RightPort
AppSupportURL=https://github.com/bynishanth/RightPort/issues
DefaultDirName={localappdata}\Programs\RightPort
DefaultGroupName=RightPort
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=RightPort-Setup-v{#MyAppVersion}-win-x64
SetupIconFile=..\assets\rightport.ico
UninstallDisplayIcon={app}\RightPort.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "autostart"; Description: "Start RightPort quietly in the system tray at Windows sign-in"; GroupDescription: "Startup:"

[Files]
Source: "..\dist\RightPort-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\RightPort"; Filename: "{app}\RightPort.exe"
Name: "{autodesktop}\RightPort"; Filename: "{app}\RightPort.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RightPort"; ValueData: """{app}\RightPort.exe"" --tray"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\RightPort.exe"; Description: "Launch RightPort"; Flags: nowait postinstall skipifsilent
