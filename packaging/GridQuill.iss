#define MyAppName "GridQuill"

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

#ifndef SourceDir
  #define SourceDir "..\\artifacts\\publish\\win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\\artifacts\\dist"
#endif

[Setup]
AppId={{6392A9A4-6D8D-4A53-A9FC-7B3AB8AB3D8F}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppPublisher=rwrife
DefaultDirName={localappdata}\Programs\GridQuill
DefaultGroupName=GridQuill
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=GridQuill-Setup-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile=..\src\GridQuill.App\Assets\GridQuill.ico
UninstallDisplayIcon={app}\GridQuill.exe

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\GridQuill"; Filename: "{app}\GridQuill.exe"
Name: "{autodesktop}\GridQuill"; Filename: "{app}\GridQuill.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\GridQuill.exe"; Description: "Launch GridQuill"; Flags: nowait postinstall skipifsilent
