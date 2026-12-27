; 涟音 BiliDown — Inno Setup 6.4.3 安装脚本
; 作者：ManYi（LuLu）  womanyi2023@outlook.com
; 构建前请先运行 scripts\build.ps1，将运行文件准备到 ..\build\installer-stage

#define MyAppName "涟音 BiliDown"
#define MyAppVersion "1.3.0"
#define MyAppPublisher "ManYi（LuLu）"
#define MyAppEmail "womanyi2023@outlook.com"
#define MyAppExeName "LianyinBiliDown.exe"
#define MyStageDir "..\build\installer-stage"

[Setup]
AppId={{8F6B9F95-5B24-4D4A-9E56-4E6D4A0B1D01}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=mailto:{#MyAppEmail}
AppSupportURL=mailto:{#MyAppEmail}
AppCopyright=© 2026 ManYi（LuLu）
VersionInfoVersion=1.3.0.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} 安装程序 · 支持 4K / Hi-Res / 番剧与电影
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
DefaultDirName={localappdata}\Programs\LianyinBiliDown
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
LicenseFile=协议摘要.txt
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
OutputDir=..\dist
OutputBaseFilename=LianyinBiliDown-{#MyAppVersion}-Setup-x64
SetupIconFile=..\resources\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} {#MyAppVersion}
WizardStyle=modern
WizardResizable=no
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=yes
RestartApplications=no
AppMutex=LianyinBiliDown_Mutex_2026
SetupLogging=yes
UsePreviousAppDir=yes
DirExistsWarning=no
ShowLanguageDialog=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "{#MyStageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "协议摘要.txt"; DestDir: "{app}\docs"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "把喜欢的画面与声音，轻轻收进记忆里♪"
Name: "{group}\用户协议与免责声明"; Filename: "{app}\docs\用户协议与免责声明.md"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; Comment: "把喜欢的画面与声音，轻轻收进记忆里♪"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/c taskkill /f /im {#MyAppExeName} >nul 2>&1"; Flags: runhidden; RunOnceId: "KillLianyinBiliDown"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"
Type: filesandordirs; Name: "{localappdata}\LianyinBiliDown"

[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
end;
