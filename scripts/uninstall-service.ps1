#Requires -Version 5.1
<#
.SYNOPSIS
    Uninstalls صَارِم (Sarim): services, binaries, Start Menu shortcut and every system policy it set.

.DESCRIPTION
    1. Refuses to run while a strict lock is enforcing (asks the running service over Sarim_IPC_Pipe, or reads
       %ProgramData%\Sarim\lock-state.json when the service is stopped). -Force overrides this for development
       or recovery: it first creates DEV_BYPASS.flag so the service itself lifts every block before it is stopped.
    2. Disables both services (the watchdogs never restart a Disabled service), stops Sarim.Guardian FIRST so it
       can't respawn the service, then stops and deletes Sarim.Service.
    3. Restores registry policies from the service's own backups: DisableTaskMgr in every user hive under
       HKEY_USERS (loading signed-out users' NTUSER.DAT when needed), the Chrome/Edge/Brave/Firefox DoH policies and
       the Chrome/Edge/Brave Guest mode policy under HKLM; removes the extension token policy; strips the Sarim block from the hosts file.
    4. Removes C:\Program Files\Sarim and the Start Menu shortcut, then asks whether to keep or delete
       C:\ProgramData\Sarim (never when it is a junction/symlink; its protected ACL is kept while deleting).

.PARAMETER Force
    Uninstall even while a lock is active (development / recovery).

.PARAMETER Data
    Ask (default), Keep or Delete C:\ProgramData\Sarim without prompting.

.PARAMETER CheckLockOnly
    Only report whether a strict lock is enforcing, then exit: code 0 = no lock, 3 = locked (or the state can't be
    read, which counts as locked). Changes nothing and doesn't self-elevate. Sarim-Setup.exe uses this before it
    upgrades or uninstalls.

.PARAMETER KeepInstallDir
    Leave C:\Program Files\Sarim in place (Sarim-Setup's uninstaller removes the files it installed itself).

.PARAMETER LogFile
    Also write everything the script prints to this file (appended).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-service.ps1
#>
[CmdletBinding()]
param(
    [switch]$Force,
    [ValidateSet('Ask', 'Keep', 'Delete')][string]$Data = 'Ask',
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'Sarim'),
    [switch]$CheckLockOnly,
    [switch]$KeepInstallDir,
    [string]$LogFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($LogFile) { try { Start-Transcript -Path $LogFile -Append | Out-Null } catch { Write-Warning "Could not start the log $LogFile ($($_.Exception.Message))." } }

# ---------------------------------------------------------------- self-elevation
# Quotes one argument for Start-Process (Windows PowerShell 5.1 joins -ArgumentList with spaces and adds no quoting):
# backslashes before a quote or the closing quote are doubled and quotes are escaped, as CommandLineToArgvW expects,
# so a value can't end the argument early or swallow the closing quote (e.g. a path ending in '\').
function ConvertTo-NativeArgument([string]$Value) {
    '"' + ([regex]::Replace($Value, '(\\*)("|$)', { param($m) $m.Groups[1].Value * 2 + $(if ($m.Groups[2].Value) { '\"' } else { '' }) })) + '"'
}
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $CheckLockOnly -and -not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Administrator rights are required; asking Windows to elevate...' -ForegroundColor Yellow
    $relaunch = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-NoExit', '-File', (ConvertTo-NativeArgument $PSCommandPath))
    foreach ($p in $PSBoundParameters.GetEnumerator()) {
        if ($p.Value -is [System.Management.Automation.SwitchParameter]) {
            if ($p.Value.IsPresent) { $relaunch += "-$($p.Key)" }
        } else {
            $relaunch += "-$($p.Key)"; $relaunch += ConvertTo-NativeArgument ([string]$p.Value)
        }
    }
    Start-Process -FilePath (Get-Process -Id $PID).Path -Verb RunAs -ArgumentList $relaunch
    exit
}

# ---------------------------------------------------------------- constants
$ServiceName  = 'Sarim'
$GuardianName = 'SarimGuardian'
$PipeName     = 'Sarim_IPC_Pipe'
$ExtensionId  = 'nchhojnakfljknoeapdbdifkhlfbekee'
$DataDir      = Join-Path $env:ProgramData 'Sarim'
$DevBypass    = Join-Path $DataDir 'DEV_BYPASS.flag'
$Shortcut     = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\صَارِم (Sarim).lnk'
$HostsPath    = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
$BrowserPolicyKeys = @('SOFTWARE\Policies\Google\Chrome', 'SOFTWARE\Policies\Microsoft\Edge', 'SOFTWARE\Policies\BraveSoftware\Brave')
$FirefoxDohKey = 'SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS'
$TaskMgrSubKey = 'Software\Microsoft\Windows\CurrentVersion\Policies\System'

function Write-Step([string]$Text) { Write-Host "`n==> $Text" -ForegroundColor Cyan }

# Runs a native tool and returns its exit code. Output is shown as plain text (never as PowerShell errors, which
# Windows PowerShell 5.1 would raise under 'Stop' when the script's output is redirected).
function Invoke-Native([string]$File, [string[]]$Arguments, [switch]$Quiet) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $File @Arguments 2>&1 | ForEach-Object { "$_" }
        if (-not $Quiet) { $output | Out-Host }
    } finally { $ErrorActionPreference = $previous }
    return $LASTEXITCODE
}
function Get-ServiceOrNull([string]$Name) { Get-Service -Name $Name -ErrorAction SilentlyContinue }

