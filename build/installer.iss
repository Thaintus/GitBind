; ============================================================================
; GitBind Inno Setup 安装脚本
; 支持：自定义安装目录、添加开始菜单/桌面快捷方式、配置数据目录。
; 用法：ISCC.exe build\installer.iss  （或通过 build-installer.ps1 一键打包）
; ============================================================================

#define MyAppName "GitBind"
#define MyAppNameCn "Git 仓库账号绑定管理工具"
#ifndef MyAppVersion
  #define MyAppVersion "1.3.9"
#endif
#define MyAppExeName MyAppName + ".Desktop.exe"

[Setup]
AppId={{8A2E6F1C-4D2B-4E9C-8A11-2F3B7C5D9E0A}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppName}
AppPublisherURL=https://github.com/Thaintus/GitBind
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
; 旧版仓库的 credential.helper 使用安装目录绝对路径。升级时保留目录，新建菜单使用新名称。
UsePreviousAppDir=yes
UsePreviousGroup=no
; 允许用户更改安装目录
DisableDirPage=no
; 安装不写入用户已有的旧数据，数据目录独立于安装目录
DirExistsWarning=no
; 使用 x64 体系结构
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; 压缩设置
Compression=lzma2
SolidCompression=yes
; 权限
PrivilegesRequired=admin
; 语言
OutputDir=..\dist
OutputBaseFilename={#MyAppName}-{#MyAppVersion}-setup
SetupIconFile=..\src\GitBind.Desktop\Assets\GitBind.ico
UninstallDisplayIcon={app}\gitbind.ico
WizardStyle=modern
; 版本信息
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppName}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} - {#MyAppNameCn}

[Languages]
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："
Name: "desktopicon\user"; Description: "仅当前用户"; Flags: exclusive
Name: "desktopicon\common"; Description: "所有用户"; Flags: exclusive

[Files]
; 两个 apphost 与共享运行时、各自 deps/runtimeconfig 一并安装；不分发调试符号。
Source: "publish\app\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
; 只在原址升级时更新已经被 Git 引用的旧入口。相同的 apphost 仍指向 gitbind-credential.dll。
Source: "publish\app\gitbind-credential.exe"; DestDir: "{app}"; DestName: "gitbinder-credential.exe"; Flags: ignoreversion onlyifdestfileexists; Check: IsInPlaceUpgrade

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\gitbind.ico"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\gitbind.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
var
  LegacyUpgrade: Boolean;

function IsInPlaceUpgrade: Boolean;
var
  PreviousDir: String;
begin
  Result := RegQueryStringValue(HKLM,
    'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{8A2E6F1C-4D2B-4E9C-8A11-2F3B7C5D9E0A}_is1',
    'InstallLocation', PreviousDir) and
    (CompareText(AddBackslash(PreviousDir), AddBackslash(ExpandConstant('{app}'))) = 0);
end;

procedure RemoveLegacyFile(const Path: String);
var
  FileName: String;
begin
  FileName := ExpandConstant(Path);
  if FileExists(FileName) and not DeleteFile(FileName) then
    Log('Could not remove legacy GitBind file: ' + FileName);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    LegacyUpgrade := IsInPlaceUpgrade and FileExists(ExpandConstant('{app}\GitBinder.Desktop.exe'));

  { 新文件安装完成后再清理旧版的固定文件，取消或安装失败时不提前删除原程序。 }
  if (CurStep = ssPostInstall) and LegacyUpgrade then
  begin
    RemoveLegacyFile('{autodesktop}\GitBinder.lnk');
    RemoveLegacyFile('{autoprograms}\GitBinder\GitBinder.lnk');
    RemoveLegacyFile('{autoprograms}\GitBinder\卸载 GitBinder.lnk');
    RemoveLegacyFile('{app}\gitbinder.ico');
    RemoveLegacyFile('{app}\GitBinder.Application.dll');
    RemoveLegacyFile('{app}\GitBinder.Domain.dll');
    RemoveLegacyFile('{app}\GitBinder.Infrastructure.dll');
    RemoveLegacyFile('{app}\GitBinder.Platform.dll');
    RemoveLegacyFile('{app}\GitBinder.Desktop.deps.json');
    RemoveLegacyFile('{app}\GitBinder.Desktop.runtimeconfig.json');
    RemoveLegacyFile('{app}\GitBinder.Desktop.dll');
    RemoveLegacyFile('{app}\gitbinder-credential.deps.json');
    RemoveLegacyFile('{app}\gitbinder-credential.runtimeconfig.json');
    RemoveLegacyFile('{app}\gitbinder-credential.dll');
    RemoveLegacyFile('{app}\GitBinder.Desktop.exe');
    { RemoveDir 只移除空目录，保留用户添加的菜单项。 }
    RemoveDir(ExpandConstant('{autoprograms}\GitBinder'));
  end;
end;
