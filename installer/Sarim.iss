; صَارِم (Sarim) — Inno Setup 6 script. Saved as UTF-8 with BOM (Inno Setup reads Unicode scripts only with a BOM).
;
; Build it with scripts\build-installer.ps1, which first creates the payload with
;   scripts\install-service.ps1 -PackageOnly   (-> artifacts\Sarim-package)
; and then runs ISCC with /DAppVersion=X.Y.Z /DPackageDir=... .
;
; Setup itself only copies files. Everything that touches the system (stopping and registering the services, NTFS
; ACLs, the Start Menu shortcut, hosts / DoH / Task Manager / extension-policy cleanup, the strict-lock check) is
; done by the same two scripts that the manual install uses, so the logic lives in one place:
;   scripts\install-service.ps1    -StopOnly   before files are replaced
;                                  -SkipCopy   after files are copied (ACLs, services, shortcut, start)
;   scripts\uninstall-service.ps1  -CheckLockOnly          strict-lock check (exit 3 = locked)
;                                  -KeepInstallDir -Data   uninstall cleanup
;
; Extra command-line switches (setup and uninstaller):
;   /FORCE      skip the strict-lock check (development / recovery; the uninstaller then lifts the blocks first)
;   /PURGEDATA  uninstaller only: also delete C:\ProgramData\Sarim without asking (default in silent mode: keep)
;
; Exit codes besides Inno Setup's own: 1 = refused (strict lock active, or the check failed) at startup,
; 7 = refused in "Preparing to install" (lock started meanwhile, or the services couldn't be stopped),
; 10 = files installed but registering/starting the services failed.

#if Ver < EncodeVer(6, 3, 0)
  #error Inno Setup 6.3 or newer is required (x64compatible architecture identifiers).
#endif

#ifndef AppVersion
  #error Pass /DAppVersion=X.Y.Z (scripts\build-installer.ps1 does this).
#endif
#ifndef PackageDir
  #define PackageDir "..\artifacts\Sarim-package"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif
#ifndef AppPublisher
  #define AppPublisher "Sarim"
#endif

#if !FileExists(AddBackslash(PackageDir) + "Sarim.Service.exe")
  #error The install package is missing. Run scripts\install-service.ps1 -PackageOnly (or scripts\build-installer.ps1) first.
#endif

#define AppName "صَارِم (Sarim)"

[Setup]
; Fixed forever: upgrades and winget match the installed app by this id. Never change it.
AppId={{672E21A6-B8B9-40D7-9B5D-3B761EDFF1DD}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
#ifdef AppURL
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
#endif
AppCopyright=© {#AppPublisher}
VersionInfoVersion={#AppVersion}
VersionInfoProductName=Sarim
VersionInfoProductVersion={#AppVersion}
VersionInfoDescription=Sarim Setup
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\Sarim.UI.exe
SetupIconFile=..\src\Sarim.UI\Assets\sarim.ico

; The install folder is fixed: the scripts, the service registration and the ACL hardening all assume it.
DefaultDirName={commonpf64}\Sarim
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no

PrivilegesRequired=admin
; Setup itself is a 32-bit program; in 64-bit install mode Exec() disables WOW64 file system redirection, so
; {sys}\WindowsPowerShell\v1.0\powershell.exe below is the native 64-bit PowerShell.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

; Sarim.UI (tray app) is closed through the Restart Manager before files are replaced or removed;
; install-service.ps1 -StopOnly closes it too and stops the services first.
CloseApplications=force
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no
RestartIfNeededByRun=no

LanguageDetectionMethod=uilanguage
ShowLanguageDialog=auto
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
SetupLogging=yes
OutputDir={#OutputDir}
OutputBaseFilename=Sarim-Setup-{#AppVersion}

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ar"; MessagesFile: "Languages\Arabic.isl"

[CustomMessages]
en.StrictLockActive=A strict lock is active in Sarim, so it can't be upgraded or uninstalled until the lock ends.%n%nDevelopment or recovery only: run Setup with /FORCE, or create C:\ProgramData\Sarim\DEV_BYPASS.flag.
ar.StrictLockActive=يوجد قفل صارم نشط في صارم، لذا لا يمكن ترقيته أو إزالته حتى ينتهي القفل.%n%nللتطوير أو الاستعادة فقط: شغّل برنامج الإعداد مع ‎/FORCE، أو أنشئ الملف ‎C:\ProgramData\Sarim\DEV_BYPASS.flag.
en.LockCheckFailed=Setup couldn't confirm that no strict lock is active (error %1), so it stopped to be safe.%n%nDetails: %2
ar.LockCheckFailed=تعذّر على برنامج الإعداد التأكد من عدم وجود قفل صارم نشط (الخطأ %1)، لذا توقّف احتياطًا.%n%nالتفاصيل: %2
en.StopFailed=Setup couldn't stop the Sarim services (error %1).%n%nDetails: %2
ar.StopFailed=تعذّر على برنامج الإعداد إيقاف خدمات صارم (الخطأ %1).%n%nالتفاصيل: %2
en.RegisterFailed=The files were installed, but setting up or starting the Sarim services failed (error %1).%n%nDetails: %2
ar.RegisterFailed=ثُبّتت الملفات، لكن فشل إعداد خدمات صارم أو تشغيلها (الخطأ %1).%n%nالتفاصيل: %2
en.CleanupFailed=Sarim couldn't restore the system settings it changed (error %1), so nothing was removed.%n%nDetails: %2
ar.CleanupFailed=تعذّر على صارم استعادة إعدادات النظام التي غيّرها (الخطأ %1)، لذا لم يُحذف أي شيء.%n%nالتفاصيل: %2
en.ScriptsMissing=Sarim's maintenance scripts are missing from %1, so the uninstaller can't check for a strict lock or restore system settings.%n%nReinstall Sarim first (development or recovery: run the uninstaller with /FORCE).
ar.ScriptsMissing=سكربتات الصيانة الخاصة بصارم مفقودة من %1، لذا لا يستطيع برنامج الإزالة التحقق من القفل الصارم أو استعادة إعدادات النظام.%n%nأعد تثبيت صارم أولًا (للتطوير أو الاستعادة: شغّل برنامج الإزالة مع ‎/FORCE).
en.DeleteDataPrompt=Also delete Sarim's data?%n%n%1%n%nIt holds your blocklists, schedules, locks, logs and the browser extension's pairing key. Choose No to keep it; reinstalling Sarim picks it up again.
ar.DeleteDataPrompt=هل تريد حذف بيانات صارم أيضًا؟%n%n%1%n%nتحتوي على قوائم الحظر والجداول والأقفال والسجلات ومفتاح ربط إضافة المتصفح. اختر «لا» للاحتفاظ بها؛ وستُستخدم مجددًا عند إعادة تثبيت صارم.
en.StatusStopping=Stopping the Sarim services...
ar.StatusStopping=جارٍ إيقاف خدمات صارم...
en.StatusRegistering=Securing files and starting the Sarim services...
ar.StatusRegistering=جارٍ تأمين الملفات وتشغيل خدمات صارم...

[Files]
; Extracted to {tmp} at startup for the strict-lock check and -StopOnly (listed first so ExtractTemporaryFile finds them).
Source: "{#PackageDir}\scripts\uninstall-service.ps1"; Flags: dontcopy
Source: "{#PackageDir}\scripts\install-service.ps1"; Flags: dontcopy
; The self-contained layout: Sarim.Service.exe, Sarim.Guardian.exe, Sarim.UI.exe, native DLLs, Extension\, scripts\.
Source: "{#PackageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Folders whose file list may change between versions; everything else is overwritten in place.
Type: filesandordirs; Name: "{app}\Extension"
Type: filesandordirs; Name: "{app}\Assets"

[UninstallDelete]
; uninstall-service.ps1 runs with -KeepInstallDir; Setup removes the folder (it also holds unins000.*).
Type: filesandordirs; Name: "{app}"

[Run]
Filename: "{app}\Sarim.UI.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: RegistrationSucceeded

[Code]
const
  LockedExitCode = 3;
  RegistrationFailedExitCode = 10;

var
  ServicesStopped: Boolean;
  RegistrationAttempted: Boolean;
  RegistrationOk: Boolean;
  LockBypassed: Boolean;
  ScriptLogPath: String;

function HasSwitch(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/' + Name) = 0 then begin
      Result := True;
      Exit;
    end;
end;

function ForceRequested: Boolean;
begin
  Result := HasSwitch('FORCE');
end;

function DataDir: String;
begin
  Result := ExpandConstant('{commonappdata}\Sarim');
end;

function BypassFlagPresent: Boolean;
begin
  Result := FileExists(DataDir + '\DEV_BYPASS.flag');
end;

function ScriptLog: String;
begin
  if ScriptLogPath = '' then
    ScriptLogPath := AddBackslash(GetTempDir) + 'Sarim-Setup-scripts.log';
  Result := ScriptLogPath;
end;

{ Runs one of Sarim's PowerShell scripts hidden and returns its exit code (-1 if PowerShell couldn't start).
  The scripts append their own output to ScriptLog. }
function RunSarimScript(const Script, Args: String): Integer;
var
  Params: String;
  ResultCode: Integer;
begin
  Params := '-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + Script + '" ' + Args +
            ' -LogFile "' + ScriptLog + '"';
  Log('Running PowerShell ' + Params);
  if Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, '', SW_HIDE,
          ewWaitUntilTerminated, ResultCode) then begin
    Log(Format('%s finished with exit code %d', [ExtractFileName(Script), ResultCode]));
    Result := ResultCode;
  end else begin
    Log('PowerShell could not be started: ' + SysErrorMessage(ResultCode));
    Result := -1;
  end;
end;

function AppArg: String;
begin
  Result := '-InstallDir "' + ExpandConstant('{app}') + '"';
end;

{ Returns '' when Setup may go on, otherwise the localized reason it must stop. }
function StrictLockBlocker(const CheckScript: String): String;
var
  Code: Integer;
begin
  Result := '';
  if ForceRequested then begin
    Log('/FORCE given: the strict lock check is skipped.');
    Exit;
  end;
  Code := RunSarimScript(CheckScript, '-CheckLockOnly');
  if Code = 0 then
    Exit;
  if BypassFlagPresent then begin
    Log('A strict lock is reported, but DEV_BYPASS.flag exists: continuing (enforcement is off).');
    LockBypassed := True;
    Exit;
  end;
  if Code = LockedExitCode then
    Result := CustomMessage('StrictLockActive')
  else
    Result := FmtMessage(CustomMessage('LockCheckFailed'), [IntToStr(Code), ScriptLog]);
end;

function RegistrationSucceeded: Boolean;
begin
  Result := RegistrationOk;
end;

{ ---------------------------------------------------------------- setup }

function InitializeSetup: Boolean;
var
  Reason: String;
begin
  Result := True;
  ExtractTemporaryFile('uninstall-service.ps1');
  ExtractTemporaryFile('install-service.ps1');
  Reason := StrictLockBlocker(ExpandConstant('{tmp}\uninstall-service.ps1'));
  if Reason <> '' then begin
    Log('Setup refused: ' + Reason);
    SuppressibleMsgBox(Reason, mbCriticalError, MB_OK, IDOK);
    Result := False;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  { Check again: a lock may have started while the wizard was open. }
  Result := StrictLockBlocker(ExpandConstant('{tmp}\uninstall-service.ps1'));
  if Result <> '' then begin
    Log('Setup refused: ' + Result);
    Exit;
  end;
  WizardForm.PreparingLabel.Caption := CustomMessage('StatusStopping');
  ServicesStopped := True;
  Code := RunSarimScript(ExpandConstant('{tmp}\install-service.ps1'), '-StopOnly ' + AppArg);
  if Code <> 0 then
    Result := FmtMessage(CustomMessage('StopFailed'), [IntToStr(Code), ScriptLog]);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
  Msg: String;
begin
  if CurStep <> ssPostInstall then
    Exit;
  WizardForm.StatusLabel.Caption := CustomMessage('StatusRegistering');
  RegistrationAttempted := True;
  Code := RunSarimScript(ExpandConstant('{app}\scripts\install-service.ps1'), '-SkipCopy ' + AppArg);
  RegistrationOk := Code = 0;
  if not RegistrationOk then begin
    Msg := FmtMessage(CustomMessage('RegisterFailed'), [IntToStr(Code), ScriptLog]);
    Log(Msg);
    SuppressibleMsgBox(Msg, mbCriticalError, MB_OK, IDOK);
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if RegistrationAttempted and not RegistrationOk then
    Result := RegistrationFailedExitCode;
end;

procedure DeinitializeSetup;
var
  Script: String;
begin
  { Setup stopped the services but didn't get as far as registering the new files (cancelled, or failed while
    copying and rolled back): bring the existing installation back up instead of leaving it disabled. }
  if not ServicesStopped then
    Exit;
  if RegistrationAttempted then
    Exit;
  if not FileExists(ExpandConstant('{app}\Sarim.Service.exe')) then
    Exit;
  Script := ExpandConstant('{app}\scripts\install-service.ps1');
  if not FileExists(Script) then
    Script := ExpandConstant('{tmp}\install-service.ps1');
  Log('Setup did not finish; restarting the existing Sarim installation.');
  RunSarimScript(Script, '-SkipCopy ' + AppArg);
end;

{ ---------------------------------------------------------------- uninstall }

function UninstallScript: String;
begin
  Result := ExpandConstant('{app}\scripts\uninstall-service.ps1');
end;

function InitializeUninstall: Boolean;
var
  Reason: String;
begin
  Result := True;
  if not FileExists(UninstallScript) then begin
    if ForceRequested then begin
      Log('/FORCE given and ' + UninstallScript + ' is missing: removing files only.');
      Exit;
    end;
    Reason := FmtMessage(CustomMessage('ScriptsMissing'), [ExpandConstant('{app}\scripts')]);
  end else
    Reason := StrictLockBlocker(UninstallScript);
  if Reason <> '' then begin
    Log('Uninstall refused: ' + Reason);
    SuppressibleMsgBox(Reason, mbCriticalError, MB_OK, IDOK);
    Result := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataChoice, Args: String;
  Code: Integer;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  if not FileExists(UninstallScript) then
    Exit;

  DataChoice := 'Keep';
  if HasSwitch('PURGEDATA') then
    DataChoice := 'Delete'
  else if (not UninstallSilent) and DirExists(DataDir) then begin
    if SuppressibleMsgBox(FmtMessage(CustomMessage('DeleteDataPrompt'), [DataDir]), mbConfirmation,
                          MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DataChoice := 'Delete';
  end;

  Args := '-Data ' + DataChoice + ' -KeepInstallDir ' + AppArg;
  if ForceRequested or LockBypassed then
    Args := Args + ' -Force';
  Code := RunSarimScript(UninstallScript, Args);
  { Raising here aborts the uninstall before any file is removed (exit code 1). }
  if Code <> 0 then
    RaiseException(FmtMessage(CustomMessage('CleanupFailed'), [IntToStr(Code), ScriptLog]));
end;
