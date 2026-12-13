#Requires -Version 5.1
<#
.SYNOPSIS
    Installs (or upgrades) صَارِم (Sarim): Sarim.Service, Sarim.Guardian and Sarim.UI.

.DESCRIPTION
    1. Publishes the three apps as framework-dependent win-x64 Release builds into one folder, so they share
       Sarim.Core.dll and the common NuGet DLLs. Running them needs the machine-wide x64 .NET 10 Desktop Runtime
       and ASP.NET Core 10 Runtime (Sarim-Setup.exe checks for both; they are not bundled).
    2. Copies them (plus the browser extension) to C:\Program Files\Sarim and locks the folder down:
       SYSTEM and Administrators have Full control; Users have Read & execute only.
    3. Locks down C:\ProgramData\Sarim: SYSTEM and Administrators have Full control; Users may only list the
       folder and read auth.token. Standard users can't create, change or delete anything there (database,
       backups, DEV_BYPASS.flag).
    4. Registers both Windows services as automatic LocalSystem services with restart-on-failure recovery.
    5. Creates the Start Menu shortcut "صَارِم (Sarim)" and starts the services.

    Re-running the script upgrades in place. Data and locks in C:\ProgramData\Sarim are kept; an active lock
    continues as soon as the service is back (hosts entries stay in place while it restarts).

    Internal names are unchanged on purpose: service names Sarim / SarimGuardian, executables
    Sarim.*.exe, pipe Sarim_IPC_Pipe, data folder %ProgramData%\Sarim.

.PARAMETER InstallDir
    Where the binaries go. Default: C:\Program Files\Sarim

.PARAMETER NoStart
    Register everything but don't start the services (useful for inspecting the install first).

.PARAMETER PackageOnly
    Don't install: publish into -PackageDir (default .\artifacts\Sarim-package) a ready-to-install folder holding the
    binaries, the extension and both scripts. Needs no admin rights. Use it to test in Windows Sandbox, which has no
    .NET SDK.

.PARAMETER PackageDir
    With -PackageOnly: where to write the package. Without it: install from this pre-built package instead of
    publishing (this is what you run inside Windows Sandbox).

.PARAMETER StopOnly
    Installer mode (used by Sarim-Setup.exe before it replaces files): disable and stop SarimGuardian, then Sarim,
    close Sarim.UI, and exit. Nothing is copied or registered. Requires an elevated prompt (no self-elevation).

.PARAMETER SkipCopy
    Installer mode (used by Sarim-Setup.exe after it copied the files): the binaries are already in -InstallDir.
    Skips publishing, stopping and copying; re-applies the folder ACLs, registers and starts the services and
    creates the Start Menu shortcut. Requires an elevated prompt (no self-elevation).

.PARAMETER LogFile
    Also write everything the script prints to this file (appended).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1 -PackageOnly
    # then, inside Windows Sandbox:  C:\Sarim\scripts\install-service.ps1 -PackageDir C:\Sarim
#>
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:ProgramFiles 'Sarim'),
    [switch]$NoStart,
    [switch]$PackageOnly,
    [string]$PackageDir,
    [switch]$StopOnly,
    [switch]$SkipCopy,
    [string]$LogFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($LogFile) { try { Start-Transcript -Path $LogFile -Append | Out-Null } catch { Write-Warning "Could not start the log $LogFile ($($_.Exception.Message))." } }
if (($StopOnly -or $SkipCopy) -and ($PackageOnly -or $PackageDir)) { throw '-StopOnly / -SkipCopy cannot be combined with -PackageOnly or -PackageDir.' }
if ($StopOnly -and $SkipCopy) { throw 'Use either -StopOnly or -SkipCopy, not both.' }

