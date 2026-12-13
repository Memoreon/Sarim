#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the صَارِم (Sarim) Windows installer: artifacts\Sarim-Setup-<version>.exe plus artifacts\SHA256SUMS.txt.

.DESCRIPTION
    1. Builds the payload with install-service.ps1 -PackageOnly (artifacts\Sarim-package): the three apps published
       framework-dependent (--self-contained false, PublishSingleFile=false) into one folder, so they share
       Sarim.Core.dll and the common NuGet DLLs, plus Extension\ and scripts\. Needs the .NET 10 SDK, no admin rights.
       The .NET runtimes are not bundled: Setup requires the machine-wide x64 .NET 10 Desktop Runtime and ASP.NET Core
       10 Runtime and points users to the Microsoft download page when they are missing.
    2. Compiles installer\Sarim.iss with Inno Setup 6.3+ (ISCC.exe).
    3. Writes artifacts\SHA256SUMS.txt (sha256sum format) for the installer.

    The version comes from <Version> in src\Sarim.UI\Sarim.UI.csproj unless -Version is given.
    Nothing is installed on this machine.

.PARAMETER Version
    Override the version (X.Y.Z, a leading "v" is ignored), e.g. from a CI tag.

.PARAMETER SkipPackage
    Reuse the existing artifacts\Sarim-package instead of publishing again.

.PARAMETER Iscc
    Full path to ISCC.exe. Default: $env:ISCC, then PATH, then the usual Inno Setup 6 install folders.

.PARAMETER AppUrl
    Optional project URL (e.g. https://github.com/owner/repo) for the Apps & Features support links.

.PARAMETER Publisher
    Optional publisher name shown in Apps & Features. Default (set in Sarim.iss): Sarim.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
#>
[CmdletBinding()]
param(
    [string]$Version,
    [switch]$SkipPackage,
    [string]$Iscc,
    [string]$AppUrl,
    [string]$Publisher
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RepoRoot   = Split-Path -Parent $PSScriptRoot
$Artifacts  = Join-Path $RepoRoot 'artifacts'
$PackageDir = Join-Path $Artifacts 'Sarim-package'
$IssFile    = Join-Path $RepoRoot 'installer\Sarim.iss'
$UiProject  = Join-Path $RepoRoot 'src\Sarim.UI\Sarim.UI.csproj'

function Write-Step([string]$Text) { Write-Host "`n==> $Text" -ForegroundColor Cyan }

function Invoke-Native([string]$File, [string[]]$Arguments) {
    # Same as install-service.ps1: judge native tools by exit code, never by stderr (PS 5.1 + 'Stop').
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $File @Arguments 2>&1 | ForEach-Object { "$_" } | Out-Host }
    finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { throw "$File failed with exit code $LASTEXITCODE." }
}

function Get-ProjectVersion {
    $xml = New-Object Xml.XmlDocument
    $xml.Load($UiProject)
    $node = $xml.SelectSingleNode('/Project/PropertyGroup/Version')
    if (-not $node -or -not $node.InnerText.Trim()) { throw "No <Version> in $UiProject." }
    return $node.InnerText.Trim()
}

function Find-Iscc {
    if ($Iscc) {
        if (-not (Test-Path -LiteralPath $Iscc)) { throw "ISCC.exe not found at $Iscc." }
        return (Resolve-Path -LiteralPath $Iscc).Path
    }
    if ($env:ISCC -and (Test-Path -LiteralPath $env:ISCC)) { return $env:ISCC }
    $onPath = Get-Command 'iscc.exe' -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    $candidates = New-Object Collections.Generic.List[string]
    # Inno Setup's own uninstall entry knows where it was installed (machine-wide or per-user).
    foreach ($root in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
                      'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
                      'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall') {
        $key = Join-Path $root 'Inno Setup 6_is1'
        if (Test-Path $key) {
            $props = Get-ItemProperty $key
            if ($props.PSObject.Properties['InstallLocation'] -and $props.InstallLocation) {
                $candidates.Add((Join-Path $props.InstallLocation 'ISCC.exe'))
            }
        }
    }
    foreach ($base in ${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs')) {
        if ($base) { $candidates.Add((Join-Path $base 'Inno Setup 6\ISCC.exe')) }
    }
    foreach ($c in $candidates) { if (Test-Path -LiteralPath $c) { return $c } }
    throw 'ISCC.exe (Inno Setup 6.3+) was not found. Install it with: winget install -e --id JRSoftware.InnoSetup'
}

# ---------------------------------------------------------------- version
$projectVersion = Get-ProjectVersion
if ($Version) { $Version = $Version.Trim() -replace '^[vV]', '' } else { $Version = $projectVersion }
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version '$Version' must look like X.Y.Z." }
if ($Version -ne $projectVersion) {
    Write-Warning "Building installer $Version, but Sarim.UI.csproj says $projectVersion; the executables keep $projectVersion."
}
Write-Host "صَارِم (Sarim) installer build - version $Version" -ForegroundColor Green

$isccPath = Find-Iscc
Write-Host "Inno Setup compiler: $isccPath"

# ---------------------------------------------------------------- 1. payload
if ($SkipPackage) {
    if (-not (Test-Path (Join-Path $PackageDir 'Sarim.Service.exe'))) { throw "-SkipPackage: no package in $PackageDir." }
    Write-Step "Reusing the package in $PackageDir"
} else {
    Write-Step 'Building the payload (install-service.ps1 -PackageOnly)'
    # A child process: install-service.ps1 ends with 'exit', which would also end this script.
    $hostExe = (Get-Process -Id $PID).Path
    Invoke-Native $hostExe @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'install-service.ps1'),
        '-PackageOnly', '-PackageDir', $PackageDir)
}
$required = New-Object Collections.Generic.List[string]
foreach ($app in 'Sarim.Service', 'Sarim.Guardian', 'Sarim.UI') {
    foreach ($ext in '.exe', '.dll', '.deps.json', '.runtimeconfig.json') { $required.Add("$app$ext") }
}
$required.AddRange([string[]]@('Sarim.Core.dll', 'Extension\manifest.json', 'scripts\install-service.ps1', 'scripts\uninstall-service.ps1'))
foreach ($file in $required) {
    if (-not (Test-Path (Join-Path $PackageDir $file))) { throw "The package is incomplete: $file is missing." }
}
# Framework-dependent only: a self-contained or single-file payload (e.g. a stale -SkipPackage folder) would bundle
# the runtime again. Self-contained publishes write "includedFrameworks" and ship hostfxr.dll / coreclr.dll.
foreach ($app in 'Sarim.Service', 'Sarim.Guardian', 'Sarim.UI') {
    $config = Get-Content (Join-Path $PackageDir "$app.runtimeconfig.json") -Raw | ConvertFrom-Json
    if ($config.runtimeOptions.PSObject.Properties['includedFrameworks']) { throw "$app is published self-contained; rebuild the package." }
}
foreach ($runtimeFile in 'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll') {
    if (Test-Path (Join-Path $PackageDir $runtimeFile)) { throw "The package contains $runtimeFile (self-contained); rebuild the package." }
}