# ---------------------------------------------------------------- lock detection
function Get-LockStateFromService {
    # Same framing as Sarim.Core.Ipc.PipeFraming: 4-byte little-endian length + UTF-8 JSON.
    # Anonymous impersonation: a process squatting the pipe name cannot impersonate this elevated token.
    $pipe = New-Object System.IO.Pipes.NamedPipeClientStream('.', $PipeName, [System.IO.Pipes.PipeDirection]::InOut,
        [System.IO.Pipes.PipeOptions]::None, [System.Security.Principal.TokenImpersonationLevel]::Anonymous)
    try {
        $pipe.Connect(2000)

        # Only the real service (LocalSystem) or an admin can own the pipe. A standard user could create the name while
        # the service is stopped and answer "not locked"; fail closed instead of trusting it.
        $owner = $null
        try { $owner = $pipe.GetAccessControl().GetOwner([Security.Principal.SecurityIdentifier]).Value } catch { $owner = $null }
        if ($owner -ne 'S-1-5-18' -and $owner -ne 'S-1-5-32-544') {
            return [pscustomobject]@{ Source = 'service'; Locked = $true; Detail = "pipe $PipeName is owned by untrusted account '$owner'; treating as locked" }
        }

        $body = [Text.Encoding]::UTF8.GetBytes((@{ command = 'status.get'; requestId = [Guid]::NewGuid().ToString() } | ConvertTo-Json -Compress))
        $pipe.Write([BitConverter]::GetBytes([int]$body.Length), 0, 4)
        $pipe.Write($body, 0, $body.Length)
        $pipe.Flush()

        $header = New-Object byte[] 4
        $read = 0
        while ($read -lt 4) { $n = $pipe.Read($header, $read, 4 - $read); if ($n -le 0) { throw 'pipe closed' }; $read += $n }
        $length = [BitConverter]::ToInt32($header, 0)
        if ($length -le 0 -or $length -gt 1MB) { throw "bad reply length $length" }
        $payload = New-Object byte[] $length
        $read = 0
        while ($read -lt $length) { $n = $pipe.Read($payload, $read, $length - $read); if ($n -le 0) { throw 'pipe closed' }; $read += $n }

        $reply = [Text.Encoding]::UTF8.GetString($payload) | ConvertFrom-Json
        if (-not $reply.success) { throw "service error: $($reply.error)" }
        return [pscustomobject]@{ Source = 'service'; Locked = [bool]$reply.payload.anyLockEnforcing; Detail = "$(@($reply.payload.locks | Where-Object { $_.isEnforcing }).Count) enforcing lock(s)" }
    } finally {
        $pipe.Dispose()
    }
}

