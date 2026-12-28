; ============================================================================
; ProxMan Inno Setup 6 Script
; Self-contained: uses ONLY files adjacent to this script (bundle\ & assets\)
; Compile with Build-Installer.ps1 or Inno Setup 6 (ISCC.exe ProxMan.iss)
; ============================================================================

#define MyAppName      "ProxMan"
#define MyAppVersion   "2.5.1"
#define MyAppPublisher "Mehran Msba"
#define MyAppExeName   "ProxMan.exe"
#define MyAppDesc      "ProxMan — Modern Lightweight Windows Proxy & Chain Client"
#define MyTaskName     "ProxMan_AutoStart"

; Compile-time sanity checks so an incomplete bundle never ships silently
#if !FileExists("bundle\ProxMan.exe")
  #error "Missing bundle\ProxMan.exe — populate installer\bundle\ first."
#endif
#if !FileExists("bundle\bin\sing-box.exe")
  #error "Missing bundle\bin\sing-box.exe — populate installer\bundle\bin\ first."
#endif
#if !FileExists("bundle\bin\tor\tor\tor.exe")
  #error "Missing bundle\bin\tor\tor\tor.exe — populate installer\bundle\bin\tor\ first."
#endif
#if !FileExists("bundle\bin\tor\data\geoip")
  #error "Missing bundle\bin\tor\data\geoip — Tor exit-country routing requires geoip."
#endif
#if !FileExists("bundle\bin\tor\data\geoip6")
  #error "Missing bundle\bin\tor\data\geoip6 — Tor exit-country routing requires geoip6."
#endif

[Setup]
; Permanent unique GUID so future upgrades overwrite cleanly and keep user data\
AppId={{7B4F2C81-9E3A-4D15-8C62-5A0E7F1D4B92}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppComments={#MyAppDesc}
AppCopyright=Copyright (C) 2026 {#MyAppPublisher}
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoDescription={#MyAppDesc}

DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableReadyPage=no
AllowNoIcons=yes

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
MinVersion=10.0

OutputDir=output
OutputBaseFilename=ProxMan-Setup-v{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
LZMAUseSeparateProcess=yes

WizardStyle=modern dark
WizardImageFile=assets\wizard-banner.bmp
WizardSmallImageFile=assets\wizard-small.bmp
SetupIconFile=assets\proxman.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}

CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel1=Welcome to [name] Setup
WelcomeLabel2=This will install [name/ver] on your computer.%n%nIncluded in this package:%n  • ProxMan Desktop Client (Windows x64)%n  • sing-box Core (Proxy, Chains, TUN & Routing)%n  • Tor Expert Bundle (Pluggable Transports & GeoIP)%n%nExisting user settings and subscriptions are preserved when upgrading.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "autostart"; Description: "Start {#MyAppName} automatically with Windows (Elevated via Task Scheduler)"; GroupDescription: "Startup options:"

[Files]
; NOTE: Leading backslash "\data\*" excludes ONLY root bundle\data\ (user configs/logs),
; while PRESERVING bundle\bin\tor\data\geoip and bundle\bin\tor\data\geoip6!
Source: "bundle\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "\data\*,*.pdb"

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "{#MyAppDesc}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "{#MyAppDesc}"; Tasks: desktopicon

[Run]
Filename: "schtasks.exe"; Parameters: "/Create /F /TN ""{#MyTaskName}"" /SC ONLOGON /RL HIGHEST /TR """"{app}\{#MyAppExeName}"""""; Flags: runhidden; StatusMsg: "Enabling Windows auto-startup..."; Tasks: autostart
Filename: "schtasks.exe"; Parameters: "/Delete /F /TN ""{#MyTaskName}"""; Flags: runhidden; StatusMsg: "Removing Windows auto-startup..."; Tasks: not autostart
Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Verb: "runas"; Description: "Launch {#MyAppName} now"; Flags: nowait postinstall skipifsilent shellexec runascurrentuser

[UninstallRun]
Filename: "schtasks.exe"; Parameters: "/Delete /F /TN ""{#MyTaskName}"""; Flags: runhidden; RunOnceId: "ProxManDelAutoStart"

[Code]
const
  DotNet8DownloadUrl = 'https://dotnet.microsoft.com/en-us/download/dotnet/8.0';

function HasDotNet8InRegistry(RootKey: Integer): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
  SubKey: String;
begin
  Result := False;
  SubKey := 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App';
  if RegGetValueNames(RootKey, SubKey, Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('8.', Names[I]) = 1 then
      begin
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function HasDotNet8OnDisk(): Boolean;
var
  FindRec: TFindRec;
  BaseDir: String;
begin
  Result := False;
  BaseDir := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*');
  if FindFirst(BaseDir, FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function IsDotNet8DesktopInstalled(): Boolean;
begin
  Result := HasDotNet8InRegistry(HKLM64)
         or HasDotNet8InRegistry(HKLM32)
         or HasDotNet8OnDisk();
end;

procedure StopProcess(ImageName: String);
var
  ResultCode: Integer;
begin
  Exec('taskkill.exe', '/F /T /IM "' + ImageName + '"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure StopAllProxManProcesses();
begin
  StopProcess('{#MyAppExeName}');
  StopProcess('AetherV2.exe');
  StopProcess('sing-box.exe');
  StopProcess('tor.exe');
  Sleep(400);
end;

function InitializeSetup(): Boolean;
var
  ErrCode: Integer;
  MsgRes: Integer;
begin
  Result := True;

  if (not WizardSilent) and (not IsDotNet8DesktopInstalled()) then
  begin
    MsgRes := MsgBox(
      '{#MyAppName} requires the Microsoft .NET 8 Desktop Runtime (x64), which was not detected on this computer.' + #13#10 + #13#10 +
      'Would you like to open the official download page now?' + #13#10 + #13#10 +
      '  • Yes: Open Microsoft .NET 8 download page and exit Setup' + #13#10 +
      '  • No: Continue installing {#MyAppName} anyway' + #13#10 +
      '  • Cancel: Abort installation',
      mbConfirmation, MB_YESNOCANCEL);

    if MsgRes = IDYES then
    begin
      ShellExec('open', DotNet8DownloadUrl, '', '', SW_SHOWNORMAL, ewNoWait, ErrCode);
      Result := False;
      Exit;
    end
    else if MsgRes = IDCANCEL then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopAllProxManProcesses();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    StopAllProxManProcesses();
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{app}\data');
    if (not UninstallSilent) and DirExists(DataDir) then
    begin
      if MsgBox(
        'Do you also want to delete your saved {#MyAppName} settings, subscriptions, and logs?' + #13#10 + #13#10 +
        DataDir + #13#10 + #13#10 +
        'Click "No" if you plan to reinstall or upgrade later.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
        RemoveDir(ExpandConstant('{app}'));
      end;
    end;
  end;
end;