# ---------------------------------------------------------------- 2. compile
Write-Step 'Compiling installer\Sarim.iss'
$setupName = "Sarim-Setup-$Version.exe"
$setupPath = Join-Path $Artifacts $setupName
if (Test-Path $setupPath) { Remove-Item $setupPath -Force }
$isccArgs = @("/DAppVersion=$Version", "/DPackageDir=$PackageDir", "/DOutputDir=$Artifacts")
if ($AppUrl)    { $isccArgs += "/DAppURL=$($AppUrl.TrimEnd('/'))" }
if ($Publisher) { $isccArgs += "/DAppPublisher=$Publisher" }
$isccArgs += $IssFile
Invoke-Native $isccPath $isccArgs
if (-not (Test-Path $setupPath)) { throw "ISCC finished but $setupPath is missing." }

# ---------------------------------------------------------------- 3. checksums
Write-Step 'Writing SHA256SUMS.txt'
$hash = (Get-FileHash $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = Join-Path $Artifacts 'SHA256SUMS.txt'
# sha256sum format ("<hash>  <file>"), ASCII, LF: verify with  sha256sum -c SHA256SUMS.txt  or Get-FileHash.
[IO.File]::WriteAllText($sums, "$hash  $setupName`n", (New-Object Text.UTF8Encoding($false)))

$size = '{0:N1} MB' -f ((Get-Item $setupPath).Length / 1MB)
Write-Host "`nInstaller: $setupPath ($size)" -ForegroundColor Green
Write-Host "SHA-256:   $hash"
Write-Host "Checksums: $sums"
