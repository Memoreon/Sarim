# Publishing صَارِم (Sarim) to winget

The installer `Sarim-Setup-<version>.exe` is an Inno Setup installer that winget can install, upgrade and uninstall
silently. Package submissions go to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) as a pull
request, made with [wingetcreate](https://github.com/microsoft/winget-create).

## Before the first submission

1. Publish a GitHub Release by pushing a `vX.Y.Z` tag (see the README's *Release* section). winget needs a public,
   permanent HTTPS URL for the installer, which is the release asset URL:
   `https://github.com/<owner>/<repo>/releases/download/vX.Y.Z/Sarim-Setup-X.Y.Z.exe`
2. Choose the package identifier, in the form `Publisher.Package` (for example `<YourGitHubName>.Sarim`). It's
   permanent, so pick it once and use it for every update.
3. Install wingetcreate: `winget install -e --id Microsoft.WingetCreate`
4. Create a GitHub personal access token (classic, `public_repo` scope) for the pull request. Pass it with
   `--token`, or store it once with `wingetcreate token --store`. Never commit it.
5. Test the release installer in Windows Sandbox first: interactive install, `/VERYSILENT` install, upgrade,
   uninstall, the refusal while a strict lock is active, and the refusal (dialog / silent exit code 1) on a clean
   Sandbox that has no .NET 10 runtimes.

## First submission: `wingetcreate new`

```powershell
wingetcreate new --out .\artifacts\winget "https://github.com/<owner>/<repo>/releases/download/v0.4.0/Sarim-Setup-0.4.0.exe"
```

`new` is interactive. It downloads the installer, detects the Inno Setup type and asks for the remaining fields.
Unlike `update --urls`, `new` does **not** accept the `|x64` override: it treats it as part of the URL and the
download fails with `NotFound`. Pass the plain URL and set `Architecture: x64` in the installer manifest afterwards.
Use these answers:

| Field | Value |
|---|---|
| `PackageIdentifier` | `<Publisher>.Sarim` |
| `PackageVersion` | `0.4.0` (the same as the tag, without `v`) |
| `PackageName` | `Sarim` (`صَارِم (Sarim)` is fine in the locale manifest as well) |
| `Publisher` | must equal `AppPublisher` in `installer/Sarim.iss`, `Sarim` unless overridden by `build-installer.ps1 -Publisher` |
| `License` | the project's license |
| `ShortDescription` | Tamper-resistant website, app and full-PC blocker for Windows |
| `InstallerType` | `inno` |
| `Architecture` | `x64`. The setup program itself is a 32-bit Inno Setup executable, so detection says `x86`. With `new`, edit the manifest to `x64`; with `update`, add `\|x64` to the URL |
| `Scope` | `machine` |
| `ElevationRequirement` | `elevatesSelf` (`PrivilegesRequired=admin`, so Setup asks for elevation itself) |
| `UpgradeBehavior` | `install` (Setup upgrades in place; data in `C:\ProgramData\Sarim` is kept) |
| `ProductCode` | `{672E21A6-B8B9-40D7-9B5D-3B761EDFF1DD}_is1` (the fixed `AppId` plus `_is1`) |
| `Dependencies` | `PackageDependencies`: `Microsoft.DotNet.DesktopRuntime.10` and `Microsoft.DotNet.AspNetCore.10` (see below) |

### .NET 10 runtime dependencies

Since 0.5.0 the installer is framework-dependent: it doesn't bundle .NET, so the setup is small and users can see
which runtimes are on their PC. Setup refuses to install (exit code 1, no UI in silent mode) unless both of these are
installed **machine-wide for x64**. Per-user installs don't count, because the Sarim services run as LocalSystem:

| Runtime | Needed by | winget package |
|---|---|---|
| .NET Desktop Runtime 10 (x64), also brings Microsoft.NETCore.App | Sarim.UI (WPF), Sarim.Guardian | `Microsoft.DotNet.DesktopRuntime.10` |
| ASP.NET Core Runtime 10 (x64) | Sarim.Service (Kestrel loopback API for the extension) | `Microsoft.DotNet.AspNetCore.10` |

Declare them in the **installer manifest** so `winget install <Publisher>.Sarim` (for example `Memoreon.Sarim`)
installs them first, transparently and as separate packages the user can see and update. Both runtime packages
install machine-wide. `wingetcreate new` doesn't ask for dependencies, so add the block by hand, and check that
`wingetcreate update` kept it:

```yaml
Dependencies:
  PackageDependencies:
    - PackageIdentifier: Microsoft.DotNet.DesktopRuntime.10
    - PackageIdentifier: Microsoft.DotNet.AspNetCore.10
```

The block can sit at the root of the installer manifest (it applies to every installer) or inside the `x64` entry
under `Installers`. Without it, a winget install on a PC without the runtimes fails with exit code 1.

Then check the generated installer manifest for these points before submitting:

```yaml
InstallerType: inno
Scope: machine
ElevationRequirement: elevatesSelf
UpgradeBehavior: install
InstallModes:
  - interactive
  - silent
  - silentWithProgress
# winget's default Inno switches are already right:
#   silent:              /SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
#   silentWithProgress:  /SP- /SILENT /SUPPRESSMSGBOXES /NORESTART
Dependencies:
  PackageDependencies:
    - PackageIdentifier: Microsoft.DotNet.DesktopRuntime.10
    - PackageIdentifier: Microsoft.DotNet.AspNetCore.10
ExpectedReturnCodes:
  - InstallerReturnCode: 1        # refused at startup: a strict lock is active (or the lock check failed); also a
    ReturnResponse: blockedByPolicy  # missing .NET 10 runtime, which the Dependencies above prevent
  - InstallerReturnCode: 7        # refused in "Preparing to install" (lock started, or services wouldn't stop)
    ReturnResponse: blockedByPolicy
  - InstallerReturnCode: 10       # files installed, but registering/starting the services failed
    ReturnResponse: contactSupport
AppsAndFeaturesEntries:
  - DisplayName: صَارِم (Sarim)
    ProductCode: '{672E21A6-B8B9-40D7-9B5D-3B761EDFF1DD}_is1'
Installers:
  - Architecture: x64
    InstallerUrl: https://github.com/<owner>/<repo>/releases/download/v0.4.0/Sarim-Setup-0.4.0.exe
    InstallerSha256: <the hash from SHA256SUMS.txt, upper-case>
```

Validate and test locally, in Windows Sandbox and not on your main PC:

```powershell
winget validate --manifest .\manifests\<p>\<Publisher>\Sarim\0.4.0
winget install --manifest .\manifests\<p>\<Publisher>\Sarim\0.4.0   # needs: winget settings --enable LocalManifestFiles
```

Submit by re-running `new` with `--token <PAT>` and answering yes to the submit question. Or use
`wingetcreate submit --token <PAT> .\manifests\<p>\<Publisher>\Sarim\0.4.0`.

## Every later release: `wingetcreate update`

After the `vX.Y.Z` GitHub Release is published:

```powershell
wingetcreate update <Publisher>.Sarim `
  --version 0.5.0 `
  --urls "https://github.com/<owner>/<repo>/releases/download/v0.5.0/Sarim-Setup-0.5.0.exe|x64" `
  --release-notes-url "https://github.com/<owner>/<repo>/releases/tag/v0.5.0" `
  --submit --token <PAT>
```

The quotes around the URL matter: `|` is the pipe operator in PowerShell.

## Notes

- **Never change `AppId`** in `installer/Sarim.iss`. winget (through `ProductCode`) and Inno Setup's upgrade
  detection both identify the installed app by it.
- The silent uninstall winget runs (`unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`) keeps
  `C:\ProgramData\Sarim`. `/PURGEDATA` deletes it too, but winget never passes that switch.
- While a strict lock is enforcing, `winget upgrade` and `winget uninstall` fail with exit code 1 on purpose.
  That's the product working, not a broken package; the validation pipeline runs without a lock.
- The installer isn't code-signed yet. SmartScreen may warn on first download, and winget-pkgs moderators may ask
  about it. Signing the setup (Inno Setup `SignTool=`) is a later step.
