; GhostyVdom — установщик (Inno Setup 6)
; Собирать: ISCC.exe installer\GhostyVdom.iss  (после dotnet publish -> publish\)

#define MyAppName "GhostyVdomProject"
#define MyAppVersion "1.2.0"
#define MyAppPublisher "GhostyVdomProject"
#define MyAppExeName "GhostyVdom.exe"

[Setup]
AppId={{A7C4D91E-6B28-4F03-9D52-1E8A6C3B740F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=GhostyVdom-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=..\src\Source2Boost.App\icon.ico

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce

[Files]
; всё из self-contained публикации
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
; PresentMon рядом с exe (для экрана «Мониторинг»)
Source: "..\tools\PresentMon-2.5.1-x64.exe"; DestDir: "{app}"; DestName: "PresentMon.exe"; Flags: ignoreversion
; Эталонная демка для авто-замера (если записана и лежит в assets\). Приложение само
; скопирует её в ...\csgo\replays\ при первом авто-замере — пользователю консоль не нужна.
#if FileExists("..\assets\s2b_bench.dem")
Source: "..\assets\s2b_bench.dem"; DestDir: "{app}"; Flags: ignoreversion
#endif

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; IconIndex: 0
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; IconIndex: 0; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent shellexec runasoriginaluser