function Get-LockStateFromMarker {
    $marker = Join-Path $DataDir 'lock-state.json'
    if (-not (Test-Path $marker)) { return [pscustomobject]@{ Source = 'none'; Locked = $false; Detail = 'no lock-state.json' } }
    $state = Get-Content $marker -Raw | ConvertFrom-Json
    if (-not $state.anyLockEnforcing) { return [pscustomobject]@{ Source = 'lock-state.json'; Locked = $false; Detail = 'no enforcing lock' } }
    if ($state.untilRestart) { return [pscustomobject]@{ Source = 'lock-state.json'; Locked = $true; Detail = 'open-ended lock (restart/schedule/random text)' } }
    # PowerShell 7 turns ISO strings into DateTime; Windows PowerShell 5.1 keeps them as strings.
    $raw = $state.enforcedUntilUtc
    $until = if ($raw -is [datetime]) { [DateTimeOffset]$raw.ToUniversalTime() }
             else { [DateTimeOffset]::Parse([string]$raw, [Globalization.CultureInfo]::InvariantCulture) }
    return [pscustomobject]@{ Source = 'lock-state.json'; Locked = ($until -gt [DateTimeOffset]::UtcNow); Detail = "lock ends $($until.ToLocalTime())" }
}

function Get-LockState {
    try { return Get-LockStateFromService } catch { Write-Verbose "Service not reachable over the pipe: $($_.Exception.Message)" }
    try { return Get-LockStateFromMarker } catch { return [pscustomobject]@{ Source = 'unreadable'; Locked = $true; Detail = 'lock-state.json is unreadable' } }
}

