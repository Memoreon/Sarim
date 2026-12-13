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
; The payload is framework-dependent (shared Sarim.Core.dll and NuGet DLLs in {app}); the .NET runtimes are NOT
; bundled. InitializeSetup refuses to continue unless the machine-wide x64 .NET 10 Desktop Runtime and ASP.NET Core 10
; Runtime are installed (Sarim.Service uses Kestrel). Machine-wide matters: the Sarim and SarimGuardian services run as
; LocalSystem, whose apphost never sees a per-user %LOCALAPPDATA%\dotnet or a user's DOTNET_ROOT. Interactive: a
; bilingual message offers the official download page. Silent: no UI, logged, exit code 1.
;
; Extra command-line switches (setup and uninstaller):
;   /FORCE      skip the strict-lock check (development / recovery; the uninstaller then lifts the blocks first)
;   /PURGEDATA  uninstaller only: also delete C:\ProgramData\Sarim without asking (default in silent mode: keep)
;
;   /DIR=       refused unless it names the fixed install folder (C:\Program Files\Sarim)
;
; SEC-003: the elevated PowerShell scripts and their transcript are never run from / written to the user-writable
; %TEMP% ({tmp}). Setup creates %SystemRoot%\Temp\SarimSetup-<random GUID> with a protected DACL (SYSTEM and
; Administrators: Full control, inheritance off, no Deny ACEs), copies the scripts there, checks their SHA-256 against
; the hashes taken at compile time, and runs them from there. DeinitializeSetup/-Uninstall delete the folder; when a
; script failed, only the transcript is kept there (still admin-only) so the error message can point to it.
;
; Exit codes besides Inno Setup's own: 1 = refused at startup (strict lock active, the check failed, or a required
; .NET 10 runtime is missing),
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

; Compile-time hashes of the scripts Setup stages and runs elevated (checked after they are copied, SEC-003).
#define UninstallScriptSha256 GetSHA256OfFile(AddBackslash(PackageDir) + "scripts\uninstall-service.ps1")
#define InstallScriptSha256 GetSHA256OfFile(AddBackslash(PackageDir) + "scripts\install-service.ps1")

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
; Interactive installs must accept the license before installing; /SILENT and /VERYSILENT skip the page
; (Inno Setup treats it as accepted), so winget and scripted installs are unaffected.
LicenseFile=..\LICENSE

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
en.DirNotAllowed=Sarim always installs to %1, so it can't be installed to the folder given with /DIR:%n%n%2
ar.DirNotAllowed=يُثبَّت صارم دائمًا في ‎%1، لذا لا يمكن تثبيته في المجلد المحدد بالخيار ‎/DIR:%n%n‎%2
en.StagingFailed=Setup couldn't prepare a protected folder for its maintenance scripts, so it stopped to be safe.%n%nDetails: %1
ar.StagingFailed=تعذّر على برنامج الإعداد تجهيز مجلد محمي لسكربتات الصيانة، لذا توقّف احتياطًا.%n%nالتفاصيل: %1
en.RuntimeMissing=Sarim needs these Microsoft runtimes, installed for all users (x64), and Setup couldn't find them:%n%n%1%nThey are intentionally not bundled with Sarim, so you always know which runtimes are on your PC. The Sarim services run as SYSTEM, so a per-user .NET install isn't enough.%n%nOpen the official Microsoft download page now?%n%2%n%nSetup will close. Run it again after installing them.
ar.RuntimeMissing=يحتاج صارم إلى بيئات التشغيل التالية من Microsoft مثبّتة لجميع المستخدمين (x64)، ولم يعثر عليها برنامج الإعداد:%n%n%1%nلا تُضمَّن مع صارم عن قصد، لتعرف دائمًا بيئات التشغيل الموجودة على جهازك. تعمل خدمات صارم بحساب SYSTEM، لذا لا يكفي تثبيت ‎.NET لمستخدم واحد فقط.%n%nهل تريد فتح صفحة التنزيل الرسمية من Microsoft الآن؟%n‎%2%n%nسيُغلق برنامج الإعداد. شغّله مرة أخرى بعد تثبيتها.
en.StatusStopping=Stopping the Sarim services...
ar.StatusStopping=جارٍ إيقاف خدمات صارم...
en.StatusRegistering=Securing files and starting the Sarim services...
ar.StatusRegistering=جارٍ تأمين الملفات وتشغيل خدمات صارم...

