; Compilato da GitHub Actions: iscc /DAppVersion=1.2.3 installer\PCOptimizer.iss
#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif

[Setup]
; Non cambiare AppId: serve a riconoscere e aggiornare le versioni già installate.
AppId={{6D0B7C1E-52A4-4E0B-9C37-1F3A8E5D2B90}
AppName=PC Optimizer
AppVersion={#AppVersion}
AppPublisher=MarcelloCroci
AppPublisherURL=https://github.com/MarcelloCroci/PCOptimizer
AppUpdatesURL=https://github.com/MarcelloCroci/PCOptimizer/releases
; Program Files: l'app può avviarsi come amministratore, quindi non deve stare in una cartella modificabile da chiunque.
DefaultDirName={autopf}\PC Optimizer
PrivilegesRequired=admin
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir=..\dist
OutputBaseFilename=PCOptimizer-Setup-{#AppVersion}
SetupIconFile=..\src\PCOptimizer.App\app.ico
UninstallDisplayIcon={app}\PCOptimizer.exe
WizardStyle=modern

[Languages]
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\dist\PCOptimizer.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\PC Optimizer"; Filename: "{app}\PCOptimizer.exe"
Name: "{autodesktop}\PC Optimizer"; Filename: "{app}\PCOptimizer.exe"; Tasks: desktopicon

[Run]
; Senza privilegi elevati: li chiede l'app quando servono.
Filename: "{app}\PCOptimizer.exe"; Description: "{cm:LaunchProgram,PC Optimizer}"; Flags: postinstall nowait skipifsilent runasoriginaluser