# ---------------------------------------------------------------- self-elevation
# Quotes one argument for Start-Process (Windows PowerShell 5.1 joins -ArgumentList with spaces and adds no quoting):
# backslashes before a quote or the closing quote are doubled and quotes are escaped, as CommandLineToArgvW expects,
# so a value can't end the argument early or swallow the closing quote (e.g. a path ending in '\').
function ConvertTo-NativeArgument([string]$Value) {
    '"' + ([regex]::Replace($Value, '(\\*)("|$)', { param($m) $m.Groups[1].Value * 2 + $(if ($m.Groups[2].Value) { '\"' } else { '' }) })) + '"'
}
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
$isAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (($StopOnly -or $SkipCopy) -and -not $isAdmin) { throw 'Installer modes (-StopOnly / -SkipCopy) must run elevated.' }
if (-not $PackageOnly -and -not $isAdmin) {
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
$ServiceName      = 'Sarim'
$GuardianName     = 'SarimGuardian'
$ServiceDisplay   = 'صَارِم — Sarim Focus Service'
$GuardianDisplay  = 'صَارِم — Sarim Guardian'
$ServiceDesc      = 'صَارِم (Sarim): enforces website, app and full-PC blocks and strict locks.'
$GuardianDesc     = 'صَارِم (Sarim): restarts the Sarim Focus Service if it is stopped during a strict lock.'
$ShortcutName     = 'صَارِم (Sarim).lnk'

$RepoRoot   = Split-Path -Parent $PSScriptRoot
$DataDir    = Join-Path $env:ProgramData 'Sarim'
$StartMenu  = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'
$Stage      = Join-Path ([IO.Path]::GetTempPath()) ("SarimPublish-" + [Guid]::NewGuid().ToString('N'))

# Well-known SIDs: names like "Administrators" are localized (e.g. on Arabic Windows), SIDs are not.
$SidSystem = '*S-1-5-18'
$SidAdmins = '*S-1-5-32-544'
$SidUsers  = '*S-1-5-32-545'

$Projects = @(
    @{ Name = 'Sarim.Service';  Path = 'src\Sarim.Service\Sarim.Service.csproj' },
    @{ Name = 'Sarim.Guardian'; Path = 'src\Sarim.Guardian\Sarim.Guardian.csproj' },
    @{ Name = 'Sarim.UI';       Path = 'src\Sarim.UI\Sarim.UI.csproj' }
)

function Write-Step([string]$Text) { Write-Host "`n==> $Text" -ForegroundColor Cyan }

function Invoke-Native([string]$File, [string[]]$Arguments) {
    # Windows PowerShell 5.1 turns a native tool's stderr into terminating errors under 'Stop' when output is
    # redirected; judge success by the exit code instead and show stderr as plain text.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $File @Arguments 2>&1 | ForEach-Object { "$_" } | Out-Host }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { throw "$File $($Arguments -join ' ') failed with exit code $LASTEXITCODE." }
}

function Get-ServiceOrNull([string]$Name) { Get-Service -Name $Name -ErrorAction SilentlyContinue }

function Stop-SarimService([string]$Name) {
    $svc = Get-ServiceOrNull $Name
    if (-not $svc) { return }
    # Disabled = controlled maintenance: neither watchdog restarts a disabled service.
    Invoke-Native 'sc.exe' @('config', $Name, 'start=', 'disabled')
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

function Close-SarimApp {
    # Only copies running from this install; ask nicely first (tray app: WM_CLOSE to its windows), then end them.
    $apps = @(Get-Process -Name 'Sarim.UI' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) })
    foreach ($app in $apps) {
        Write-Host "   closing Sarim app (PID $($app.Id))"
        try { [void]$app.CloseMainWindow() } catch { }
        if (-not $app.WaitForExit(3000)) { Stop-Process -Id $app.Id -Force -ErrorAction SilentlyContinue }
    }
}