[Files]
; Extracted at startup for the strict-lock check and -StopOnly (listed first so ExtractTemporaryFile finds them), then
; copied into the protected staging folder and hash-checked; the {tmp} copies are never run.
Source: "{#PackageDir}\scripts\uninstall-service.ps1"; Flags: dontcopy
Source: "{#PackageDir}\scripts\install-service.ps1"; Flags: dontcopy
; The framework-dependent layout, one flat folder shared by the three apps: Sarim.Service/Guardian/UI .exe + .dll +
; .deps.json + .runtimeconfig.json, the shared DLLs (Sarim.Core.dll, NuGet packages, native e_sqlite3.dll),
; appsettings.json, Assets\ (font licence), Extension\ and scripts\.
Source: "{#PackageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Sarim's MIT licence and the third-party notices (OFL-1.1 font, MIT/Apache-2.0 libraries) must ship with the binaries.
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Folders whose file list may change between versions; everything else is overwritten in place.
Type: filesandordirs; Name: "{app}\Extension"
Type: filesandordirs; Name: "{app}\Assets"
; Left behind by the self-contained builds (0.4.x and older). A framework-dependent app probes its own folder for
; native libraries before the shared framework, so stale copies would shadow the installed runtime's WPF / ASP.NET
; Core native DLLs.
Type: files; Name: "{app}\D3DCompiler_47_cor3.dll"
Type: files; Name: "{app}\PenImc_cor3.dll"
Type: files; Name: "{app}\PresentationNative_cor3.dll"
Type: files; Name: "{app}\vcruntime140_cor3.dll"
Type: files; Name: "{app}\wpfgfx_cor3.dll"
Type: files; Name: "{app}\aspnetcorev2_inprocess.dll"

[UninstallDelete]
; uninstall-service.ps1 runs with -KeepInstallDir; Setup removes the folder (it also holds unins000.*).
Type: filesandordirs; Name: "{app}"

[Run]
Filename: "{app}\Sarim.UI.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser; Check: RegistrationSucceeded

[Code]
const
  LockedExitCode = 3;
  RegistrationFailedExitCode = 10;
  DotNetDownloadUrl = 'https://dotnet.microsoft.com/en-us/download/dotnet/10.0';
  DotNetRegKey = 'SOFTWARE\dotnet\Setup\InstalledVersions\x64';

var
  ServicesStopped: Boolean;
  RegistrationAttempted: Boolean;
  RegistrationOk: Boolean;
  LockBypassed: Boolean;
  StageDirPath: String;
  KeepScriptLog: Boolean;

type
  { 16 bytes, laid out like a Win32 GUID; only used as random bits for the staging folder name. }
  TSarimGuid = record
    D1, D2, D3, D4: LongWord;
  end;

function CoCreateGuid(var Guid: TSarimGuid): Integer;
  external 'CoCreateGuid@ole32.dll stdcall';

