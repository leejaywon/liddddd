; Built by scripts/build-installer.ps1, which passes AppVersion and, for a build without the ARM64
; program, X64Only. An X64Only installer also works on ARM64, where Windows emulates x64.

#ifndef AppVersion
  #error Run scripts/build-installer.ps1 instead of compiling this file directly.
#endif

#define Publish "..\src\Liddddd\bin\Release\net10.0-windows"

[Setup]
; Never change AppId. Windows would see a new version as a different app.
AppId={{AB0EC08D-35A3-409A-977A-3F327627B67C}
AppName=Liddddd
AppVersion={#AppVersion}
UninstallDisplayName=Liddddd
AppPublisher=Jaewon Lee
AppPublisherURL=https://github.com/leejaywon/liddddd
VersionInfoVersion={#AppVersion}
; Installs for this user only, so it never asks for an administrator.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Liddddd
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
; Windows 11
MinVersion=10.0.22000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; PrepareToInstall closes the app, which also ends its session.
CloseApplications=no
WizardStyle=modern dynamic
SetupIconFile=..\src\Liddddd\Assets\app.ico
UninstallDisplayIcon={app}\Liddddd.exe
OutputDir=..\artifacts
OutputBaseFilename=Liddddd-Setup
Compression=lzma2/max
SolidCompression=yes

[Files]
#ifdef X64Only
Source: "{#Publish}\win-x64\publish\Liddddd.exe"; DestDir: "{app}"; Flags: ignoreversion
#else
Source: "{#Publish}\win-x64\publish\Liddddd.exe"; DestDir: "{app}"; Flags: ignoreversion; Check: not IsArm64
Source: "{#Publish}\win-arm64\publish\Liddddd.exe"; DestDir: "{app}"; Flags: ignoreversion; Check: IsArm64
#endif

[Icons]
Name: "{userprograms}\Liddddd"; Filename: "{app}\Liddddd.exe"

[Run]
Filename: "{app}\Liddddd.exe"; Description: "Launch Liddddd"; Flags: nowait postinstall skipifsilent

[Code]
// Runs the installed app with one argument and waits for it. True if that succeeded.
function RunInstalled(const Argument: String): Boolean;
var
  ExitCode: Integer;
begin
  Result := Exec(ExpandConstant('{app}\Liddddd.exe'), Argument, '', SW_HIDE, ewWaitUntilTerminated, ExitCode)
    and (ExitCode = 0);
end;

function IsInstalled: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\Liddddd.exe'));
end;

// An upgrade: stop the running app, which puts the power settings back.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if IsInstalled and not RunInstalled('--quit') then
    Result := 'Liddddd is still running and could not be stopped. Quit it from its menu, then try again.';
end;

// Without the app nothing could put the settings back later, so do not remove it if this fails.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usUninstall) and IsInstalled and not RunInstalled('--uninstall') then
    if SuppressibleMsgBox('Liddddd could not stop and put your power settings back. Remove it anyway?',
      mbError, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then
      Abort;
end;