function Register-SarimService([string]$Name, [string]$Exe, [string]$Display, [string]$Description) {
    $binPath = "`"$Exe`""
    if (Get-ServiceOrNull $Name) {
        Invoke-Native 'sc.exe' @('config', $Name, 'binPath=', $binPath, 'start=', 'auto', 'obj=', 'LocalSystem')
        Set-Service -Name $Name -DisplayName $Display -Description $Description
    } else {
        New-Service -Name $Name -BinaryPathName $binPath -DisplayName $Display -Description $Description -StartupType Automatic | Out-Null
    }
    # Restart after 1 s on each of the first three failures; reset the failure count after a day.
    Invoke-Native 'sc.exe' @('failure', $Name, 'reset=', '86400', 'actions=', 'restart/1000/restart/1000/restart/1000')
    # Also apply recovery when the service stops itself with a non-zero exit code (not only on crashes).
    Invoke-Native 'sc.exe' @('failureflag', $Name, '1')
}

<#
    WScript.Shell converts the .lnk path and text fields through the ANSI code page (e.g. 1252 on English
    Windows), so an Arabic name becomes "??????.lnk" and Save() throws. Create the file under an ASCII name, rename
    it with .NET (Unicode-safe), then set target, folder, icon and description through Shell.Application's
    ShellLinkObject, which uses the Unicode IShellLinkW API.
#>
function New-UnicodeShortcut([string]$Folder, [string]$FileName, [string]$Target, [string]$WorkingDirectory, [string]$Description) {
    $final = Join-Path $Folder $FileName
    $temp  = Join-Path $Folder ("sarim-shortcut-" + [Guid]::NewGuid().ToString('N') + '.lnk')
    $wsh = New-Object -ComObject WScript.Shell
    try {
        $seed = $wsh.CreateShortcut($temp)
        $seed.TargetPath = Join-Path $env:SystemRoot 'explorer.exe'   # placeholder; replaced below
        $seed.Save()
    } finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($wsh) }

    try {
        if (Test-Path -LiteralPath $final) { Remove-Item -LiteralPath $final -Force }
        [IO.File]::Move($temp, $final)

        $shellApp = New-Object -ComObject Shell.Application
        try {
            $link = $shellApp.NameSpace($Folder).ParseName($FileName).GetLink
            $link.Path = $Target
            $link.WorkingDirectory = $WorkingDirectory
            $link.Description = $Description
            $link.SetIconLocation($Target, 0)
            $link.Save()
        } finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shellApp) }
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
    }

    if (-not (Test-Path -LiteralPath $final)) { throw "Shortcut '$final' was not created." }
}

function Set-ProtectedAcl([string]$Path, [string[]]$Grants) {
    # /inheritance:r drops inherited ACEs (C:\ProgramData lets every user create files); /grant:r replaces.
    $icaclsArgs = @($Path, '/inheritance:r', '/grant:r') + $Grants + @('/Q')
    Invoke-Native 'icacls.exe' $icaclsArgs
    Invoke-Native 'icacls.exe' @($Path, '/setowner', $SidAdmins, '/Q')
}

# ---------------------------------------------------------------- 0. preflight
Write-Host 'صَارِم (Sarim) installer' -ForegroundColor Green
if (-not [Environment]::Is64BitOperatingSystem) { throw 'Sarim requires 64-bit Windows.' }
$Executables = 'Sarim.Service.exe', 'Sarim.Guardian.exe', 'Sarim.UI.exe'

if ($StopOnly) {
    # Installer mode: the caller (Sarim-Setup.exe) has already confirmed that no strict lock blocks this.
    Write-Step 'Stopping Sarim before its files are replaced'
    Stop-SarimService $GuardianName   # Guardian first, so it can't restart the service
    Stop-SarimService $ServiceName
    Close-SarimApp
    Write-Host '   Sarim is stopped.'
    exit 0
}

$FromPackage = $PackageDir -and -not $PackageOnly
if ($SkipCopy) {
    foreach ($exe in $Executables) {
        if (-not (Test-Path (Join-Path $InstallDir $exe))) { throw "$exe not found in $InstallDir (-SkipCopy expects the files to be installed already)." }
    }
} elseif ($FromPackage) {
    $PackageDir = (Resolve-Path $PackageDir).Path
    foreach ($exe in $Executables) {
        if (-not (Test-Path (Join-Path $PackageDir $exe))) { throw "$exe not found in $PackageDir. Build the package with -PackageOnly first." }
    }
} else {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'The .NET 10 SDK (dotnet) is required to publish. Install it (or use -PackageDir with a pre-built package).' }
    foreach ($p in $Projects) {
        if (-not (Test-Path (Join-Path $RepoRoot $p.Path))) { throw "Project not found: $($p.Path). Run this script from the repository's scripts folder." }
    }
}

<#
    Publishes the three apps (framework-dependent, not single-file, win-x64 Release) and assembles one flat folder:
    each app's .exe/.dll/.deps.json/.runtimeconfig.json, the shared DLLs (Sarim.Core.dll, NuGet packages, native
    e_sqlite3.dll), Extension\, and scripts\ (so the folder is a complete package).
#>
function New-SarimLayout([string]$Destination) {
    foreach ($p in $Projects) {
        $out = Join-Path $Stage $p.Name
        Invoke-Native 'dotnet' @('publish', (Join-Path $RepoRoot $p.Path), '-c', 'Release', '-r', 'win-x64',
            '--self-contained', 'false', '-p:PublishSingleFile=false',
            '-p:DebugType=none', '-p:DebugSymbols=false', '-o', $out, '--nologo', '-v', 'minimal')
        Get-ChildItem $out -Filter 'appsettings.Development.json' -Recurse | Remove-Item -Force
    }

    # All three apps share one folder; any file published by more than one (Sarim.Core.dll, NuGet DLLs) must be
    # byte-identical. Per-app files (<App>.dll, .deps.json, .runtimeconfig.json) have distinct names.
    $byName = @{}
    foreach ($p in $Projects) {
        $root = Join-Path $Stage $p.Name
        foreach ($f in Get-ChildItem $root -File -Recurse) {
            $rel = $f.FullName.Substring($root.Length + 1)
            $hash = (Get-FileHash $f.FullName -Algorithm SHA256).Hash
            if ($byName.ContainsKey($rel) -and $byName[$rel] -ne $hash) {
                throw "Publish conflict: '$rel' differs between apps. Align package versions before installing."
            }
            $byName[$rel] = $hash
        }
    }

    if (Test-Path $Destination) { Remove-Item $Destination -Recurse -Force }
    New-Item -ItemType Directory -Path $Destination | Out-Null
    foreach ($p in $Projects) { Copy-Item -Path (Join-Path $Stage "$($p.Name)\*") -Destination $Destination -Recurse -Force }
    Copy-Item -Path (Join-Path $RepoRoot 'src\Sarim.Extension') -Destination (Join-Path $Destination 'Extension') -Recurse -Force
    New-Item -ItemType Directory -Path (Join-Path $Destination 'scripts') | Out-Null
    Copy-Item -Path (Join-Path $PSScriptRoot 'install-service.ps1'), (Join-Path $PSScriptRoot 'uninstall-service.ps1') -Destination (Join-Path $Destination 'scripts')
    $readme = Join-Path $RepoRoot 'README.md'
    if (Test-Path $readme) { Copy-Item $readme $Destination }
}

if ($PackageOnly) {
    if (-not $PackageDir) { $PackageDir = Join-Path $RepoRoot 'artifacts\Sarim-package' }
    try {
        Write-Step "Building the install package in $PackageDir"
        New-SarimLayout $PackageDir
        Write-Host "`nPackage ready: $PackageDir" -ForegroundColor Green
        Write-Host "Install it (elevated) with: $PackageDir\scripts\install-service.ps1 -PackageDir $PackageDir"
    } finally {
        if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force -ErrorAction SilentlyContinue }
    }
    exit 0
}