{ Quotes one command-line argument the way CommandLineToArgvW (and powershell.exe -File) splits it back:
  backslashes before a quote or the closing quote are doubled and quotes are escaped, so a value can never end
  the argument early or swallow the closing quote (e.g. a path ending in '\'). }
function QuoteArg(const S: String): String;
var
  I, Slashes: Integer;
begin
  Result := '"';
  Slashes := 0;
  for I := 1 to Length(S) do begin
    if S[I] = '\' then
      Slashes := Slashes + 1
    else begin
      if S[I] = '"' then
        Result := Result + StringOfChar('\', Slashes * 2 + 1) + '"'
      else
        Result := Result + StringOfChar('\', Slashes) + S[I];
      Slashes := 0;
    end;
  end;
  Result := Result + StringOfChar('\', Slashes * 2) + '"';
end;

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

function ExpectedAppDir: String;
begin
  Result := ExpandConstant('{commonpf64}\Sarim');
end;

function SamePath(const A, B: String): Boolean;
begin
  Result := CompareText(RemoveBackslashUnlessRoot(Trim(A)), RemoveBackslashUnlessRoot(Trim(B))) = 0;
end;

{ ---------------------------------------------------------------- protected staging folder (SEC-003) }

function ScriptLog: String;
begin
  Result := AddBackslash(StageDirPath) + 'Sarim-Setup-scripts.log';
end;

function StagedScript(const Name: String): String;
begin
  Result := AddBackslash(StageDirPath) + Name;
end;

function NewRandomName(var Name: String): Boolean;
var
  G: TSarimGuid;
begin
  Result := CoCreateGuid(G) = 0;
  if Result then
    Name := Format('%.8x%.8x%.8x%.8x', [G.D1, G.D2, G.D3, G.D4]);
end;

function DirIsEmpty(const Dir: String): Boolean;
var
  FindRec: TFindRec;
begin
  Result := True;
  if FindFirst(AddBackslash(Dir) + '*', FindRec) then begin
    try
      repeat
        if (FindRec.Name <> '.') and (FindRec.Name <> '..') then begin
          Result := False;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function RunIcacls(const Params: String): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\icacls.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
  if not Result then
    Log(Format('icacls %s failed (%d)', [Params, Code]));
end;

{ Creates %SystemRoot%\Temp\SarimSetup-<random> as a NEW folder (fails if the name exists, so nobody can pre-create
  it), replaces its inherited ACL with SYSTEM + Administrators Full control (no Deny ACEs), and checks it is still
  empty afterwards: anything a standard user managed to drop in before the ACL was applied makes it fail closed.
  Returns '' on success, otherwise the reason. }
function CreateStageDir: String;
var
  Name, Dir: String;
begin
  Result := '';
  if StageDirPath <> '' then
    Exit;
  if not NewRandomName(Name) then begin
    Result := 'CoCreateGuid failed';
    Exit;
  end;
  Dir := ExpandConstant('{win}\Temp\SarimSetup-') + Name;
  if not CreateDir(Dir) then begin
    Result := 'could not create ' + Dir;
    Exit;
  end;
  if not RunIcacls(QuoteArg(Dir) + ' /inheritance:r /grant:r *S-1-5-18:(OI)(CI)F *S-1-5-32-544:(OI)(CI)F /Q') or
     not RunIcacls(QuoteArg(Dir) + ' /setowner *S-1-5-32-544 /Q') then begin
    RemoveDir(Dir);
    Result := 'could not protect ' + Dir;
    Exit;
  end;
  if not DirIsEmpty(Dir) then begin
    { Leave it for an administrator to inspect; never run anything from it. }
    Result := Dir + ' was changed before it was protected';
    Exit;
  end;
  StageDirPath := Dir;
  Log('Protected staging folder: ' + Dir);
end;

{ Copies a script that Setup extracted to its temporary folder into the staging folder and checks it against the
  hash taken at compile time, so a copy changed in the user-writable temporary folder is never run elevated. }
function StageScript(const Name, ExpectedSha256: String): String;
var
  Target: String;
begin
  Result := '';
  ExtractTemporaryFile(Name);
  Target := StagedScript(Name);
  if not FileCopy(ExpandConstant('{tmp}\') + Name, Target, True) then begin
    Result := 'could not copy ' + Name + ' to ' + StageDirPath;
    Exit;
  end;
  if CompareText(GetSHA256OfFile(Target), ExpectedSha256) <> 0 then begin
    DeleteFile(Target);
    Result := Name + ' does not match the copy built into Setup';
  end;
end;

procedure CleanUpStageDir;
var
  Lines: TArrayOfString;
  I: Integer;
begin
  if StageDirPath = '' then
    Exit;
  if FileExists(ScriptLog) and LoadStringsFromFile(ScriptLog, Lines) then begin
    Log('---- ' + ScriptLog + ' ----');
    for I := 0 to GetArrayLength(Lines) - 1 do
      Log(Lines[I]);
    Log('---- end of script log ----');
  end;
  DeleteFile(StagedScript('install-service.ps1'));
  DeleteFile(StagedScript('uninstall-service.ps1'));
  if KeepScriptLog and FileExists(ScriptLog) then begin
    { A failure message pointed here; the folder is admin-only, so the log may stay. }
    Log('Keeping the script log for troubleshooting: ' + ScriptLog);
    Exit;
  end;
  if not DelTree(StageDirPath, True, True, True) then
    Log('Could not delete ' + StageDirPath);
  StageDirPath := '';
end;

{ Runs one of Sarim's PowerShell scripts hidden and returns its exit code (-1 if PowerShell couldn't start).
  The scripts append their own output to ScriptLog. }
function RunSarimScript(const Script, Args: String): Integer;
var
  Params: String;
  ResultCode: Integer;
begin
  Params := '-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File ' + QuoteArg(Script) + ' ' + Args +
            ' -LogFile ' + QuoteArg(ScriptLog);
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
  Result := '-InstallDir ' + QuoteArg(ExpandConstant('{app}'));
end;

{ The message for a script failure; keeps the script log, which the message points to. }
function ScriptFailure(const MessageName: String; Code: Integer): String;
begin
  KeepScriptLog := True;
  Result := FmtMessage(CustomMessage(MessageName), [IntToStr(Code), ScriptLog]);
end;

{ Returns the /DIR= value given on the command line ('' if none). }
function DirSwitchValue: String;
var
  I: Integer;
begin
  Result := '';
  for I := 1 to ParamCount do
    if CompareText(Copy(ParamStr(I), 1, 5), '/DIR=') = 0 then begin
      Result := RemoveQuotes(Copy(ParamStr(I), 6, Length(ParamStr(I))));
      if Result = '' then
        Result := '""';
    end;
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
    Result := ScriptFailure('LockCheckFailed', Code);
end;

function RegistrationSucceeded: Boolean;
begin
  Result := RegistrationOk;
end;

{ ---------------------------------------------------------------- .NET 10 runtime prerequisite }

{ The x64 dotnet root the services' apphost uses: the machine-wide registered InstallLocation (the apphost reads it
  from the 32-bit registry view), otherwise the default C:\Program Files\dotnet. Per-user installs and DOTNET_ROOT
  are deliberately ignored: LocalSystem never sees them. }
function DotNetRoot: String;
begin
  Result := '';
  if not RegQueryStringValue(HKLM32, DotNetRegKey, 'InstallLocation', Result) or (Trim(Result) = '') then
    Result := ExpandConstant('{commonpf64}\dotnet');
  Result := RemoveBackslashUnlessRoot(Trim(Result));
end;

{ True when <Root>\shared\<Framework>\10.x.y holds a release (not preview) build of that framework. The default
  roll-forward policy never picks a prerelease for the 10.0.0 the apps ask for. }
function SharedFrameworkPresent(const Root, Framework: String): Boolean;
var
  FindRec: TFindRec;
  Base: String;
begin
  Result := False;
  Base := AddBackslash(Root) + 'shared\' + Framework + '\';
  if FindFirst(Base + '10.*', FindRec) then begin
    try
      repeat
        if ((FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and (Pos('-', FindRec.Name) = 0) and
           FileExists(Base + FindRec.Name + '\' + Framework + '.deps.json') then begin
          Log(Format('Found %s %s in %s', [Framework, FindRec.Name, Root]));
          Result := True;
          Exit;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
  if not Result then
    Log(Format('%s 10.x (x64) was not found in %s', [Framework, Root]));
end;

{ Returns '' when both runtimes are installed machine-wide, otherwise one line per missing runtime.
  Sarim.UI needs Microsoft.WindowsDesktop.App, Sarim.Service needs Microsoft.AspNetCore.App (Kestrel); the Desktop
  Runtime also installs Microsoft.NETCore.App, which Sarim.Guardian needs. }
function MissingRuntimes: String;
var
  Root: String;
begin
  Result := '';
  Root := DotNetRoot;
  Log('x64 .NET root used by the services: ' + Root);
  if not SharedFrameworkPresent(Root, 'Microsoft.WindowsDesktop.App') then
    Result := Result + '• .NET Desktop Runtime 10 (x64)' + #13#10;
  if not SharedFrameworkPresent(Root, 'Microsoft.AspNetCore.App') then
    Result := Result + '• ASP.NET Core Runtime 10 (x64)' + #13#10;
end;

{ Returns True when the runtimes are present. Otherwise: interactive, explain and offer the download page;
  silent, log only (no modal UI). Either way Setup then exits with code 1. }
function RuntimePrerequisiteMet: Boolean;
var
  Missing: String;
  Code: Integer;
begin
  Missing := MissingRuntimes;
  Result := Missing = '';
  if Result then
    Exit;
  Log('Setup refused: missing prerequisite(s), machine-wide x64: ' + Trim(Missing) + ' - download: ' + DotNetDownloadUrl);
  if WizardSilent then
    Exit;
  if MsgBox(FmtMessage(CustomMessage('RuntimeMissing'), [Missing, DotNetDownloadUrl]), mbError, MB_YESNO) = IDYES then
    { Open the browser as the signed-in user, not elevated. }
    if not ShellExecAsOriginalUser('open', DotNetDownloadUrl, '', '', SW_SHOWNORMAL, ewNoWait, Code) then
      Log('Could not open ' + DotNetDownloadUrl + ': ' + SysErrorMessage(Code));
end;

{ ---------------------------------------------------------------- setup }

function InitializeSetup: Boolean;
var
  Reason, Dir: String;
begin
  { Before anything else (no staging folder, no scripts run): without the runtimes nothing can be installed. }
  Result := RuntimePrerequisiteMet;
  if not Result then
    Exit;
  { SEC-013: the scripts, service registration and ACL hardening all assume the fixed folder; fail closed. }
  Dir := DirSwitchValue;
  if (Dir <> '') and not SamePath(Dir, ExpectedAppDir) then
    Reason := FmtMessage(CustomMessage('DirNotAllowed'), [ExpectedAppDir, Dir])
  else begin
    Reason := CreateStageDir;
    if Reason = '' then
      Reason := StageScript('uninstall-service.ps1', '{#UninstallScriptSha256}');
    if Reason = '' then
      Reason := StageScript('install-service.ps1', '{#InstallScriptSha256}');
    if Reason <> '' then
      Reason := FmtMessage(CustomMessage('StagingFailed'), [Reason])
    else
      Reason := StrictLockBlocker(StagedScript('uninstall-service.ps1'));
  end;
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
  { The folder may also come from /LOADINF; refuse anything but the fixed one before touching the system. }
  if not SamePath(ExpandConstant('{app}'), ExpectedAppDir) then begin
    Result := FmtMessage(CustomMessage('DirNotAllowed'), [ExpectedAppDir, ExpandConstant('{app}')]);
    Log('Setup refused: ' + Result);
    Exit;
  end;
  { Check again: a lock may have started while the wizard was open. }
  Result := StrictLockBlocker(StagedScript('uninstall-service.ps1'));
  if Result <> '' then begin
    Log('Setup refused: ' + Result);
    Exit;
  end;
  WizardForm.PreparingLabel.Caption := CustomMessage('StatusStopping');
  ServicesStopped := True;
  Code := RunSarimScript(StagedScript('install-service.ps1'), '-StopOnly ' + AppArg);
  if Code <> 0 then
    Result := ScriptFailure('StopFailed', Code);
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
    Msg := ScriptFailure('RegisterFailed', Code);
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
  if ServicesStopped and not RegistrationAttempted and FileExists(ExpandConstant('{app}\Sarim.Service.exe')) then begin
    Script := ExpandConstant('{app}\scripts\install-service.ps1');
    if not FileExists(Script) then
      Script := StagedScript('install-service.ps1');
    Log('Setup did not finish; restarting the existing Sarim installation.');
    if RunSarimScript(Script, '-SkipCopy ' + AppArg) <> 0 then
      KeepScriptLog := True;
  end;
  CleanUpStageDir;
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
  end else begin
    { The scripts run from the install folder's scripts\ (admin-only); only their transcript needs the protected folder. }
    Reason := CreateStageDir;
    if Reason <> '' then
      Reason := FmtMessage(CustomMessage('StagingFailed'), [Reason])
    else
      Reason := StrictLockBlocker(UninstallScript);
  end;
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
    RaiseException(ScriptFailure('CleanupFailed', Code));
end;

procedure DeinitializeUninstall;
begin
  CleanUpStageDir;
end;