# ---------------------------------------------------------------- registry helpers
# Creates HKLM\$KeyPath (and missing parents) only when it does not exist. Never 'New-Item -Force' on an existing
# registry key: Windows PowerShell 5.1 then recreates it empty, wiping every other policy value and subkey in it.
function Initialize-HklmKey([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { New-Item -Path $Path -Force | Out-Null }
}

function Restore-HklmValue([string]$KeyPath, [string]$Name, $Entry) {
    $path = "Registry::HKEY_LOCAL_MACHINE\$KeyPath"
    switch ($Entry.Kind) {
        'dword'  { Initialize-HklmKey $path; New-ItemProperty -Path $path -Name $Name -Value ([int]$Entry.Dword) -PropertyType DWord -Force | Out-Null }
        'string' { Initialize-HklmKey $path; New-ItemProperty -Path $path -Name $Name -Value ([string]$Entry.Text) -PropertyType String -Force | Out-Null }
        default  { if (Test-Path $path) { Remove-ItemProperty -Path $path -Name $Name -ErrorAction SilentlyContinue } }
    }
}

# Deletes HKLM\$KeyPath when it holds no values and no subkeys, then each parent left empty, stopping at
# SOFTWARE\Policies: an empty policy key still marks a browser as managed (Firefox says so on every start).
function Remove-EmptyPolicyKey([string]$KeyPath) {
    $stopAt = 'SOFTWARE\Policies'
    $key = $KeyPath.Trim('\')
    while ($key.Length -gt $stopAt.Length -and $key.StartsWith("$stopAt\", [StringComparison]::OrdinalIgnoreCase)) {
        $path = "Registry::HKEY_LOCAL_MACHINE\$key"
        if (Test-Path $path) {
            $item = Get-Item -Path $path
            if ($item.ValueCount -gt 0 -or $item.SubKeyCount -gt 0) { return }
            Remove-Item -Path $path -Force
        }
        $key = $key.Substring(0, $key.LastIndexOf('\'))
    }
}

# Restores one of the service's HKLM policy backups. When it is missing (-Force) or unreadable, removes only the
# values that still equal what Sarim enforces ($Enforced: KeyPath, ValueName, Value).
function Restore-PolicyBackup([string]$FileName, [string]$Label, [object[]]$Enforced) {
    $backup = Join-Path $DataDir $FileName
    if (Test-Path $backup) {
        try {
            $entries = @(Get-Content $backup -Raw | ConvertFrom-Json)
            foreach ($e in $entries) { Restore-HklmValue $e.KeyPath $e.ValueName $e }
            foreach ($k in @($entries | ForEach-Object { $_.KeyPath } | Sort-Object -Unique)) { Remove-EmptyPolicyKey $k }
            Remove-Item $backup -Force
            Write-Host "   $Label restored from $FileName"
            return
        } catch { Write-Warning "$FileName is unreadable ($($_.Exception.Message)); removing Sarim's values instead." }
    } elseif (-not $Force) {
        Write-Host "   no $FileName`: Sarim did not change $Label"
        return
    }
    foreach ($v in $Enforced) {
        $path = "Registry::HKEY_LOCAL_MACHINE\$($v.KeyPath)"
        if (-not (Test-Path $path)) { continue }
        $props = Get-ItemProperty -Path $path
        if ($props.PSObject.Properties[$v.ValueName] -and $props.($v.ValueName) -eq $v.Value) { Remove-ItemProperty $path -Name $v.ValueName }
    }
    foreach ($k in @($Enforced | ForEach-Object { $_.KeyPath } | Sort-Object -Unique)) { Remove-EmptyPolicyKey $k }
}

function Restore-BrowserPolicies {
    # Same values as Sarim.Core.Enforcement.DohPolicyManager / BrowserGuestModePolicyManager.
    $doh = @()
    $guest = @()
    foreach ($key in $BrowserPolicyKeys) {
        $doh += [pscustomobject]@{ KeyPath = $key; ValueName = 'DnsOverHttpsMode'; Value = 'off' }
        $doh += [pscustomobject]@{ KeyPath = $key; ValueName = 'BuiltInDnsClientEnabled'; Value = 0 }
        $guest += [pscustomobject]@{ KeyPath = $key; ValueName = 'BrowserGuestModeEnabled'; Value = 0 }
    }
    $doh += [pscustomobject]@{ KeyPath = $FirefoxDohKey; ValueName = 'Enabled'; Value = 0 }
    $doh += [pscustomobject]@{ KeyPath = $FirefoxDohKey; ValueName = 'Locked'; Value = 1 }
    Restore-PolicyBackup 'doh-backup.json' 'browser DNS-over-HTTPS policies' $doh
    Restore-PolicyBackup 'guest-mode-backup.json' 'browser Guest mode policies' $guest
}

# SEC-001: a user can turn any key on their own policy path into a registry symbolic link (REG_LINK
# "SymbolicLinkValue") so that an elevated write lands in a key of their choosing. Like Sarim.Service, the uninstaller
# walks HKEY_USERS\<hive>\<subkey> one segment at a time with REG_OPTION_OPEN_LINK, refuses as soon as a segment is
# a link, creates missing segments on the verified parent, and reads/writes only through the final verified handle.
function Initialize-UserHiveGuard {
    if ('SarimUserHive' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

public sealed class SarimRegistryLinkException : IOException
{
    public SarimRegistryLinkException(string path) : base(path + " is a registry symbolic link; refusing to follow it.") { KeyPath = path; }
    public string KeyPath { get; private set; }
}

public static class SarimUserHive
{
    const uint OpenLink = 0x8, RegLink = 6;
    const int KeyRead = 0x20019, KeyWrite = 0x20006, Wow64_64 = 0x100;
    const int Success = 0, FileNotFound = 2, AccessDenied = 5, MoreData = 234;

    [DllImport("advapi32.dll", EntryPoint = "RegOpenKeyExW", CharSet = CharSet.Unicode)]
    static extern int RegOpenKeyEx(SafeRegistryHandle key, string subKey, uint options, int sam, out SafeRegistryHandle result);

    [DllImport("advapi32.dll", EntryPoint = "RegCreateKeyExW", CharSet = CharSet.Unicode)]
    static extern int RegCreateKeyEx(SafeRegistryHandle key, string subKey, uint reserved, string cls, uint options, int sam,
        IntPtr securityAttributes, out SafeRegistryHandle result, out uint disposition);

    [DllImport("advapi32.dll", EntryPoint = "RegQueryValueExW", CharSet = CharSet.Unicode)]
    static extern int RegQueryValueEx(SafeRegistryHandle key, string name, IntPtr reserved, out uint type, IntPtr data, ref uint size);

    public static bool IsSymbolicLink(SafeRegistryHandle key)
    {
        uint type, size = 0;
        int error = RegQueryValueEx(key, "SymbolicLinkValue", IntPtr.Zero, out type, IntPtr.Zero, ref size);
        return (error == Success || error == MoreData) && type == RegLink;
    }

    /// Opens HKEY_USERS\hive\subKey without following links; null when a segment is missing and create is false.
    public static RegistryKey Open(string hive, string subKey, bool write, bool create)
    {
        if (string.IsNullOrEmpty(hive) || hive.Contains("\\")) throw new ArgumentException("Invalid hive name.", "hive");
        int sam = (write ? KeyRead | KeyWrite : KeyRead) | Wow64_64;
        SafeRegistryHandle users = new SafeRegistryHandle(new IntPtr(unchecked((int)0x80000003)), false);
        string path = "HKEY_USERS\\" + hive;
        SafeRegistryHandle current;
        int error = RegOpenKeyEx(users, hive, OpenLink, sam, out current);
        if (error == FileNotFound) { current.Dispose(); throw new InvalidOperationException(path + " is not loaded."); }
        Check(error, current, path);
        Reject(current, path);
        foreach (string segment in subKey.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
        {
            path += "\\" + segment;
            SafeRegistryHandle next;
            uint disposition;
            error = RegOpenKeyEx(current, segment, OpenLink, sam, out next);
            if (error == FileNotFound)
            {
                next.Dispose();
                if (!create) { current.Dispose(); return null; }
                error = RegCreateKeyEx(current, segment, 0, null, OpenLink, sam, IntPtr.Zero, out next, out disposition);
            }
            current.Dispose();
            Check(error, next, path);
            current = next;
            Reject(current, path);
        }
        return RegistryKey.FromHandle(current, RegistryView.Registry64);
    }

    static void Reject(SafeRegistryHandle key, string path)
    {
        if (!IsSymbolicLink(key)) return;
        key.Dispose();
        throw new SarimRegistryLinkException(path);
    }

    static void Check(int error, SafeRegistryHandle handle, string path)
    {
        if (error == Success) return;
        handle.Dispose();
        string message = path + ": " + new Win32Exception(error).Message;
        if (error == AccessDenied) throw new UnauthorizedAccessException(message);
        throw new IOException(message);
    }
}
'@
}

function Set-UserHiveValue([string]$HiveName, $Entry) {
    $create = $Entry.Kind -eq 'dword' -or $Entry.Kind -eq 'string'
    $key = [SarimUserHive]::Open($HiveName, $TaskMgrSubKey, $true, $create)
    if ($null -eq $key) { return }
    try {
        switch ($Entry.Kind) {
            'dword'  { $key.SetValue('DisableTaskMgr', [int]$Entry.Dword, [Microsoft.Win32.RegistryValueKind]::DWord) }
            'string' { $key.SetValue('DisableTaskMgr', [string]$Entry.Text, [Microsoft.Win32.RegistryValueKind]::String) }
            default  { $key.DeleteValue('DisableTaskMgr', $false) }
        }
    } finally { $key.Dispose() }
}

function Write-RegistryLinkWarning([string]$Sid, $ErrorRecord) {
    Write-Warning "SECURITY: $($ErrorRecord.Exception.Message) Task Manager policy for $Sid was left untouched; taskmgr-backup.json is kept."
}

function Restore-TaskManagerPolicy {
    Initialize-UserHiveGuard
    $backup = Join-Path $DataDir 'taskmgr-backup.json'
    $entries = @()
    if (Test-Path $backup) {
        try { $entries = @(Get-Content $backup -Raw | ConvertFrom-Json) }
        catch { Write-Warning "taskmgr-backup.json is unreadable; clearing DisableTaskMgr=1 from loaded user hives instead."; $entries = $null }
    } elseif (-not $Force) {
        Write-Host '   no Task Manager backup: Sarim did not disable Task Manager'
        return
    } else {
        $entries = $null
    }

    if ($null -eq $entries) {
        # Recovery mode: only S-1-5-21-* / S-1-12-1-* user hives, never .DEFAULT, service SIDs or *_Classes.
        $linked = $false
        Get-ChildItem 'Registry::HKEY_USERS' | Where-Object { $_.PSChildName -match '^S-1-(5-21|12-1)(-\d+){4}$' } | ForEach-Object {
            $sid = $_.PSChildName
            try {
                $key = [SarimUserHive]::Open($sid, $TaskMgrSubKey, $true, $false)
                if ($null -eq $key) { return }
                try {
                    $value = $key.GetValue('DisableTaskMgr', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                    if ($value -is [int] -and $value -eq 1) {
                        $key.DeleteValue('DisableTaskMgr', $false)
                        Write-Host "   Task Manager re-enabled for $sid"
                    }
                } finally { $key.Dispose() }
            } catch [SarimRegistryLinkException] {
                Write-RegistryLinkWarning $sid $_
                $linked = $true
            }
        }
        if ((Test-Path $backup) -and -not $linked) { Remove-Item $backup -Force }
        return
    }

    $remaining = @()
    foreach ($e in $entries) {
        if ($e.Sid -notmatch '^S-1-(5-21|12-1)(-\d+){4}$') { continue }
        if (Test-Path "Registry::HKEY_USERS\$($e.Sid)") {
            try {
                Set-UserHiveValue $e.Sid $e
                Write-Host "   Task Manager restored for $($e.Sid)"
            } catch [SarimRegistryLinkException] {
                Write-RegistryLinkWarning $e.Sid $_
                $remaining += $e
            }
            continue
        }
        # Signed-out user: load their hive temporarily.
        $profileKey = "Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$($e.Sid)"
        $ntuser = if (Test-Path $profileKey) { Join-Path ([Environment]::ExpandEnvironmentVariables((Get-ItemProperty $profileKey).ProfileImagePath)) 'NTUSER.DAT' }
        if (-not $ntuser -or -not (Test-Path $ntuser)) { Write-Warning "No profile found for $($e.Sid); skipping."; continue }
        $mount = "HKU\SarimUninstall_$([Guid]::NewGuid().ToString('N').Substring(0, 8))"
        if ((Invoke-Native 'reg.exe' @('load', $mount, $ntuser) -Quiet) -ne 0) { Write-Warning "Could not load the hive of $($e.Sid); it will keep DisableTaskMgr."; $remaining += $e; continue }
        try {
            Set-UserHiveValue ($mount -replace '^HKU\\', '') $e
            Write-Host "   Task Manager restored for signed-out user $($e.Sid)"
        } catch [SarimRegistryLinkException] {
            Write-RegistryLinkWarning $e.Sid $_
            $remaining += $e
        } finally {
            [GC]::Collect(); [GC]::WaitForPendingFinalizers()
            [void](Invoke-Native 'reg.exe' @('unload', $mount) -Quiet)
        }
    }
    if ($remaining.Count -eq 0) { Remove-Item $backup -Force }
    else { Write-Warning "$($remaining.Count) user hive(s) could not be restored; taskmgr-backup.json was kept." }
}

function Remove-ExtensionPolicy {
    foreach ($key in $BrowserPolicyKeys) {
        $path = "Registry::HKEY_LOCAL_MACHINE\$key\3rdparty\extensions\$ExtensionId"
        if (Test-Path $path) { Remove-Item $path -Recurse -Force; Write-Host "   removed extension token policy under $key" }
    }
}

function Remove-HostsBlock {
    if (-not (Test-Path $HostsPath)) { return }
    $text = [IO.File]::ReadAllText($HostsPath)
    $cleaned = [regex]::Replace($text, '(?ms)^[ \t]*# === SARIM START ===[ \t]*\r?\n.*?^[ \t]*# === SARIM END ===[ \t]*(\r?\n)?', '')
    if ($cleaned -ne $text) {
        [IO.File]::WriteAllText($HostsPath, $cleaned.TrimEnd() + "`r`n", (New-Object Text.UTF8Encoding($false)))
        [void](Invoke-Native 'ipconfig.exe' @('/flushdns') -Quiet)
        Write-Host '   Sarim entries removed from the hosts file'
    }
}

function Stop-AndDisable([string]$Name) {
    $svc = Get-ServiceOrNull $Name
    if (-not $svc) { return }
    [void](Invoke-Native 'sc.exe' @('config', $Name, 'start=', 'disabled') -Quiet)   # watchdogs never restart a Disabled service
    if ($svc.Status -ne 'Stopped') {
        Write-Host "   stopping $Name..."
        Stop-Service -Name $Name -Force -ErrorAction SilentlyContinue
        try { $svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30)) }
        catch {
            $procId = (Get-CimInstance Win32_Service -Filter "Name='$Name'").ProcessId
            if ($procId) { Write-Warning "$Name did not stop in 30 s; ending process $procId."; Stop-Process -Id $procId -Force }
        }
    }
}

# ================================================================ main
if ($CheckLockOnly) {
    $lock = Get-LockState
    Write-Host "Strict lock check - $($lock.Source): $($lock.Detail)"
    if ($lock.Locked) { exit 3 }
    exit 0
}

Write-Host 'صَارِم (Sarim) uninstaller' -ForegroundColor Green

# ---------------------------------------------------------------- 1. strict lock check
Write-Step 'Checking for an active strict lock'
$lock = Get-LockState
Write-Host "   $($lock.Source): $($lock.Detail)"
$createdBypass = $false
if ($lock.Locked) {
    if (-not $Force) {
        Write-Host "`nA strict lock is active, so Sarim can't be uninstalled until it ends." -ForegroundColor Red
        Write-Host 'Development/recovery only: re-run with -Force.' -ForegroundColor Red
        exit 1
    }
    Write-Warning '-Force: creating DEV_BYPASS.flag so the service lifts every block before it is stopped.'
    if (-not (Test-Path $DevBypass)) { New-Item -ItemType File -Path $DevBypass -Force | Out-Null; $createdBypass = $true }
    Start-Sleep -Seconds 5   # the service re-checks the flag every second and cleans hosts/DoH/Guest mode/Task Manager
}

# ---------------------------------------------------------------- 2. services (Guardian first)
Write-Step 'Stopping and removing services'
Stop-AndDisable $GuardianName
Stop-AndDisable $ServiceName
foreach ($name in $GuardianName, $ServiceName) {
    if (Get-ServiceOrNull $name) {
        $code = Invoke-Native 'sc.exe' @('delete', $name)
        if ($code -ne 0) { Write-Warning "sc.exe delete $name failed ($code); it will be removed after a reboot." }
    }
}

# ---------------------------------------------------------------- 3. system policy cleanup
Write-Step 'Restoring registry policies and the hosts file'
Restore-TaskManagerPolicy
Restore-BrowserPolicies
Remove-ExtensionPolicy
Remove-HostsBlock

# ---------------------------------------------------------------- 4. binaries + shortcut
if ($KeepInstallDir) { Write-Step 'Removing the Start Menu shortcut (Setup removes the program files itself)' }
else { Write-Step "Removing $InstallDir and the Start Menu shortcut" }
Get-Process -Name 'Sarim.UI' -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "   closing Sarim app (PID $($_.Id))"; Stop-Process -Id $_.Id -Force }
if (-not $KeepInstallDir -and (Test-Path $InstallDir)) {
    if ((Get-Item $InstallDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { (Get-Item $InstallDir -Force).Delete() }
    else { Remove-Item $InstallDir -Recurse -Force }
}
if (Test-Path -LiteralPath $Shortcut) { Remove-Item -LiteralPath $Shortcut -Force }

# ---------------------------------------------------------------- 5. data folder
if (Test-Path $DataDir) {
    $choice = $Data
    if ($choice -eq 'Ask') {
        $answer = Read-Host "Delete $DataDir (blocklists, schedules, logs, auth.token)? [y/N]"
        $choice = if ($answer -match '^(y|yes|نعم)$') { 'Delete' } else { 'Keep' }
    }
    if ($choice -eq 'Delete') {
        # SEC-013: never follow a junction/symlink at the top: Remove-Item would delete whatever it points to.
        if ((Get-Item -LiteralPath $DataDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            Write-Warning "$DataDir is a junction/symlink (possible redirection attack); it was NOT deleted. Inspect and remove it manually."
        } else {
            Write-Step "Deleting $DataDir"
            # No 'icacls /reset' first: that would briefly re-expose the folder to BUILTIN\Users through inherited
            # ACEs. This elevated script already has Full control under the protected SYSTEM/Administrators DACL.
            [void](Invoke-Native 'icacls.exe' @($DataDir, '/grant', '*S-1-5-32-544:(OI)(CI)F', '/T', '/C', '/Q') -Quiet)
            Remove-Item -LiteralPath $DataDir -Recurse -Force
        }
    } else {
        if ($createdBypass) { Remove-Item $DevBypass -Force -ErrorAction SilentlyContinue }
        Write-Host "`nKept $DataDir (re-installing picks up your blocklists and settings)."
    }
}

Write-Host "`nصَارِم (Sarim) has been uninstalled." -ForegroundColor Green
Write-Host 'Remove the browser extension from chrome://extensions / edge://extensions / brave://extensions if you loaded it.'