$lockState = Join-Path $DataDir 'lock-state.json'
if (Test-Path $lockState) {
    try {
        if ((Get-Content $lockState -Raw | ConvertFrom-Json).anyLockEnforcing) {
            Write-Warning 'A lock is active. It continues as soon as the upgraded service starts; hosts entries stay in place meanwhile.'
        }
    } catch { }
}

try {
    if ($SkipCopy) {
        # Installer mode: Sarim-Setup.exe stopped the services (-StopOnly) and copied the files itself.
        Write-Step "Securing the files Setup installed in $InstallDir"
        if ((Get-Item $InstallDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "$InstallDir is a link; refusing to secure it." }
        Set-ProtectedAcl $InstallDir @("${SidSystem}:(OI)(CI)F", "${SidAdmins}:(OI)(CI)F", "${SidUsers}:(OI)(CI)RX")
    } else {
        # ------------------------------------------------------------ 1. publish (or use the given package)
        if ($FromPackage) {
            Write-Step "Installing from package $PackageDir"
            $Layout = $PackageDir
        } else {
            Write-Step 'Publishing framework-dependent win-x64 Release builds'
            $Layout = Join-Path $Stage 'layout'
            New-SarimLayout $Layout
        }

        # ------------------------------------------------------------ 2. stop existing install (upgrade)
        Write-Step 'Stopping any existing Sarim services'
        Stop-SarimService $GuardianName   # Guardian first, so it can't restart the service
        Stop-SarimService $ServiceName
        Close-SarimApp

        # ------------------------------------------------------------ 3. install binaries + lock down Program Files
        Write-Step "Installing to $InstallDir"
        if (Test-Path $InstallDir) {
            if ((Get-Item $InstallDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "$InstallDir is a link; refusing to install into it." }
            Get-ChildItem $InstallDir -Force | Remove-Item -Recurse -Force
        } else {
            New-Item -ItemType Directory -Path $InstallDir | Out-Null
        }
        Set-ProtectedAcl $InstallDir @("${SidSystem}:(OI)(CI)F", "${SidAdmins}:(OI)(CI)F", "${SidUsers}:(OI)(CI)RX")

        Copy-Item -Path (Join-Path $Layout '*') -Destination $InstallDir -Recurse -Force
    }
    # Copied files inherit the folder ACL; reset anything that kept explicit entries.
    Invoke-Native 'icacls.exe' @((Join-Path $InstallDir '*'), '/reset', '/T', '/C', '/Q')

    foreach ($exe in $Executables) {
        if (-not (Test-Path (Join-Path $InstallDir $exe))) { throw "$exe is missing from $InstallDir after copying." }
    }

    # ------------------------------------------------------------ 4. lock down ProgramData\Sarim
    Write-Step "Securing $DataDir"
    if ((Test-Path $DataDir) -and ((Get-Item $DataDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Write-Warning "$DataDir is a junction/symlink (possible redirection attack); replacing it with a real folder."
        (Get-Item $DataDir -Force).Delete()
    }
    New-Item -ItemType Directory -Path $DataDir -Force | Out-Null
    # SYSTEM + Administrators: Full control, inherited. Users: list/traverse THIS folder only (no OI/CI) - no
    # create, write or delete anywhere. Deliberately no Deny ACEs: BUILTIN\Users also contains Administrators
    # and SYSTEM, so "Deny Users write" would lock the service and administrators out too.
    Set-ProtectedAcl $DataDir @("${SidSystem}:(OI)(CI)F", "${SidAdmins}:(OI)(CI)F", "${SidUsers}:(RX)")
    if (Get-ChildItem $DataDir -Force) {
        Invoke-Native 'icacls.exe' @((Join-Path $DataDir '*'), '/reset', '/T', '/C', '/Q')
        Invoke-Native 'icacls.exe' @((Join-Path $DataDir '*'), '/setowner', $SidAdmins, '/T', '/C', '/Q')
    }
    $token = Join-Path $DataDir 'auth.token'
    if (Test-Path $token) {
        # Read (ReadData + attributes) so the desktop app can show the pairing key. No write/delete.
        Invoke-Native 'icacls.exe' @($token, '/grant', "${SidUsers}:(R)", '/Q')
    }

    # ------------------------------------------------------------ 5. services
    Write-Step 'Registering Windows services (LocalSystem, automatic, restart on failure)'
    Register-SarimService $ServiceName  (Join-Path $InstallDir 'Sarim.Service.exe')  $ServiceDisplay  $ServiceDesc
    Register-SarimService $GuardianName (Join-Path $InstallDir 'Sarim.Guardian.exe') $GuardianDisplay $GuardianDesc

    # ------------------------------------------------------------ 6. Start Menu shortcut
    Write-Step 'Creating the Start Menu shortcut'
    New-UnicodeShortcut -Folder $StartMenu -FileName $ShortcutName -Target (Join-Path $InstallDir 'Sarim.UI.exe') `
        -WorkingDirectory $InstallDir -Description 'صَارِم (Sarim)'

    # ------------------------------------------------------------ 7. start
    if ($NoStart) {
        Write-Step 'Skipping service start (-NoStart). Start later with: Start-Service Sarim, SarimGuardian'
    } else {
        Write-Step 'Starting services'
        Start-Service -Name $ServiceName
        (Get-Service $ServiceName).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
        Start-Service -Name $GuardianName
        (Get-Service $GuardianName).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))

        # The service creates auth.token on first start and applies the same ACLs itself; confirm.
        for ($i = 0; $i -lt 20 -and -not (Test-Path $token); $i++) { Start-Sleep -Milliseconds 500 }
        if (Test-Path $token) { Invoke-Native 'icacls.exe' @($token, '/grant', "${SidUsers}:(R)", '/Q') }
        else { Write-Warning 'auth.token was not created yet; check the Application event log for Sarim errors.' }

        try {
            Invoke-WebRequest -Uri 'http://127.0.0.1:41927/api/rules' -UseBasicParsing -TimeoutSec 5 | Out-Null
            Write-Warning 'The extension API answered without a token - this should never happen.'
        } catch {
            $code = $null
            if ($_.Exception.PSObject.Properties['Response'] -and $_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
            if ($code -eq 401) { Write-Host '   extension API is listening on 127.0.0.1:41927 and requires the token (401 without it).' }
            else { Write-Warning "Could not verify the extension API on 127.0.0.1:41927 ($($_.Exception.Message))." }
        }
    }

    if (Test-Path (Join-Path $DataDir 'DEV_BYPASS.flag')) {
        Write-Warning 'DEV_BYPASS.flag exists: ALL enforcement is disabled (developer kill switch). Delete it from an elevated prompt to arm Sarim.'
    }

    Write-Host "`nصَارِم (Sarim) is installed." -ForegroundColor Green
    Write-Host "  App:        Start Menu > صَارِم (Sarim)  ($InstallDir\Sarim.UI.exe)"
    Write-Host "  Extension:  load unpacked from $InstallDir\Extension (see README.md)"
    Write-Host "  Data:       $DataDir"
}
catch {
    Write-Host "`nInstall failed: $($_.Exception.Message)" -ForegroundColor Red
    # Don't leave a previously working install disabled.
    foreach ($name in $ServiceName, $GuardianName) {
        if (Get-ServiceOrNull $name) { try { Invoke-Native 'sc.exe' @('config', $name, 'start=', 'auto') } catch { } }
    }
    throw
}
finally {
    if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force -ErrorAction SilentlyContinue }
}
