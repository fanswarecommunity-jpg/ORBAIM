; ORBAIM Windows Installer Script (Inno Setup 6)
; Compiles ORBAIM-Setup-v<Version>.exe from the published win-x64 desktop build.
; Preserves user data in %LOCALAPPDATA%\ORBAIM across upgrades and uninstallation.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.5-beta"
#endif

#ifndef MyAppNumericVersion
  #define MyAppNumericVersion "1.0.5"
#endif

#ifndef SourceDir
  #define SourceDir "..\Releases\staging\win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\Releases"
#endif

#define MyAppName "ORBAIM"
#define MyAppPublisher "ORBAIM Project"
#define MyAppExeName "ORBAIM.exe"

[Setup]
; Consistent GUID ensures reliable upgrade detection, duplicate prevention, and clean uninstall.
AppId={{8F4B9A2C-3E14-4C91-9A72-6D4E5F8A1201}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppNumericVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Windows Desktop Setup
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppNumericVersion}

DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes

; Avoid unnecessary UAC prompts: installs to per-user LocalAppData\Programs\ORBAIM by default,
; while allowing users to elevate to Program Files if desired.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.10240

CloseApplications=yes
RestartApplications=no

SetupIconFile=..\ORBAIM\Resources\orbaim.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
UninstallFilesDir={app}\uninstall

OutputDir={#OutputDir}
OutputBaseFilename=ORBAIM-Setup-v{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Copies published self-contained win-x64 executable, Shaders\, Resources\, Fixtures\, and runtime assets.
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Resources\orbaim.ico"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Resources\orbaim.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#MyAppExeName}"; Flags: nowait skipifnotsilent; Check: ShouldLaunchAfterSilent

[Code]
function GetUninstallString(): String;
var
  sUnInstPath: String;
  sUnInstallString: String;
begin
  sUnInstPath := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{8F4B9A2C-3E14-4C91-9A72-6D4E5F8A1201}_is1';
  sUnInstallString := '';

  if not RegQueryStringValue(HKCU, sUnInstPath, 'UninstallString', sUnInstallString) then
    RegQueryStringValue(HKLM, sUnInstPath, 'UninstallString', sUnInstallString);

  Result := sUnInstallString;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  sUnInstallString: String;
  iResultCode: Integer;
begin
  Result := '';
  sUnInstallString := GetUninstallString();
  if sUnInstallString <> '' then
  begin
    sUnInstallString := RemoveQuotes(sUnInstallString);
    if FileExists(sUnInstallString) then
    begin
      if Exec(sUnInstallString, '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES', '', SW_HIDE, ewWaitUntilTerminated, iResultCode) then
        Sleep(800);
    end;
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := True;
end;

function ShouldLaunchAfterSilent(): Boolean;
begin
  Result := ExpandConstant('{param:LAUNCHAFTER|0}') = '1';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // Intentionally leave {localappdata}\ORBAIM untouched so orbaim.db
  // (training history, leaderboards, crosshair profiles, config lab profiles, and settings)
  // is preserved across upgrades and uninstalls.
end;
