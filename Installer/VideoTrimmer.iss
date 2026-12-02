#define AppName "Video Trimmer"
#ifndef PublishDir
  #define PublishDir "..\artifacts\win-x64"
#endif

[Setup]
AppId={{11D1AD16-6EDC-46E4-9004-5B84B13177D0}
AppName={#AppName}
AppVersion=1.2.0
DefaultDirName={localappdata}\Programs\VideoTrimmer
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts
OutputBaseFilename=VideoTrimmer-Setup-x64
Compression=lzma2
SolidCompression=yes
SetupIconFile=..\Resources\VideoTrimmer.ico
UninstallDisplayIcon={app}\VideoTrimmer.exe
WizardStyle=modern

[Languages]
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\VideoTrimmer.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\VideoTrimmer.exe"
