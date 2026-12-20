#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{7C1E5B7A-3D52-4E0B-9C57-5A1B2F6D8E41}
AppName=HRT Game
AppVersion={#AppVersion}
AppPublisher=Adam O'Neil
DefaultDirName={autopf}\HRT Game
DefaultGroupName=HRT Game
UninstallDisplayIcon={app}\HrtGame.exe
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=HrtGame-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"

[Icons]
Name: "{group}\HRT Game"; Filename: "{app}\HrtGame.exe"
Name: "{group}\Uninstall HRT Game"; Filename: "{uninstallexe}"
Name: "{autodesktop}\HRT Game"; Filename: "{app}\HrtGame.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\HrtGame.exe"; Description: "Launch HRT Game"; Flags: nowait postinstall skipifsilent
